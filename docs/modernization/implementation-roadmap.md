# Implementation roadmap: independent work packages

This is the **handoff**, not permission to run changes now. Start from `49db8b70ac954b24695d10bd4fb18f4f02429dab` or agree on a newer baseline and repeat the inventory. Target Unity 6.0 LTS for parity, then 6.7 LTS for delivery. Preserve gameplay, visuals, IDs, endpoint/auth/wire behavior and existing deployment characteristics. **No SpacetimeDB upgrade, schema changes, generated binding regeneration, or backend feature edits.** No public push, upload, destructive reset or live instance access without explicit authorization.

## Execution rules and graph

- Use automation in an isolated **new task branch/worktree**, never the open `D:\Code\BitCraft` checkout. Keep baseline 2022 and accepted 6.0 worktrees/editor installations intact. Versioned examples: `unity6-baseline`, `unity6-0-parity`, `unity6-0-rendergraph`, `unity6-7-parity`; tags/commits are local until approval. Each package below has an independent diff and evidence; use separate branches for work that can run in parallel. Single owner for conflicts in `Packages/manifest.json`/lock, shared serialized renderers and PlayerSettings per checkpoint; review conflicts rather than overwriting.
- A work package record should include **source revision, editor patch, before/after version graph, assets/references changed, test IDs and exact commands, output/build IDs, rejected approaches, manual gaps and rollback anchor**. Mark `blocked` when a required OS/vendor/test fixture is unavailable. Do not make a fix pass by removing tests, replacing a real branch with a shim, disabling an existing feature or globally weakening code stripping/shader checks.
- Do not expect UPM upgrade recommendations to stay constant. Save raw input/normalized manifest+lock. Keep 11 Git pins frozen until their own scoped fixes; review source diffs and pin changed forks. Code/assets/settings in this roadmap are to be changed only by the future implementation work, not during the audit. Licensed assets, local configs, secrets, logs with tokens and DB data stay outside Git.

```mermaid
flowchart TD
    A["WP00: Reference and fixture"]
    B["WP10: Unity 6.0 project and graph"]
    C["WP11: Build blockers and dependencies"]
    D["WP12: 6.0 compatibility rendering"]
    E["WP13: UI, input, playback and audio parity"]
    F["WP14: Tools, assets, static data and client parity"]
    G["WP18A: Accept 6.0 reference"]
    H["WP15: Render Graph on 6.0"]
    I["WP18B: Accept 6.0 Render Graph"]
    J["WP20: Unity 6.7 core graph and policy"]
    K["WP21: ID, camera and editor blockers"]
    L["WP22: DOTS, tooling, importer and data"]
    M["WP23: UI and real vendor/audio"]
    N["WP24: Content and installed players"]
    O["WP25: Stage verification and delivery decision"]
    A --> B --> C
    C --> D --> G
    C --> E --> G
    C --> F --> G
    D --> H
    H --> I
    G --> I --> J
    J --> K --> N
    J --> L --> N
    J --> M --> N
    N --> O
```

WP15 can start after the compatibility rendering reference is captured; acceptance WP18B waits for the 6.0 integration gate. WP21/WP22/WP23 can prepare source fixes/tests in parallel, but dependency-first compile gates may mask downstream errors until integrated. WP24 may prepare the isolated packaging environment in parallel; release validation waits for all code/data/render blockers. If 6.0 is shipped as an interim product, it may remain in compatibility mode following a separate product decision; 6.7 may not.

### WP00 — Freeze baseline and test surface

- **Depends on:** none. **Touch scope:** evidence and disposable copies only. Use `current-architecture.md`, both `Packages` files, Player/Graphics/Quality settings, `BitCraft.inputactions`, both generated bindings, `AutoBuildTarget`, current static export and operator artifacts.
- **Procedure:** record source and editor hashes, installed platform modules and license/provider matrix; archive old player/catalog/content-state and settings/targets, GUID/reference manifests, static-data rows, world seed and representative captures. Record backend/server binary version in use, not just current `spacetime --version`. Obtain sealed test snapshot and test players on independent endpoint/keys (T04–T06), or mark server-dependent tests blocked and ask owner for the minimal fixture. Establish reproducible P00–P07 references including the no-FMOD lane. Keep any paid imports outside Git.
- **Accept and verify:** a second agent can reproduce old editor start, content IDs, approved test fixture and known failures from a one-page run record; representative T01/T02/T03/T15/P00 references saved. No baseline launch or live data operation without an approved environment.
- **Rollback:** don't modify original files; discard scratch and use stored hashes/artifacts. New observations can invalidate prior assumptions but don't justify changing the reference commit mid-comparison.

