"""Apply the Unity ProductionBalance rules to the existing local recipe tables."""

import argparse
from copy import deepcopy
from datetime import datetime, timezone
from hashlib import sha256
import json
import os
from pathlib import Path
import re
import struct
import subprocess
from urllib.request import Request, urlopen

from websockets.sync.client import connect

DATA = Path(__file__).resolve().parents[4] / "ServerData"
CONFIG = DATA / "spacetime-cli.toml"
CLI = Path(os.environ["LOCALAPPDATA"]) / "SpacetimeDB/bin/2.16.3/spacetimedb-cli.exe"
IDENTITIES = {
    "bitcraft-1": "0xc200acda89ae7d8d46974f9715765605aaa15964f8e1af3b0e6c2e747d916b80",
    "bitcraft-global": "0xc2005a8b6c1b97948819483d5805feb6849a730e8a0b09512fcfeaa2b54b9ff0",
}
TABLES = ("item_list_desc", "extraction_recipe_desc", "crafting_recipe_desc")
COMMON = {
    "Wood Log", "Wood Log Output", "Trunk", "Stick", "Ore Output", "Ore Chunk",
    "Chunk", "Rock Output", "Flint", "Roots", "Fiber Output", "Clay Output", "Clay",
    "Sand", "Sand Output", "Berry", "Berry Output", "Mushroom", "Salt",
}
MIXED_NAMES = {
    name.lower() for tier in range(1, 11)
    for name in (f"T{tier} Berry", f"Tier {tier} Clay Drop", f"Tier {tier} Sand Drop")
}


def f32(value):
    return struct.unpack("f", struct.pack("f", value))[0]


def canonical(value):
    if isinstance(value, list):
        return tuple(map(canonical, value))
    if isinstance(value, float):
        return f32(value)
    return value


def equal(a, b):
    return canonical(a) == canonical(b)


def encode(ty, value):
    if "Product" in ty:
        return [encode(f["algebraic_type"], v) for f, v in zip(ty["Product"]["elements"], value, strict=True)]
    if "Sum" in ty:
        index, payload = value
        variant = ty["Sum"]["variants"][index]
        return {variant["name"]["some"]: encode(variant["algebraic_type"], payload)}
    if "Array" in ty and isinstance(value, list):
        return [encode(ty["Array"], v) for v in value]
    return value


def boost_xp(entries, factor):
    for xp in entries:
        if xp[1] > 0:
            xp[1] = f32(f32(xp[1]) * factor)


class Database:
    def __init__(self, host, name):
        self.host = host
        self.name = name
        assert self.sql("SELECT database_identity FROM st_module")["rows"] == [[IDENTITIES[name]]]

    def sql(self, query):
        output = subprocess.run(
            [str(CLI), "--config-path", str(CONFIG), "sql", "-s", self.host,
             "--yes", "--format", "json", self.name, query],
            check=True, capture_output=True, encoding="utf-8", timeout=120,
        )
        return json.loads(output.stdout)[0]

    def rows(self, query):
        return self.sql(query)["rows"]

    def table(self, name):
        result = self.sql(f"SELECT * FROM {name}")
        return result["schema"], sorted(result["rows"], key=lambda r: r[0])

    def import_table(self, table, schema, rows):
        token = re.search(r'^spacetimedb_token\s*=\s*"([^"]+)"', CONFIG.read_text(encoding="utf-8"), re.M)[1]
        ty = {"Product": schema}
        payload = json.dumps([[encode(ty, r) for r in rows]], allow_nan=False, separators=(",", ":"))
        if table == "crafting_recipe_desc":
            # The full recipe table exceeds the HTTP body limit; the existing reducer accepts one WebSocket call.
            url = self.host.replace("http://", "ws://", 1) + f"/v1/database/{self.name}/subscribe"
            with connect(url, subprotocols=["v1.json.spacetimedb"], open_timeout=15, max_size=32 << 20,
                         additional_headers={"Authorization": "Bearer " + token}) as ws:
                assert "IdentityToken" in json.loads(ws.recv(timeout=15))
                ws.send(json.dumps({"CallReducer": {
                    "reducer": f"import_{table}", "args": payload, "request_id": 1, "flags": 0,
                }}))
                tx = json.loads(ws.recv(timeout=120))["TransactionUpdate"]
                assert "Committed" in tx["status"], tx["status"]
                assert tx["reducer_call"]["request_id"] == 1
            return
        req = Request(
            f"{self.host}/v1/database/{self.name}/call/import_{table}",
            data=payload.encode(),
            headers={"Content-Type": "application/json", "Authorization": "Bearer " + token},
            method="POST",
        )
        with urlopen(req, timeout=120) as response:
            assert response.status == 200


