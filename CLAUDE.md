# AGENTS.md — Orcos 4 (*Orcs Must Die! in Salou*) — Unity 6 Engineering Rules

## 1. Engine & Pipeline (ALWAYS verify `ProjectSettings/ProjectVersion.txt`)
- **Unity Version:** `6000.7.0f1` (Unity 6 LTS)
- **Render Pipeline:** Universal Render Pipeline (`URP 17.7.0`) — use `Universal Render Pipeline/Lit` & `Universal Render Pipeline/Unlit` (NEVER legacy `Standard` shader → causes magenta/pink materials).
- **Input System:** `com.unity.inputsystem` (`6.7.0`) — NEVER use legacy `UnityEngine.Input`.
- **Live MCP / CLI Bridge:** Official `com.unity.pipeline` (`1.1.0`) via `unity` CLI (`--project-path "C:\Users\javie\Desktop\Orcos 4\Orcos4"`).
  - NEVER run `Unity.exe -batchmode` while the interactive Editor is open (`unity status` shows `ready`).
  - NEVER let two subagents edit the same file or call Unity commands concurrently.

## 2. Banned Legacy Unity APIs & Unity 6.7 Roslyn Rules
- **Physics:** ALWAYS use `rb.linearVelocity` and `rb.linearDamping` (NEVER `rb.velocity` or `rb.drag`).
- **Object Lookup:** ALWAYS use `FindAnyObjectByType<T>()` and `FindObjectsByType<T>()` (NEVER deprecated `FindObjectOfType`, `FindObjectsOfType`, `FindFirstObjectByType`, or `FindObjectsSortMode` overloads).
- **URP Offscreen Rendering:** NEVER call `cam.Render()` in an Editor script without assigning `cam.targetTexture = rt` first (otherwise URP throws `BlitFinalToBackBuffer / EndRenderPass`).
- **Roslyn Lifecycle Analyzers (`UAL0010` / `UAL0013`):** NEVER add mutable static fields or static events on `MonoBehaviour`s or Editor classes. Keep state per-instance or pass explicit context structs.
- **Serialization Safety:** NEVER hand-edit `.unity`, `.prefab`, or `.meta` YAML files in plain text. Always modify scenes/prefabs via Unity Editor scripts or Unity MCP commands.

## 3. World Scale & Geographic Coordinates (Port Esportiu de Salou)
- **Scale:** `1 Unity unit = 1 real meter`.
- **World Origin `(0, 0, 0)`:** Club Nàutic Salou centroid (`41.074993° N, 1.131284° E`).
- **Axes:** `+X = East` (Platja de Llevant / Passeig de Jaume I / Fuente Cibernética), `-X = West` (Platja de Ponent / Passeig de Miramar), `+Z = North` (Hotel Planas / PortAventura skyline), `-Z = South` (Mediterranean Sea / Southern Espigón).
- **Elevations (strict non-coplanar layers to prevent z-fighting):**
  - `WaterY = 0.05f`
  - `LandY = 1.45f` (`SalouPortLandmass`)
  - Walkways / Promenade: `LandY + 0.024f` (+ micro-step per segment)
  - Asphalt Roads: `LandY + 0.040f` (+ micro-step per segment)
  - Painted Lines / Safety Arcs: `LandY + 0.070f..0.088f`
  - La Terrassa del Nàutic Deck: `LandY + 0.25f..0.34f`
- **Reference GIS Files:**
  - `C:\Users\javie\Desktop\Orcos 4\Concept Art\SALOU_REAL_SCALE_AUDIT.md`
  - `C:\Users\javie\Desktop\Orcos 4\Concept Art\salou_geo_anchors.json`

## 4. Character, Enemy & Weapon 3D Pipeline (Blender 5.2.3 LTS + Zero-Pink URP)
- **Blender Executable:** `C:\Program Files\Blender Foundation\Blender 5.2\blender.exe` (`--background --python`).
- **Playable Heroes (5 Real Friends, Pure Quaternius Outfits + Unique Sculpted Faces):**
  - `JavierCallejo` (`1.80m`), `DavidFlores` (`1.90m`), `NachoDelPaso` (`1.70m`), `MihailYavorov` (`1.85m`), `Vadillo` (`1.80m`).
  - Use ONLY official Quaternius modular armor/outfits — NEVER primitive boxes/rectangles on armor.
  - Trim occluded base-body torso/forearm vertices underneath clothing so zero skin z-fights through tunics.
  - Set `CharacterController.skinWidth = 0.02f` and `cc.center.y = height * 0.5f + 0.02f` so boots sit flush on the pavement without sinking.
- **Weapon FBX Axis Rule:** Always set `importer.bakeAxisConversion = true;` on weapon FBXs so `WeaponSocket_R` aligns the weapon tip forward & upward naturally (never backwards/downwards).
- **Zero-Pink Material Rule:** Clear stale `importer.RemoveRemap` entries before reimporting FBXs, create explicit native `Universal Render Pipeline/Lit` `.mat` assets, remap with `importer.AddRemap`, and verify `ScenePinkMats == 0 && PrefabPinkMats == 0`.

## 5. Scene Rebuild Order (Strict Sequential Order on Port 7800)
1. `unity recompile --project-path "C:\Users\javie\Desktop\Orcos 4\Orcos4"`
2. `Orcos 4/Build Port de Salou 3D Scene`
3. `Orcos 4/Apply Stylized Mediterranean Textures & Water`
4. `Orcos 4/Build Salou Surroundings (Beaches, Passeig Jaume I & Miramar)`
5. `Orcos 4/Setup 5 Heroes (Prefabs + Animator + Showcase)`
6. `Orcos 4/Setup Playable Gameplay Sandbox in PortDeSalou`

## 6. Verification Checklist Before Finishing Any Feature
- `unity recompile` → **0 errors, 0 warnings**
- `console status` → **0 errors** in Editor AND Play Mode
- Zero-pink audit across scene & `Assets/Prefabs` → **0 pink materials**
- Visual inspection of generated Unity renders + live Play Mode capture before reporting done.
