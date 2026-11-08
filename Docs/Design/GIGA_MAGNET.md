# Giga magnet (ROADMAP_2026_11 item 7)

Status: coded, compiles, NOT play-tested; the Штаб tab got one more card, so run UiAudit (F7) there.

Code: `Base/GigaMagnet.cs` (static state), pull in `Economy/BiomassSystem.cs` (Update / FindCollector), buy and fire in `WorldActions.TryBuildMagnet / TryFireMagnet`, card `BaseWindow.MagnetCard` (Штаб tab), save `BaseState.magnetBuilt / magnetCooldown` (BaseDefense Capture/Restore/ResetAll).

| Decision | Value |
|---|---|
| Price | `Balance.Price(1800)` bio (between radar mk2 1125 and Штаб 3750) |
| Pull | 14 s, every pickup of the local player's truck flies in at 4x speed from any distance (rocket drops too) |
| Reload | 360 s of GAME time (`Time.deltaTime`), so F2 / 0 speed it up |
| FPS | no extra per-orb work beyond the normal pickup loop; sound + burst budget of 20 per frame while pulling |
| Bio over capacity | an orb that does not fit stays where the truck was (existing behaviour) |

Known gaps: orbs live 1.5 game days now, so a big field can hold many orbs; not stress-tested. No hotkey yet (button only).

## Implementation log
- 2026-11-08: first version.