def plan(db):
    all_tables = {t: db.table(t) for t in TABLES}
    items = {(0, i): (tag, rarity[0], wrapper) for i, tag, rarity, wrapper in db.rows("SELECT id, tag, rarity, item_list_id FROM item_desc")}
    items.update({(1, i): (tag, rarity[0], 0) for i, tag, rarity in db.rows("SELECT id, tag, rarity FROM cargo_desc")})
    resources = {r[0] for r in db.rows("SELECT id FROM resource_desc")}
    quest_lists = {r[0] for r in db.rows("SELECT item_list_id FROM quest_drop_desc")}
    changes = {}

    def fields(table):
        return {f["name"]["some"]: i for i, f in enumerate(all_tables[table][0]["elements"])}

    def common(stack):
        tag, rarity, _ = items.get((stack[2][0], stack[0]), ("", -1, 0))
        return rarity <= 1 and rarity >= 0 and tag in COMMON

    def targets(table, transform):
        schema, before = all_tables[table]
        assert before
        after = deepcopy(before)
        for row in after:
            transform(row)
        changes[table] = (schema, before, after)

    item_list = "item_list_desc"
    li = fields(item_list)
    mixed = set()
    approved_mixed = set()
    for row in all_tables[item_list][1]:
        outcomes = [s for _, stacks in row[li["possibilities"]] for s in stacks]
        if any(map(common, outcomes)) and not all(map(common, outcomes)):
            mixed.add(row[li["id"]])
            if row[li["name"]].lower() in MIXED_NAMES:
                approved_mixed.add(row[li["id"]])
    assert len(approved_mixed) == 30
    assert not approved_mixed & quest_lists, "A mixed gathering list now has a quest-drop hook"

    def balance_list(row):
        if row[li["id"]] in approved_mixed:
            for _, stacks in row[li["possibilities"]]:
                for stack in stacks:
                    if common(stack):
                        stack[1] *= 4

    targets(item_list, balance_list)
    extraction = "extraction_recipe_desc"
    ex = fields(extraction)

    def balance_extraction(row):
        xp = row[ex["experience_per_progress"]]
        rid = row[ex["resource_id"]]
        if (rid == 939701809 or rid not in resources or row[ex["cargo_id"]] != 0
                or not xp or xp[0][0] not in (2, 5, 14)
                or row[ex["verb_phrase"]] not in ("Chop", "Mine", "Gather", "Dig", "Chip")):
            return
        outputs = []
        boosted = False
        for drop in row[ex["extracted_item_stacks"]]:
            outputs.append(drop)
            optional, probability = drop
            if optional[0] != 0 or probability <= 0:
                continue
            stack = optional[1]
            if not common(stack):
                continue
            wrapper = items[(stack[2][0], stack[0])][2]
            if wrapper in mixed:
                boosted |= wrapper in approved_mixed
                continue
            assert wrapper not in quest_lists or not wrapper, "A boosted output list has a quest-drop hook"
            boosted = True
            if probability <= 0.25:
                drop[1] = f32(f32(probability) * 4)
            elif probability == 1:
                stack[1] *= 4
            else:
                outputs.extend(deepcopy(drop) for _ in range(3))
        if boosted:
            row[ex["extracted_item_stacks"]] = outputs
            boost_xp(xp, 1.25)

    targets(extraction, balance_extraction)
    crafting = "crafting_recipe_desc"
    cr = fields(crafting)

    def balance_crafting(row):
        station = row[cr["building_requirement"]]
        if (not row[cr["is_passive"]] and station[0] == 0 and station[1][0] not in (0, 26, 127749503, 1913947152)
                and not row[cr["name"]].startswith("Refine ")):
            for field in ("time_requirement", "stamina_requirement"):
                row[cr[field]] = f32(f32(row[cr[field]]) * 0.5)
            boost_xp(row[cr["experience_per_progress"]], 1.5)

    targets(crafting, balance_crafting)
    return changes


