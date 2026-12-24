# Dad's Toolbox user guide

Version 1.0.0-rc.5 is a release candidate for testing before the stable release.

Each fix has its own switch in Unity Mod Manager. Its status tells you whether it is active, waiting for a dependency or blocked by another mod. Your choices stay saved even when a dependency is missing.

## Compatibility

| Fix | Required mod |
| --- | --- |
| HUD Guard | HeadsUpDisplay 1.1.2 |
| CCL Control Fix, Loco Sound Pitch, CCL Smoke Fix | Custom Car Loader |
| Prevent automatic primer | Skin Manager 4.4.1. Passenger Jobs 5.3.1 is optional for shared consist paint. |
| Skin scorch protection | Skin Manager 4.4.1 |
| Loaded door and control repaint | Skin Manager 4.4.1 |
| Embedded-skin registration | Skin Manager 4.4.1 and CCL 3.1.9 or newer |
| Sign clearance | DoubleTrack 2.1.1 |
| DV People platform points | DV People 3.1.1. DoubleTrack is not required. |
| Bogie Visual Smoothing | No additional mod; supports vanilla and CCL stock |
| Chuff Fix | No additional mod; supports vanilla and CCL steam locomotives |

Embedded-skin registration has been checked with CCL 3.1.11. Newer CCL versions are allowed when the required interfaces match; future updates can still introduce incompatibilities.

## Settings

- **Sound pitch:** steam, diesel and other locomotives all scale by empty mass, compared with the stock locomotive the sound came from. Lighter gives higher pitch; heavier gives lower pitch. Steam and non-steam each have separate lower and upper pitch caps and an effect-strength percentage. A 100% pitch cap means original pitch; 0% strength disables the effect, 100% is normal strength, and higher values make it stronger. Saved settings are kept. Steam used boiler size before 1.0.0-rc.5, so the same steam strength can sound different now. The fix targets native exterior audio; stock locomotives, cab audio and custom recordings are protected.
- **Sign clearance:** choose the minimum horizontal clearance and maximum movement. Defaults are 2 m and 8 m. Tracks on clearly separate levels are ignored. Use **Re-scan signs** after changing clearance settings.
- **DV People platform points:** ties waiting and getting-off points to the track beside them when their saved track is missing or more than 15 m away. Points close to their saved track stay as they are, and DV People's saved files are not changed. The log gives the number corrected each time a world loads. Tick **Log each corrected platform point** for the track names.
- **Bogie Visual Smoothing:** turns the drawn bogies of nearby moving vehicles to a smoothed rail heading, only while the player's view is drawn. Nothing is copied, and native physics, steering and animation are unchanged. **Refresh mapped bogie visuals** remaps loaded vehicles; **Write bogie coverage report** writes a manual snapshot. Its status shows the time the whole feature takes per frame.
- **Chuff Fix:** uses each steam engine's native exhaust count and frequency, repeats existing recordings when a chuff bank is too short, and adapts recognised native running loops. Custom recordings and ash-loop behaviour are preserved. While Chuff Fix owns a rhythmic loop, Sound Pitch leaves its playback rate at native cadence; your Sound Pitch group preferences stay saved.
- **Retry optional features:** retry a fix after resolving a dependency or reported error.

## Updating and compatibility

Toolbox is designed to be safe to add to or remove from existing saves. It does not change the game-save format or add vehicle types; its settings are stored separately. Restart after disabling or removing it to clear changes already applied during the session. Keep the locomotive and skin mods your save uses installed.

Loco Sound Pitch is incompatible with ZSounds. Choose which one you want to use.

Remove standalone MultiCylinderChuffFix before using the integrated Chuff Fix, then restart. A loaded standalone or its remaining patches keep the integrated feature inactive.

When updating Toolbox, keep its Settings.xml to preserve your preferences.

## Toggles and restarts

| Fix | Effect of turning it off |
| --- | --- |
| HUD Guard | Protection stops immediately. |
| Loco Sound Pitch | Tracked continuous sounds return to their original pitch. Sounds already playing as one-shots finish at their starting pitch. |
| CCL Control Fix | Repairs stop and held momentary controls are released. Restart to fully restore changed vehicle controls and HUD data. |
| CCL Smoke Fix | Future corrections stop. Restart to restore smoke already changed. |
| Sign clearance | Future moves stop. Restart to restore signs already moved. |
| DV People platform points | Points keep the track they were given until the world loads again. Restart after changing it. |
| Embedded-skin registration | Future recovery stops. Skins already loaded remain available for the session. |
| Prevent automatic primer | On by default. Changes future automatic choices only. Manual and saved paint stay as chosen. |
| Skin scorch protection | Future skin reloads are unprotected. Enabling it cannot restore scorch already overwritten. |
| Loaded door and control repaint | Doors, cabs and outside controls keep their old paint until they reload. When turned on, parts already loaded update once they reload. |
| Bogie Visual Smoothing | Bogies are drawn exactly as the game places them from the next frame. |
| Chuff Fix | Restores its tracked banks, frequency bindings and running-loop changes through the native reader lifecycle. Re-enabling also handles loaded readers. If a reader cannot be restored safely, its status requests a restart. |

For a clean comparison with a fix disabled, restart the game.

## Help

See [troubleshooting](ISSUE_AND_FIX.md). When reporting a problem, include your game and mod versions, the affected locomotive or location, steps to reproduce it and the relevant Player.log messages.
