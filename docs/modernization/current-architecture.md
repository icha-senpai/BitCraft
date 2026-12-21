# BitCraft modernization audit: current architecture

**Baseline:** local `1.1`, `49db8b70ac954b24695d10bd4fb18f4f02429dab` (upstream 1.1 plus fork changes and T4–T10 Giant Berry Bushes), [Unity 2022.3.62f2](../../ProjectSettings/ProjectVersion.txt). Audit machine and vendor availability are snapshots, not supported-platform promises. Source paths in this set are relative to the repository unless linked otherwise. This audit does not authorize changing a production world or publishing anything.

## Read this set in order

| Document | Use it to |
| --- | --- |
| [Current architecture](current-architecture.md) | Locate owners, data flow, and invariants to preserve. |
| [Dependency compatibility](dependency-compatibility.md) | Choose and pin an editor-specific dependency graph; reproduce first compile blockers. |
| [Unity 6.0 migration](unity-6.0-migration.md) | Get to parity in the first Unity 6 LTS without bundling architectural changes. |
| [Unity 6.7 migration](unity-6.7-migration.md) | Handle cumulative changes, core packages, removed APIs and distribution requirements. |
| [Rendering modernization](rendering-modernization.md) | Port the existing effects to Render Graph without changing their appearance. |
| [Performance baseline](performance-baseline.md) | Reproduce import and player measurements and compare matched scenarios. |
| [Regression testing](regression-testing.md) | Run end-to-end checks with explicit fixtures and failure criteria. |
| [Implementation roadmap](implementation-roadmap.md) | Execute independently reviewable work packages in dependency order. |

**Evidence vocabulary.** *Observed* = reproduced on a named editor/fixture. *Confirmed boundary* = official documentation or installed source shows an unavailable/changed API and a matching repository call or configuration; a failure may be masked in the first compile. *Risk* = behavior or dependency choice still needs the proposed check. *Not applicable* = no relevant use found in the audited paths; recheck transitive/vendor code when available. A package resolving, a C# compile, an offline import, a target player build, and a logged-in runtime test are different milestones. None implies the next.

## Coverage and limits

The tracked-file inventory was taken with `git ls-files` on the baseline, not from a generated Unity project or a private parent checkout. It contains 175,868 paths: 174,626 under `Assets`, 781 under `BitCraftServer`, 140 under `WorldMapClient`, 77 under `BotClient`, 74 under `MobMonitorClient`, 48 under `ApiServer`, 37 under `ProjectSettings`, and 14 under `RelayServer`. Asset counts are **file counts, not counts of reachable objects**: 20 scenes, 4,257 prefabs, 56,327 `.asset` files, 4,549 materials, 54 `.shader`, 122 `.shadergraph`, 39 `.hlsl`, one compute shader, eight VFX Graph assets, 93 USS and no UXML at this revision. There are 6,910 C# and 747 Rust source files repository-wide; generated bindings are included. The audit enumerated source/asset types and packages, searched across them for target-sensitive APIs, traced the subsystems below, inspected pinned package source and installed target API/package metadata, and ran disposable compile probes. It did not inspect every art file visually or execute every code path.

| Scope | Evidence inspected | Additional proof needed before shipping |
| --- | --- | --- |
| Scene, serialization, import, platform and build | Build scene list, Player/Editor/Graphics/Quality settings, asmdefs, main scene, preprocessors, compiler runners, Addressables settings and representative group/entry refs | Full import, object-reference audit, clean Win/macOS/Linux packages and installed native plugins |
| Rendering, camera, effects, UI, input, audio | Tier assets and feature GUIDs, all custom renderer-feature classes, include/keyword scans, camera and physics callers, Rish/Roots source, fallback and vendor boundary | Player frame captures, controller/IME/layout recordings, all real audio/Steam/vendor runtime lanes |
| Gameplay, data and world authoring | Action queue, region scopes/indexes, world generator and uploader, asset conversion and staged imports, original/fork event behavior | Seeded world export comparison, isolated database tests for placement/harvest, progression and region travel |
| Networking and side services | Both C# binding sets, `SpacetimeService`, SDK sources, sign-in/recovery and query code, API and local launcher entry points, dependency/runtime manifests | Same-backend handshake and replay/snapshot tests in a dedicated environment; do not assume replay tool works |
| Performance, QA and operations | Existing markers/tools, compilation probes, baseline machine metadata, test inventory and prior 1.1 evidence | Representative connected player measurements; no FPS, GPU, memory or migration parity certificate is claimed |
| Proprietary variants | Exclusion list, shipped shims, vendor patch/restore tooling, installed FMOD integration | Other licensed source wasn't available to audit; obtain owner/vendor-approved imports, then compile and exercise each required configuration |