### WP10 — Establish the Unity 6.0 editor and graph

- **Depends on:** WP00. **Touch scope:** approved Unity patch, `ProjectVersion`, required package changes and separately reviewed editor/settings normalization. D01, U60-01.
- **Procedure:** select a 6000.0 patch and its IL2CPP/platform support after release-note and entitlement check; installed `6000.0.85f2` is a reproduced point, not mandatory. Clone scratch first, set native Git PATH, run unaccepted API probe and capture changed manifest+lock, compare official release/installed core. Choose package pins by minimum lift and vendor compatibility. Don't retain legacy URP/TMP forks blindly and don't take Cinemachine major upgrade yet. Document OpenUPM scopes, all Git URLs/SHAs, selected packages and runtime modules. Separate normalization from behavior code.
- **Accept and verify:** same UPM graph on two clean imports with approved diffs, logical target scenes/profile/backend untouched, no unauthorized dependency. Known compile blockers can remain **only** on this checkpoint, enumerated for WP11. Verify T01 package part and compare docs probe. No vendor artefacts published.
- **Rollback:** switch back to unconverted old-editor checkout with original version+manifest+lock, not open the partly saved 6.0 directory under 2022. Preserve prior Library/cache for repeatability.

### WP11 — Resolve 6.0 compilation and package/tool bindings

- **Depends on:** WP10. **Touch scope:** narrow Kyub/TMP, Roots FontAwesome, SDK host/linker only if demonstrated, generators and affected toolbox. D02/D03/D06/D07/D10.
- **Procedure:** fix two Kyub API breakpoints against target uGUI TMP, preserve prefab/script IDs and wrapping; compile basic renderers before touching unrelated game logic. Correct Roots editor JSON assembly/name, not Plastic dependency. Validate generators/SourceGenerator labels and re-pin their source only if needed. Compile to reveal downstream failures. When API Updater indicates `UnityUpgradable`, run accepted updater on a private checkpoint, compare, keep only proven changes. Preserve `BITCRAFT_FMOD` real lane vs silent shim; if other packages fail reproducibly, fix their narrow contract and record exact version/source. Verify compile helper discovers configuration and fails on a scratch deliberate error.
- **Accept and verify:** T01 clean C# in both required configurations and no new missing assembly/duplicate DLL, T11 emoji input/layout preliminary test, T17 generator/inspector smoke. Project can enter Play Mode offline. Add/rerun a targeted failure regression for changed package behavior or explain why only manual verification is possible.
- **Rollback:** revert each package/source edit plus matching lock; use the 2022 cohort if a plugin can't be qualified. Do not keep a disabled feature in the parity candidate without owner scope change.

### WP12 — Achieve 6.0 compatibility-renderer fidelity

- **Depends on:** WP11. **Touch scope:** URP-linked settings/shaders/feature fixes directly necessary for parity; no new graphics features. U60-02/U60-03/U60-10, R01–R09.
- **Procedure:** verify **Compatibility Mode (Render Graph Disabled)** in the actual settings, every renderer feature/fileID and material reference, pipeline HDR/depth/opacity and all tier/camera mappings. Capture T07/T08 reference and candidate frames on fixed routes. Fix only verified changes (import formats, shader includes and variants, audio/lighting masks, effect behavior) while legacy rendering is still available. Avoid rebakes, auto color grading, disabling outline/snow or switching API as fixes.
- **Accept and verify:** built-player screenshots/frame debugger preserve hover (depth tested and through geometry), weather/sky/fog, water, decals, map/camera/overlay behavior and release variants for all tiers. T07/T08 plus P05 reference; full optional-vendor lane labeled verified or blocked.
- **Rollback:** revert affected renderer assets/settings/shaders as a set; restore matching Addressables pair; if GraphicsSettings reserialized, use preceding conversion checkpoint rather than force an old editor to process the changed assets.

