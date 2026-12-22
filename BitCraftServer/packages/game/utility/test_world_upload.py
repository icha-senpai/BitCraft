#!/usr/bin/env python3
"""Exercise the upload finalizer on a disposable SpacetimeDB standalone instance."""

import argparse
import concurrent.futures
import http.client
import json
from pathlib import Path
import re
import socket
import subprocess
import tempfile
import time


class Fixture:
    def __init__(self, port, name, token=None):
        self.port = port
        self.path = f"/v1/database/{name}"
        self.token = token

    def request(self, method, path, body=None, content_type="application/json"):
        headers = {"Content-Type": content_type}
        if self.token:
            headers["Authorization"] = f"Bearer {self.token}"
        connection = http.client.HTTPConnection("127.0.0.1", self.port, timeout=120)
        try:
            connection.request(method, path, body, headers)
            response = connection.getresponse()
            return response.status, response.read().decode()
        finally:
            connection.close()

    def call(self, reducer, *args, error=None):
        status, body = self.request("POST", f"{self.path}/call/{reducer}", json.dumps(args, separators=(",", ":")))
        if error is None:
            assert 200 <= status < 300, (reducer, status, body)
        else:
            assert status >= 400 and error in body, (reducer, status, body)

    def sql(self, statement):
        status, body = self.request("POST", f"{self.path}/sql", statement, "text/plain")
        assert status == 200, (status, body)
        return json.loads(body)[0]["rows"]


def test_parameters():
    source = (Path(__file__).resolve().parents[1] / "src/messages/static_data.rs").read_text(encoding="utf-8")
    fields = re.search(r"pub struct ParametersDesc \{(.*?)\n\}", source, re.S).group(1)
    result = {}
    for name, kind in re.findall(r"pub (\w+): ([^,]+),", fields):
        if kind.startswith("Vec<"):
            result[name] = []
        elif kind.startswith("Option<"):
            result[name] = {"none": []}
        elif kind in {"i32", "u32", "f32", "f64"}:
            # Keep normal simulation from interfering with fixture assertions.
            result[name] = 600000 if name.endswith(("tick_millis", "tick_rate_milliseconds")) else 0
        else:
            raise ValueError(f"Add a fixture value for ParametersDesc.{name} ({kind})")
    return dict(result, daytime=1200, nighttime=600, traveler_tasks_times_of_day=[12])