## Runtime ownership and flow

```mermaid
flowchart TD
    A["Main scene: title, camera, UI, input and world bootstrap"]
    B["Config selects endpoints and asset profile"]
    C["API login or Steam flow"]
    D["SpacetimeDB global connection"]
    E["SpacetimeDB region connection"]
    F["SDK table caches and subscription callbacks"]
    G["Client prediction, presentation and input queue"]
    H["Authoritative reducers"]
    I["Relay and side services"]
    A --> B --> C --> D --> E --> F --> G
    G --> H --> F
    H --> I
```

- [EditorBuildSettings](../../ProjectSettings/EditorBuildSettings.asset) has one enabled scene, [`Main.unity`](../../Assets/_Project/Scenes/Main.unity). `GameInitializer` stages global and region connection, subscriptions, sign-in, onboarding and recovery; `MainSceneController` coordinates play/build modes and the shared scene. Other scenes are **not interchangeable entries**: `Character Viewer`, `Diorama`, `FXBench`, `RishPlayground`, `ThrowSandbox`, `WorldController`, `HexGridUtil` footprint/interior scenes, `IconsTool`, `T_ModelCombiner`, `T_ResourcePrepare`, `WorldGeneration4.0`, `X_WorldGen` and `X_WorldGenTests` are content or authoring/diagnostic fixtures. Include them in import/editor tests even though the shipping build has one listed scene.
- [Config](../../Assets/_Project/Scripts/Config/Config.cs) selects server-specific URLs and a top-level winter stage; [`development.json`](../../Assets/StreamingAssets/Config/development.json) and [`production.json`](../../Assets/StreamingAssets/Config/production.json) are inputs, not credentials to share. [GameInitializer](../../Assets/_Project/Scripts/GameSystems/Initialization/GameInitializer.cs) resolves the region using global state, waits separately for subscriptions and sign-in, and handles load/reconnect/transfer. [SubscriptionQueries](../../Assets/_Project/Scripts/GameSystems/Initialization/SubscriptionQueries.cs) scopes broad initial state and moving chunk/dimension windows and hands off handles asynchronous to movement. [RequestManager](../../Assets/_Project/Scripts/GameSystems/UserInput/ActionQueue/RequestManager.cs) queues start/finish reducers; the world is authoritative on the server. Cached tables, client visuals, pathfinding and timing are not authority.
- [UserPrefs](../../Assets/_Project/Scripts/Config/UserPrefs.cs) stores auth, settings, InputAction-ID-keyed override JSON, map pins and other UI preferences using `PlayerPrefs`; `ProjectSettings.asset` defines player identity/settings. A migration must preserve keys and action IDs for the same application while using separate test accounts/prefs. User data directories, region module names, world coordinates and existing database rows are not migration scratch space.

## Source ownership by subsystem