### WP13 — 6.0 input, UI, audio and camera parity

- **Depends on:** WP11; final visual test can consume WP12 artifacts. **Touch scope:** U60-04/05/09, D02/D03/D06/D08/D10 host-side concerns.
- **Procedure:** compare `RishInput` and event propagation/focus before porting callbacks, fix exact private-member issues and preserve UI scale/font/layout and InputAction IDs. Keep Cinemachine 2.x, gameplay camera behavior, fixed timestep and meshes/animator references. If documented PhysX torque change affects authored tree/fragment motion, reproduce and adjust only that behavior. Validate real FMOD event/bank/stop and silent fallback separately; verify Steam optional path. Don't switch scripting backend or netcode.
- **Accept and verify:** T09–T14, T04 authentication smoke, measured P06/visual cases same user intent. Repeated Play Mode/logout doesn't duplicate registries, input, camera events or audio; light native tests prove installed launch, not just editor.
- **Rollback:** per-concern small commits for UI style/input schema/camera/physics/audio; revert together with corresponding packages and test migration of saved prefs from backup. No global preference wipe.

### WP14 — 6.0 authoring, serialization and unchanged network/data

- **Depends on:** WP11 and WP00 fixture approval for live integration, not WP13 implementation. **Touch scope:** U60-06/07/08/09, D04/D05/D07/D10; Unity editor adapters and fixture/test code only.
- **Procedure:** compile worldgen and all editing scenes, test clean/incremental imports, Undo/redo, inspect `StaticDataUpdater` offline `AllToSats` projection and stable recipe IDs for all original/fork content. Generate same-seed terrain/site fixture and compare output; quarantine unexplained baseline divergences. Prove untouched SDK bindings/schema with file digests, and if a managed-stripping issue is observed add narrow Unity linker roots. Only in disposable B/C run representative subscriptions, reconnect and region transfer; `WorldUploader` and static data upload must never reach real server. Verify toolchain symlink environment independent of engine migration; no Rust rewrite.
- **Accept and verify:** T04–T06/T15–T19, P07, byte/logical comparison as appropriate, known migration-induced changes explained and verified. SDK and runtime backend versions, tables/reducers and world snapshots unchanged. Resource registry still discovers T4–T10 bushes; no missing items/sites after import.
- **Rollback:** remove authoring adapter and restore asset snapshot/reference outputs, export manifests and standalone fixture; discard fixture. Candidate never overwrites the baseline DB or content catalog.

### WP18A — Accept the 6.0 compatibility checkpoint

- **Depends on:** WP12, WP13, WP14. **Touch scope:** build/test artifacts and explicit local commit/tag; repo build tooling only where required.
- **Procedure:** build paired local player+bundles per supported target via upload-free CI, run T01–T20 as applicable, review quantitative differences and residual risks, archive reference/candidate. Keep GUI authoring and safety branches, run real native/fallback configurations independent of pure compiler results.
- **Accept and verify:** complete 6.0 parity sign-off by test ID and archived artifacts; known baseline and deliberate non-applicable cases recorded. A blocked required fixture means checkpoint pending, not green.
- **Rollback:** select archived old player/catalog and old-editor worktree; do not down-convert candidate assets or “repair” any live DB. Record rollback smoke outcome T20.

### WP15 — Implement Render Graph on Unity 6.0

