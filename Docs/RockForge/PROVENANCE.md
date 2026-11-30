# GREENSHIFT Rock Forge

Source: user-supplied `greenshift_rock_forge-0.2.1.zip`, kept unchanged on the user's Desktop. The extracted addon is preserved byte-for-byte in `ArtSource/RockForge/Vendor/greenshift_rock_forge`; archive and member hashes are in `AddonSource.json`. Its manifest declares GPL-3.0-or-later. The Unity export adapter `ArtSource/RockForge/generate_unity.py` is supplied in source under the same SPDX identifier. Original author files and metadata are retained.

The adapter calls the supplied rock generator and baker. It cleans degenerate geometry, triangulates, unwraps, bakes PBR and exports three mesh LODs with a shared base pivot. Normal maps use OpenGL convention; metallic/smoothness maps pack metallic zero in RGB and inverted roughness in alpha. Source roughness is also retained.

Starter: seed 329, six rocks (two boulders, two slabs, two formations), 1024px textures, LOD0 budget 2400. Individual geometry and bake measurements are in `Assets/RockForge/Generated/Starter/manifest.json`. The original high geometry and export meshes are retained in `ArtSource/RockForge/Generated/Starter.blend`.

Game scenery is additive via `Assets/MapAuthoring/Resources/RockForgeOverlay.asset`. Original scene assets and navigation code remain unchanged. `GameOverlay.txt` records placement counts. Editor tests validate assets; no runtime gameplay or performance simulation was performed.