def terrain_chunk(size, x, z):
    cells = 32 * 32
    return dict(
        chunk_index=z * 1000 + x + 1, chunk_x=x, chunk_z=z, dimension=1,
        biomes=[1 + x * 4 // size] * cells, biome_density=[0] * cells,
        elevations=[3] * cells, original_elevations=[3] * cells,
        water_levels=[4 if z < size // 10 else 0] * cells,
        water_body_types="00" * cells, zoning_types="01" + "00" * (cells - 1),
    )


def verify(fixture, wasm, size, interrupt_activation):
    status, body = fixture.request("PUT", fixture.path, wasm.read_bytes(), "application/wasm")
    assert status in (200, 201), (status, body)
    fixture.call("init_region_info", size, size, 1, 1)
    fixture.call("start_generating_world", size, size, 1, 1)
    resource_log = dict(
        version=0, world_width=size, world_height=size, resource_clumps=[], resources=[], random=dict(seed=0, x=0, y=0)
    )
    fixture.call("insert_resources_log", resource_log, error=f"Expected {size * size} overworld chunks, found 0")
    assert fixture.sql("SELECT * FROM world_upload_status") == []
    params = test_parameters()
    fixture.call("import_parameters_desc", [params])
    biomes = ("CalmForest", "PineWoods", "SnowyPeaks", "BreezyPlains")
    fixture.call("import_enemy_ai_params_desc", [
        dict(
            id=i * 2 + j + 1, enemy_type={"GrassBird": []}, biome={biome: []},
            avg_herd_size=1, var_herd_size=0, herds_per_chunk=density, roaming_distance=10,
            spawn_eagerness=1, time_of_day_start=0, time_of_day_end=24, spawn_frequency_minutes=60,
        )
        for i, biome in enumerate(biomes)
        for j, density in enumerate((0.5, 0.125))
    ])

    def seed_z(z):
        # Bulk seeding only; the actual insert_resources_log and scheduler run below.
        for x in range(0, size, 16):
            fixture.call("import_terrain_chunk_state", [terrain_chunk(size, xx, z) for xx in range(x, min(x + 16, size))])

    with concurrent.futures.ThreadPoolExecutor(max_workers=6) as workers:
        for _ in workers.map(seed_z, range(size)):
            pass

    fixture.call("insert_resources_log", dict(resource_log, world_width=size + 1), error="dimensions do not match")
    assert fixture.sql("SELECT * FROM world_upload_status") == []
    started = time.monotonic()
    fixture.call("insert_resources_log", resource_log)
    saw_pending = False
    herds_at_pause = None
    while time.monotonic() - started < 180:
        (phase, processed, error), = fixture.sql("SELECT phase, processed, error FROM world_upload_status")
        # The SQL endpoint encodes SATS sums as [variant index, payload].
        if error != [1, []]:
            assert interrupt_activation and herds_at_pause is None and phase[0] == 3, (phase, error)
            assert "Missing static parameters" in str(error), error
            assert fixture.sql("SELECT * FROM region_control_info WHERE initialized = true") == []
            assert fixture.sql("SELECT * FROM resources_regen_loop_timer") == []
            herds_at_pause = sorted(fixture.sql("SELECT entity_id FROM herd_state"))
            fixture.call("import_parameters_desc", [params])
            fixture.call("resume_world_upload")
        elif phase[0] == 4:
            break
        elif phase[0] == 2 and processed > 0 and not saw_pending:
            saw_pending = True
            assert fixture.sql("SELECT * FROM region_control_info WHERE initialized = true") == []
            assert fixture.sql("SELECT agents_enabled FROM config") == [[False]]
            fixture.call("insert_resources_log", resource_log)
            if interrupt_activation:
                fixture.call("import_parameters_desc", [])
            else:
                fixture.call("resume_world_upload")
            (after_phase, after_processed), = fixture.sql("SELECT phase, processed FROM world_upload_status")
            assert after_phase[0] > 2 or after_processed >= processed
        time.sleep(0.025)
    else:
        raise AssertionError("World finalization never reached Ready")

    assert saw_pending
    assert fixture.sql("SELECT initialized, allow_players, allow_player_spawns FROM region_control_info") == [[True, True, True]]
    assert fixture.sql("SELECT agents_enabled FROM config") == [[True]]
    assert fixture.sql("SELECT version FROM location_cache") == [[0]]
    assert fixture.sql("SELECT id FROM world_upload_job") == []
    assert fixture.sql("SELECT scheduled_id FROM world_upload_timer") == []
    assert len(fixture.sql("SELECT scheduled_id FROM resources_regen_loop_timer")) == 1
    herds = sorted(fixture.sql("SELECT entity_id FROM herd_state"))
    locations = fixture.sql("SELECT entity_id, x, z FROM location_state")
    assert len(herds) == size * size * 5 // 8, len(herds)
    assert sorted([row[0]] for row in locations) == herds
    assert len({tuple(row[1:]) for row in locations}) == len(herds)
    assert not interrupt_activation or herds == herds_at_pause
    fixture.call("resume_world_upload")
    fixture.call("insert_resources_log", resource_log)
    assert sorted(fixture.sql("SELECT entity_id FROM herd_state")) == herds
    assert len(fixture.sql("SELECT scheduled_id FROM resources_regen_loop_timer")) == 1
    print(f"{size}×{size}: Ready in {time.monotonic() - started:.1f}s; {len(herds)} herds, one agent timer, no pending job.", flush=True)


def main():
    parser = argparse.ArgumentParser(description=__doc__)
    parser.add_argument("--standalone", type=Path, required=True, help="Path to spacetimedb-standalone executable")
    parser.add_argument("--wasm", type=Path, required=True, help="Path to built game module")
    parser.add_argument("--stress", action="store_true", help="Also test 6,400 chunks and 4,000 herds")
    args = parser.parse_args()
    with tempfile.TemporaryDirectory(prefix="bitcraft-world-upload-") as directory:
        data = Path(directory)
        with socket.socket() as listener:
            listener.bind(("127.0.0.1", 0))
            port = listener.getsockname()[1]
        with (data / "server.log").open("w+", encoding="utf-8", errors="replace") as log:
            proc = subprocess.Popen(
                [str(args.standalone.resolve()), "start", "--listen-addr", f"127.0.0.1:{port}",
                 "--data-dir", str(data / "db"), "--jwt-priv-key-path", str(data / "private.pem"),
                 "--jwt-pub-key-path", str(data / "public.pem"), "--non-interactive"],
                stdout=log, stderr=subprocess.STDOUT,
            )
            try:
                fixture = Fixture(port, "world-upload-recovery-fixture")
                deadline = time.monotonic() + 20
                while True:
                    if proc.poll() is not None or time.monotonic() > deadline:
                        raise RuntimeError("Standalone did not start")
                    try:
                        code, _ = fixture.request("GET", "/v1/ping")
                        if code == 200:
                            break
                    except ConnectionError:
                        pass
                    time.sleep(0.05)
                code, payload = fixture.request("POST", "/v1/identity")
                assert code in (200, 201), code
                fixture.token = json.loads(payload)["token"]
                verify(fixture, args.wasm, 16, interrupt_activation=True)
                if args.stress:
                    verify(Fixture(port, "world-upload-scale-fixture", fixture.token), args.wasm, 80, interrupt_activation=False)
            finally:
                proc.terminate()
                proc.wait(timeout=10)


if __name__ == "__main__":
    main()
