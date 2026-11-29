# Integration workspace

Base: GitHub `main` at `ae4e7fc55b18ac51b3a5f0771fb48605a7075b36`.

The user chose to preserve GitHub maps and game systems and add Map01 separately. Do not overwrite Frontier, StoneFord, shared gameplay scripts, the main menu or build settings with legacy Map01 files. Map01 is an isolated environment scene in `Assets/Map01Content/Scenes/Map01.unity`; gameplay integration is deferred.

At the start of work, check `C:/Users/stima/Desktop/KingOrDeath/as_new`. Import only after determining intended use, preserve hashes, and remove only successfully verified files. Do not run simulations unless requested.

The original Desktop project remains unchanged; its full prior state is preserved in branch `backup/local-map01-2026-11-29`. Its in-progress merge is not the integration workspace. Do not run old workspace installation scripts.

Use `Docs/Integration/GitHubBaseHashes.json` to verify that the original GitHub files remain unchanged. Old code under `ArtSource/LocalMap01/LegacyCode` is archival, not an implementation to copy over the current game systems.
