# Easy Tags for Jellyfin

Automatically add tags and genres to movies, shows and videos based on the folder they live in.
Handy for parental controls: tag everything in a `Family Friendly` folder, then use
**Allow items with tags** (or **Block items with tags**) on a user's Parental Control tab.

## Install

1. Jellyfin → **Dashboard → Plugins → Repositories → +**
   - Name: `Easy Tags`
   - URL: `https://raw.githubusercontent.com/AzidestaGit/jellyfin-easy-tags/main/manifest.json`
2. **Catalog** → **Easy Tags** → Install, then restart Jellyfin.

## Use

- **Dashboard → Plugins → Easy Tags**: add rules (path contains → tag and/or genre).
- Runs on the **Apply Easy Tags rules** scheduled task (every 30 min by default).
  Change the schedule or run it manually in **Dashboard → Scheduled Tasks**, or click
  **Save and run now** on the plugin page.
- **Dry run** logs what would change to **Dashboard → Logs** without touching tags.

## Notes

- Built for Jellyfin **12.2**. Plugins must match the server version, so a major Jellyfin
  upgrade needs a rebuild (bump `Jellyfin.Controller`/`Jellyfin.Model` in the `.csproj`
  and `TARGET_ABI` in the workflow).
- With "Remove the tag when an item no longer matches" on, the plugin also removes that
  tag from items you tagged by hand outside the rule's folders.
- Genres added by a rule can be wiped by a **Replace all metadata** refresh; the next run adds them back.
