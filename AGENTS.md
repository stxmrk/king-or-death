# KING OR DEATH collaboration

- At the start of every task, inspect `as_new/` for new files. It is the user's asset inbox, not a periodically polled service.
- Import new assets into their appropriate project locations. Ask the user if intended use or replacement is ambiguous.
- Keep an import manifest with source/destination paths and SHA-256 hashes. Remove only successfully imported inbox files after verifying their destination and Unity import. Leave unprocessed/newly changed files intact.
- Preserve existing work and updates from GitHub. Never force-push.
- Current priority: terrain, map dressing and presentation. Do not run gameplay simulations or performance scenarios until the user asks to resume them. Compilation and static Editor scene rendering are allowed for verifying imports.
- Construction is free-positioned and follows terrain. Do not snap buildings to grid cells or flatten terrain automatically. Reject water, excessive slope/height variation and physical overlap.
