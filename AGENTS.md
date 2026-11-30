# Integration workspace

Base: GitHub `main` at `ae4e7fc55b18ac51b3a5f0771fb48605a7075b36`.

The user chose to preserve GitHub maps and game systems and add Map01 separately. Do not overwrite Frontier, StoneFord, shared gameplay scripts, the main menu or build settings with legacy Map01 files. Map01 is an isolated environment scene in `Assets/Map01Content/Scenes/Map01.unity`; gameplay integration is deferred.

At the start of work, check `C:/Users/stima/Desktop/KingOrDeath/as_new`. Import only after determining intended use, preserve hashes, and remove only successfully verified files. Do not run simulations unless requested.

The original Desktop project remains unchanged; its full prior state is preserved in branch `backup/local-map01-2026-11-29`. Its in-progress merge is not the integration workspace. Do not run old workspace installation scripts.

Use `Docs/Integration/GitHubBaseHashes.json` to verify that the original GitHub files remain unchanged. Old code under `ArtSource/LocalMap01/LegacyCode` is archival, not an implementation to copy over the current game systems.

The user subsequently resumed environment work: the additive map editor lives in `Assets/MapAuthoring`, editable scenes in `Assets/UserMaps`, rocks in `Assets/RockForge`. No gameplay simulations are authorized. See `Docs/MapEditor/README.md`.

The upstream Frontier/StoneFord binary TerrainData files are corrupt (declared size mismatch, forced text normalization in upstream .gitattributes). Keep those originals untouched. `TerrainRecovery` reconstructs separate assets using only the original Height/Paint/PlantTrees routines and binds them to editor copies and temporary build scenes. Never invoke the destructive upstream Build/Forge methods to fix this. Keep binary .asset overrides in new TerrainData directories.

The in-game map editor is additive under MapAuthoring/Runtime. MapEditorMenuEntry injects a menu button at runtime; do not overwrite the original shell. RuntimeContent contains sanitized visual-only prefabs. User .kodmap files live in persistentDataPath/UserMaps and are separate from Unity .unity maps. Castle slots store a unique participant number and player/bot role. The editor's Test button plays a .kodmap in the CustomMap scene: CustomMapLoader builds the world (player start = keep and troops, bot start = Ashen hall with a WarCamp, trees = Forest terrain trees). See Docs/MapEditor/InGameEditor.md.

TerrainAttachmentEditor binds roots only in independent Assets/UserMaps scenes. It handles our brush and built-in terrain callbacks; skip Undo.isProcessing and synchronize GPU height changes. Keep bridges/water excluded. EditorWorkshop has been grounded without altering the user's terrain; preserve these manual hills.