- **Depends on:** WP12 captures; WP18A required to accept combined result, not to implement. **Touch scope:** R01–R09; outline, snow/fog, debug, vendor passes, tests.
- **Procedure:** implement [explicit pass/frame contract](rendering-modernization.md#port-only-the-required-passes-with-a-real-frame-contract). Separate outline; snow/exclusion/footprints/fog; debug migration commits. Size/cull/camera-scoped resources; preserve alpha/cutout/through-geometry semantics and snow stencil bits. Compare against compatibility-mode frames with this same engine/package build. Guard APIs removed at 6.4; resolve actual vendor pass coverage or label blocked, not default off. Do not add GRD/SSR/new GI/culling changes.
- **Accept and verify:** T07/T08 under both paths including empty-mask-after-nonempty, cameras/interiors/map/resizing/MSAA/forward variants, old/new T02 shader bundle test, P05/RG dependency/captures. No legacy pass required for 6.7. Test `RecordRenderGraph` in actual player build rather than only compiling.
- **Rollback:** revert graph ports or use previous 6.0 compatibility cohort and settings with same content. Legacy fallback **cannot** be rolled back independently on 6.7; use complete known-good 6.0 instead.

### WP18B — Accept the 6.0 Render Graph checkpoint

- **Depends on:** WP18A, WP15. **Touch scope:** validated artifact/commit selection only.
- **Procedure:** merge parity and graph work on the isolated branch, switch approved renderer mode, rebuild paired assets and rerun T01–T20 for changed areas with emphasis on T02, T07/T08, P05 and T20. Preserve compatibility comparison build separately.
- **Accept and verify:** all required Graph paths pass on Unity 6.0 without the legacy compatibility toggle; archive side-by-side reference and outputs, commit/tag local. Required for WP20.
- **Rollback:** select WP18A artifacts and unchanged backend; no mixing old shaders/bundles with newer players.

### WP20 — Establish the Unity 6.7 package/core and policy checkpoint

- **Depends on:** WP18B. **Touch scope:** editor/version/config, core package normalization and package manager policy, no game feature edits. U67-01/U67-04/U67-08.
- **Procedure:** choose approved 6.7 LTS patch and install modules. Start on a fresh copy of the accepted 6.0 Graph tree; review 6.1 through 6.7 guides in order. Save input and resolved graphs and `PackageManager.policy` when generated; qualify trusted Git dependencies via authorized source controls. Use explicit project-local logs. Record safe appraisal of Build Profiles diagnostics defaults while keeping Cloud unlinked. Do not retain removed compatibility flag or downgrade editor-bound core to bypass a source error.
- **Accept and verify:** T01 package gate, review actual core metadata and package/security policy, editor version/report captured; known unresolved compiler/renderer issues listed by full diagnostic before fixing. No unexpected Cloud affinity or registry trust change.
- **Rollback:** discard converted checkpoint or reset disposable branch to WP18B and recreate Library with 6.0. Keep old package trust settings/archives, don't edit user's global trust.

### WP21 — Fix 6.7 typed IDs, camera conversion and editor compile blockers

- **Depends on:** WP20. **Touch scope:** U67-02/03/08; ID-related source, Motion/UIEffect, manifest decision for AssetBundle Browser and Cinemachine.
- **Procedure:** migrate to typed identity/object-key semantics; no truncation, preserve collection symmetry, avoid private SceneHierarchy reflection without guarded alternative. Sort camera repairs: code/API → targeted Cinemachine Converter → reference reconciliation and scripted data checks, no change to primary gameplay framing. Remove deprecated AssetBundle Browser if confirmed unused for shipped workflows (document replacement), otherwise migrate typed IMGUI tree or vendor update. Independently preserve TMP/Roots fixes; recompile after each dependent layer.
- **Accept and verify:** T01/T07/T10/T11/T12/T13/T17; no old untyped TreeView/`GetInstanceID` stalls in active code or approved vendor builds. Camera assets and clips preserve targets, blend, timeline, events, controls and coverage. Repeat camera/actor VFX pooling and keying.
- **Rollback:** save old camera objects/assets/settings and package cohort together before converting; drop individual fixes while working on 6.7 candidate as appropriate, reopen only complete WP18B for fallback. Don't run a converter against the original repo.

### WP22 — Certify 6.7 DOTS, tool import, data and server contract

- **Depends on:** WP20; builds may need WP21/23 compile blockers resolved. **Touch scope:** U67-04/07/10, D04/D10; ECS hosting/editor data things only.
- **Procedure:** compare actual package source and compile errors to the guide (managed APIs, single playback, subscene data); port only found usages, preserve runtime architecture. Test Asset Database incremental effects and make explicit dependencies if needed. Hold existing serializers/IDs; isolate any proposed YAML-only reserialization and patch-context regeneration. Repeat T15/T16, both branches of burst/jobs and server compatibility cases without replacing SDK or updating backend.
- **Accept and verify:** T04–T06/T15–T17/T19 plus P07; fixed-seed sites/spawn/export preserved, native container use bounded, whole topology/accounts and IDs stable. Approve any cause of field/value difference before proceeding. No existing worlds touched.
- **Rollback:** retain old asset identities, snapshots and known-good package cohorts, revert importer/data-specific changes, discard fixtures; native caches not reusable across versions.

### WP23 — Certify 6.7 UI, audio and licensed variants

- **Depends on:** WP20; final combined verification after WP21. **Touch scope:** U67-05/06, D02/D03/D06/D08/D09, theme/importer choices.
- **Procedure:** run theme priority scan; use documented legacy setting only if it preserves intended output and make it explicit. Repair actual CSS/event/input changes and cover both Toolkit and TMP. Update/re-pin real FMOD only to verified 6.7-supporting patch, preserve banks/events/native/meta and handle unload/shutdown lifecycle. Review vendor Graph shims and any paid code in a private project; don't add binaries to public repo or silently regress to shims. Recheck Playables and audio API uses in imported code; port only hits with tests.
- **Accept and verify:** T09–T14, T17, P06, T07/T08 for renderer variants. Real audio/DSP audible in Player and no release/quit crash, separate fallback behavior proven; fonts/IME/pointer/controller preserved.
- **Rollback:** theme toggle/assets can revert with matched import and CSS; restore plugin/meta/bank set as a unit on known-good editor. Preserve approved licensing/notices and older local plugin package.

### WP24 — Build reproducible content and installable 6.7 players

- **Depends on:** WP20, WP21, WP22, WP23. **Touch scope:** U67-08/09, CI/build profiles, packaging only, no live publish.
- **Procedure:** build complete player+catalogs on declared platforms (native hosts for certification); DIAG explicit without cloud relinking, BuildPlayer outputs outside source directories. Validate app-local VC DLLs and native packages after zip/unzip, Steam and FMOD dynamic loading, macOS signature/architecture, Linux runtime paths. Test stale/mismatched catalog cannot contaminate old clients. Run clean module/profiles/compile wrapper manifest comparison and seeded local deploy dry run.
- **Accept and verify:** T01–T04/T14/T18/T20, P01. Old/New profiles don't share incompatible content roots. Remote release scripts disabled/dry, artifact identifiers and checksum archived, fail-fast on partial installs or missing package. Required platform unverified = blocked release.
- **Rollback:** reinstall paired previous player+catalog, do not reuse new content state or remove old hosted bundles; revert distribution scripts/profile set, not individual VC DLLs or unrelated shared runtimes.

### WP25 — Release rehearsal, parity sign-off and operational handoff

- **Depends on:** WP24. **Touch scope:** evidence and local candidate artifacts; any real delivery needs explicit authorization.
- **Procedure:** compare P00–P07 to 2022 and accepted 6.0 Graph; investigate regressions, classifying failed or unavailable tests exactly. Run the complete T01–T20 matrix on required local cohort with the same backend and paired old-client control. Record known issues/patch rationale, playbook for install/launch/catalog, and how to reproduce smoke/failure/reconnect without production. Review git diff for no backend/schema/bindings changes, no vendor binaries/secrets, no unrelated map/recipe edits.
- **Accept and verify:** compiled + imported + built + parity evidence for each claim, verified clean install, compatible data and backend, named sign-off and active rollback. State any intentionally excluded platform/vendor case and reasoning. No game architecture modernization opportunistically included. Confirm original backend path/version/port remain unchanged unless separately approved outside this plan.
- **Rollback:** if any live publication is later authorized and fails, stop offering candidate player/catalog as a unit, restore known-good channel manifests and paired previous bundle set, maintain both artifacts and content-state files, verify old player against unchanged backend, use approved data restoration only if an independent data incident occurred. Notify owner with test/evidence, not speculative hotfixes.
