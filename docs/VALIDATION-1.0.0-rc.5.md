# Validation: 1.0.0-rc.5

All thirteen suites pass: **21,387 checks, zero failures**, against the same
compiled DLL. They were completed on 24 December 2026.

These are automated checks in isolated fixtures. This build has not been run in
the game.

| Suite | Passing checks |
| --- | ---: |
| Managed integration | 63 |
| Combined lifecycle/settings | 4,204 |
| HUD Guard | 111 |
| Smoke | 21 |
| Controls | 133 |
| Sound rules/native audio | 15,398 |
| Skin damage and loaded part repaint | 133 |
| Embedded registration | 96 |
| Automatic primer | 43 |
| Sign clearance | 854 |
| DV People platform points | 50 |
| Bogie integration/native comparison | 78 |
| Chuff adapter/native audio | 203 |

## Steam pitch by mass

Steam now uses the same rule as diesels: the locomotive's configured empty mass
divided by the mass of the stock locomotive its sound came from, raised to
(-0.2 * strength) and held within the selected caps. Steam keeps its own
strength, caps and sound options. A mass within 1% of the sound donor is neutral.

The sound fixture gives the engine and donor a boiler size that contradicts
their mass. An earlier build using boiler size fails 13 of its 85 native checks;
this build passes all 85.

## Missing dependencies

The combined suite loads Toolbox with every optional mod absent, and again with
each present but inactive. Fixes that need those mods install no patches, and the
saved choices are kept.

## Limits

- Steam pitch by mass has not been listened to in the game.
- The DV People correction and the loaded door and control repaint have not been
  confirmed in the game.
- Locomotive and mod combinations vary. Multiplayer is unverified.

DLL SHA256:
`BB434A0D17C66BD088ABFEFDABE473AB19FD8DD931BC60A454B21BF469215CEE`
