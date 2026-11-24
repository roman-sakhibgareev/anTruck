# In-game changelog

Status: built, compiles offline; not play-tested (UiAudit F7 not run on the page yet).

Main menu button "Список изменений" opens a scrolling page: the "next" (unreleased) entry first, then the latest 10 released versions. Data: `Assets/Scripts/Game/UI/Changelog.cs`; page: `UI/ChangelogScreen.cs` (same layout as the Bestiary page); button in `MenuUI.BuildMainMenu` (main-menu button column tightened to 66 px buttons / 72 px step to fit it).

**Rule (also in AGENTS.md):** every player-visible change goes into the "next" entry in the same commit; at release "next" becomes the version + date and a new empty "next" is added; drop entries beyond 10 released. The 0.3.2-0.4.1 entries were written from BUILD.md and git history, so dates/grouping are approximate.

## Implementation log
- 2026-11-10: page, button, 10 backfilled entries, rule in AGENTS.md.