def guard(db):
    tables = ("quest_drop_desc", "resource_desc", "staged_extraction_recipe_desc", "staged_crafting_recipe_desc", "staged_item_list_desc")
    if db.name == "bitcraft-1":
        tables += ("crafting_recipe_discovery_item_desc", "crafting_recipe_discovery_cargo_desc", "crafting_recipe_discovery_knowledge_desc")
    return [sorted((json.dumps(r, sort_keys=True) for r in db.rows(f"SELECT * FROM {t}"))) for t in tables]


def signature(plans):
    return {
        name: {
            table: sha256(json.dumps([
                (canonical(b), canonical(a)) for b, a in zip(before, after, strict=True) if not equal(b, a)
            ], separators=(",", ":")).encode()).hexdigest()
            for table, (_, before, after) in changes.items()
        }
        for name, changes in plans.items()
    }


def main():
    parser = argparse.ArgumentParser(description=__doc__)
    parser.add_argument("mode", choices=("preview", "proof", "apply"))
    parser.add_argument("--proof", type=Path)
    args = parser.parse_args()
    host = "http://127.0.0.1:3114" if args.mode == "proof" else "http://127.0.0.1:3100"
    dbs = {name: Database(host, name) for name in IDENTITIES}
    plans = {name: plan(db) for name, db in dbs.items()}
    for name, changes in plans.items():
        for table, (_, before, after) in changes.items():
            count = sum(not equal(a, b) for a, b in zip(before, after, strict=True))
            assert count > 0
            print(f"{name}: {table}: {count} of {len(before)} rows", flush=True)
    if args.mode == "preview":
        return

    live = args.mode == "apply"
    if live:
        assert args.proof is not None
        receipt = json.loads(args.proof.read_text(encoding="utf-8"))
        assert receipt["rules"] == Path(__file__).read_text(encoding="utf-8")
        assert receipt["changes"] == signature(plans), "Live changes differ from the exact changes verified in isolation"
    stamp = datetime.now(timezone.utc).strftime("%Y%m%dT%H%M%SZ")
    backup = DATA / f"production-balance-{args.mode}-before-{stamp}.json"
    with backup.open("x", encoding="utf-8") as stream:
        json.dump({name: {t: v[:2] for t, v in c.items()} for name, c in plans.items()}, stream)
    print(f"Original recipe rows saved to {backup.name}", flush=True)
    guards = {name: guard(db) for name, db in dbs.items()}
    if live:
        assert dbs["bitcraft-1"].rows("SELECT COUNT(*) AS n FROM progressive_action_state") == [[0]], "Station projects are active"

    changed = []

    def restore():
        for name, t in reversed(changed):
            schema, before, after = plans[name][t]
            db = dbs[name]
            current = db.table(t)[1]
            if not equal(current, before):
                assert equal(current, after), "Concurrent recipe edit; refusing to overwrite it"
                db.import_table(t, schema, before)
            assert equal(db.table(t)[1], before), f"Rollback verification failed for {name}/{t}"

    try:
        for name, db in dbs.items():
            for t, (schema, before, after) in plans[name].items():
                assert equal(db.table(t)[1], before), f"Concurrent recipe edit: {name}/{t}"
                changed.append((name, t))
                db.import_table(t, schema, after)
                assert equal(db.table(t)[1], after), f"Unexpected rows after import: {name}/{t}"
                print(f"Verified full row match: {name}/{t}", flush=True)
        assert guards == {name: guard(db) for name, db in dbs.items()}, "Unrelated definitions or discovery mappings changed"
    except Exception:
        restore()
        raise
    if not live:
        restore()
        assert guards == {name: guard(db) for name, db in dbs.items()}
        receipt = DATA / f"production-balance-proof-{stamp}.json"
        with receipt.open("x", encoding="utf-8") as stream:
            json.dump({
                "rules": Path(__file__).read_text(encoding="utf-8"),
                "changes": signature(plans),
            }, stream)
        print(f"Isolated update and rollback verified: {receipt.name}")


if __name__ == "__main__":
    main()