| Subsystem and sources | Existing behavior to preserve | Audit follow-through |
| --- | --- | --- |
| `Assets/_Project/Scripts/GameSystems/HexTerrain/HexTileTerrain`, `HexTerrain.cs`, `FloatingOriginManager.cs`, `VisibleEntityManager.cs`, `TerrainInstanceRenderer.cs` | Builds streamed hex geometry and terrain height data, manages visual entities/props and rendering around the player, shifts world-space origin. The shipped no-GPU-Instancer path submits explicit `Graphics.RenderMeshInstanced` batches; ECS in the repo does **not** imply Entities Graphics owns the player world. | [Rendering R05–R07](rendering-modernization.md#pipeline-shaders-and-instancing), T05–T08 and P03/P04 |
| [`CameraController`](../../Assets/_Project/Scripts/GameSystems/Camera/Primary/CameraController.cs), `GameSystems/Camera/Secondary`, `GameSystems/StateRendering`, `StaticAssets/Shaders`, `Settings` | Custom primary gameplay camera; secondary cameras, flyovers/minimap and winter/map transitions. URP per-quality renderers, decals, vignette, generated terrain, fallback outline and snow passes. Preserve camera isolation, layer masks, depth/stencil, HDR/color and effect order. | [Rendering](rendering-modernization.md), U67-02/U67-03 |
| `Scripts/UI/Main` and `WorldSpace`, [`RishInput`](../../Assets/_Project/Scripts/UI/RishInput.cs), [`UIScaler`](../../Assets/_Project/Scripts/UI/UIScaler.cs), `GameInputManager`, `BitCraft.inputactions`, `Assets/Samples/{Rish,Sappy}` | Programmatic Rish/UI Toolkit tree with Roots and Sappy/Motion; separate main/world-space roots, generated static callbacks/state, USS and runtime scale. TMP/UGUI also exist (emoji implementation, labels and editor preprocessors); not a single UI technology. Preserve mouse/gamepad navigation, focus/capture, HUD/tooltip ordering, localization, text, keybind overrides and action cancellation. | D02/D03/D06, U60-04/U67-05, T09–T12 |
| `Scripts/GameSystems/Animations`, `Camera/Secondary`, `GameSystems/Vfx`, `Animation Rigging`, `Timeline` | Animator and authored sequences, skeletons/root motion, secondary camera timelines, custom spring/IK paths, tree falls and Rigidbody/VFX. `Animator` data and shader graphs are not recoverable from a successful C# compile. | U60-05/U67-02/U67-06, T07/T08/T13 |
| `Scripts/GameSystems/Audio`, `ThirdPartyShims/FMOD`, `AudioBanks/FMOD/Desktop`, local `Assets/Plugins/FMOD` | Real branch configuration enables `BITCRAFT_FMOD` for Standalone. Asset event GUIDs, emitter/instance lifetime and source/parameter updates reference the FMOD integration. The inverse-define shim preserves scene/data fields while running silently; it isn't an audio pass. | D08, T14 including quit/reload |
| `StaticData/ScriptableObjects`, `StaticDataSOs`, [`StaticDataUpdater`](../../Assets/_Project/Tools/WorldGeneration4.0/Scripts/Editor/StaticDataUpdater.cs) | Author stable IDs, asset GUIDs and cross-links; `AllToSats` converts to typed `…Desc` rows, and the uploader stages with per-table reducers (including extra traveler knowledge rows) before committing. `IdGenerationProcessor` can replace zero/duplicate IDs during import. Preexisting production-balance conversions and T4–T10 bush links are gameplay, not migration opportunities. | U60-06/U67-07, T15/T16 |
| `Tools/WorldGeneration4.0`, `Tools/WorldGenDOTS`, `ServerSetupWindow`, `WorldRegionDefinition`, `WorldUploader` | Editable world shapes/biomes/spawn masks, DOTS jobs with native data and editor previews, buildings/resources, export and upload to a chosen region. A region is not a Unity scene; separate from root scene loading. [WorldDefinition](../../Assets/_Project/Tools/WorldGeneration4.0/Scripts/WorldDefinition.cs) defines 32×32 terrain hexes per chunk. Do not change region or map sizes, painted layout, or spawn rules for this migration. | D04/R07, U60-06, T16/P07 |
| `Tools/HexGridUtil`, `Tools/IconsTool`, `Tools/ModelCombiner`, `StaticDataSOs/Editor`, `Scripts/Editor` | Edit footprints, interior spawn descriptions, icons, source assets, localization and static data. Some operations are destructive (batch delete, world reset, remote upload). `Editor` folder isolation and private Editor API calls matter. | U60-08/U67-07/U67-08, T17/T18 |
| `Assets/AddressableAssetsData`, `Scripts/GameSystems/AssetManagement`, `Scripts/Editor/Build`, `compilation-check.sh`, `OpenSource` | Address-based asset loading, remote catalog plus local build/import paths, player build hooks, profiles, CI configuration and vendor-free transforms. Windows64 IL2CPP, Mac/Linux Mono are explicitly selected by `AutoBuildTarget`; this is more authoritative than a single desktop PlayerSettings inspector. | D05/D07, U60-07/U67-09, T02/T03/T18 |

### Networking boundary: frozen throughout this effort

| Part | Contract |
| --- | --- |
| Unity client | [SpacetimeService](../../Assets/_Project/Scripts/Lib/SpacetimeService.cs) constructs `DbConnection` for global/region separately, with token, URI, module name, reconnect policy; reflection over generated `RemoteTables` handles cache cleanup. `autogen` and `autogen-global` are **distinct** generated contracts. Runtime SDK NetworkManager pumps `FrameTick()` per connection from `Update`; some offline/editor tools call `FrameTick` themselves. Transcript-level socket recorder uses private SDK fields; [replayer](../../Assets/_Project/Scripts/Utils/NetworkMessageRecorder/NetworkMessageReplayer.cs) explicitly no longer inserts initial snapshots, so it is not a general offline replacement for a server. |
| SDK lock | `com.clockworklabs.spacetimedbsdk` **2.13.0** at `1856cf0ddb6ada9e1bada6535e482d3531a21190`. Preserve application protocol, BSATN schema, SDK bytes and both generated trees. Test UnityLinker, callback ordering, `ClientWebSocket`/platform runtime and preserve registration—not a library or protocol upgrade. |
| Server | `BitCraftServer/packages/game` and `global_module`: Rust dependencies pinned to **2.10.0**; one global DB, one game DB per region. `RelayServer` handles inter-module routing, not Unity transport. No changes to the schema, reducers, stored rows, auth issuer/key data, relay or publish commands. `2.19.0` CLI on the machine and prior debug builds are **not** proven deployed server/runtime compatibility. |
| Side services | `ApiServer` (ASP.NET, auth/purchases/hub, local Hexite Exchange), `RelayServer`, `WorldMapClient` (separate environment/empire data, map file contracts), `MobMonitorClient` (NPC logic), `BotClient` (load/testing) are separately deployed .NET builds. Do not move them into Unity, upgrade their NuGets, regenerate their code, or migrate their data. Run existing tests, compare interfaces through the Unity client. |
| Local operations | [`BitCraft Server.ps1`](../../BitCraft%20Server.ps1) expects a pre-existing world, services and runtime at `127.0.0.1:3100` with a hardcoded `2.16.3` executable. Prior Windows standalone symlink issue in Rust global module is an existing environment issue. Set up a separately authorized test fixture on the actual pinned runtime; don't silently fix the launcher, switch to 2.19, republish or reset a world in this migration. |

### Asset/provenance boundaries

`OpenSource/publish-exclude.txt` and `OpenSource/VendorPatches/manifest.json` define what is not in this checkout. `Assets/_Project/VendorContent` has redistributable *project-side* references; it is not proof the commercial plugin source is installed. Keep FMOD and other licensed files outside Git. Keep GUIDs, fileIDs, assembly names, shader pass tags, VFX/animation assets, Addressables keys and app identity, plus versioned profile/content-state pairs. A reimport may alter YAML formatting, but it must not change IDs, topology or permissions. Capture semantic differences before any planned force-reserialization; a reversible vendor patch includes context from the existing asset format and needs its own check.
