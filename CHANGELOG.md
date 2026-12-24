# Changelog

## [1.1.0](https://github.com/james-taplin/dads-toolbox/releases/tag/1.1.0) — 24 December 2026

Changes since 1.0.0-rc.4.

### New fixes

Each has its own switch and is on by default.

- Added a DV People fix. The conductor and passengers now appear at stations where DoubleTrack, or another mod, has renamed the platform track.
- Added Skin Manager: repaint loaded doors and controls. Doors, cabs and outside controls that are already loaded now change with the body when a CCL vehicle is repainted.
- Added Prevent automatic primer. Vehicles are no longer automatically given primer. An unsuitable automatic paint choice falls back to paint that fits, and Passenger Jobs trains share one choice. Saved and manually chosen paint is left alone.

### Changes

- Steam sound pitch now follows locomotive mass compared with the stock locomotive the sound came from, the same way diesels already work. It used boiler size before. Your steam strength and pitch limits are kept, but the same setting can sound different.
- Rebuilt Bogie Visual Smoothing. It now smooths the stepped turning of the game's rail guide, and works at low speed as well as high.
- Bogie smoothing no longer copies vehicle meshes, which cost a lot of frame time in busy yards. Only moving vehicles within about 50 m are touched, and only while the player's view is drawn.
- Bogie parts hidden or repainted by other mods, including Rearranged S060 tender gear, are drawn as those mods leave them. Couplers, buffers and hoses are left to the game.

## [1.0.0-rc.4](https://github.com/james-taplin/dads-toolbox/releases/tag/1.0.0-rc.4) — 3 November 2026

Public release candidate with eight independently switchable feature groups.

- Chuff Fix — native steam exhaust timing and short chuff-bank repairs.
- Bogie Visual Smoothing — smoother visuals while retaining native physics and animation.
- CCL Smoke Fix — corrected stack-smoke colour and opacity.
- CCL Control Fix — repairs missing keyboard, rear-cab and HUD connections on supported locomotives.
- Loco Sound Pitch — size-based steam/diesel pitch, with separate strength and limits.
- HUD Guard — protection against invalid locomotive providers in HeadsUpDisplay.
- Skin Manager fixes — scorch preservation and embedded-skin registration, separately switchable.
- DoubleTrack Sign Clearance — adjustable clearance from nearby tracks.

Designed to be save-game safe: no game-save format changes or additional vehicle types. Toolbox settings are stored separately. Restart after disabling or removing it to clear changes already applied during the session.

Install through Unity Mod Manager. Remove standalone copies of the included fixes and keep the dependencies you use installed. Features with missing dependencies remain inactive. Loco Sound Pitch is incompatible with ZSounds.

This is an RC; locomotive/mod coverage varies and multiplayer compatibility is not established.

## 1.0.0-rc.3 — 29 October 2026

- Removed development-only standalone detection and sound-settings import.
- Kept required-mod checks, ZSounds compatibility and existing Toolbox preferences.

## 1.0.0-rc.2 — 29 October 2026

- Added Bogie Visual Smoothing, based on the working standalone 0.4.2, with its own switch and manual refresh/report controls.
- Added duplicate protection so standalone and Toolbox smoothing cannot own the same visuals.

## 1.0.0-rc.1 — 29 October 2026

- Sign clearance now distinguishes nearby tracks from separate levels at bridges and underpasses.
- Reduced repeated work during locomotive sound discovery and control input handling.
- Cleaned up sound diagnostics when vehicles despawn.

## [0.4.5-dev](https://github.com/james-taplin/dads-toolbox/releases/tag/0.4.5-dev) — 28 October 2026

- Removed repeated compatibility scans from Sound Pitch and CCL Control Fix during normal gameplay, addressing recurring Update hitches.
- Kept conflict checks on activation, dependency changes and explicit retry.

## [0.4.4-dev](https://github.com/james-taplin/dads-toolbox/releases/tag/0.4.4-dev) — 26 October 2026

- Fixed steam pitch scaling: smaller boilers pitch sounds up and larger boilers pitch them down, relative to the sound donor.
- Added a steam upper pitch cap. Steam and diesel settings now show lower/upper caps and effect strength as percentages.
- Added a one-time log message when a layered sound actually receives a pitch adjustment.

## [0.4.3-dev](https://github.com/james-taplin/dads-toolbox/releases/tag/0.4.3-dev) — 23 October 2026

- Fixed sign clearance stopping during world reloads. It now waits for the railway to load and resumes automatically.
- Added fuller diagnostics for unexpected sign-scanning errors.

## [0.4.2-dev](https://github.com/james-taplin/dads-toolbox/releases/tag/0.4.2-dev) — 17 October 2026

- Enabled embedded-skin registration for CCL 3.1.9 and newer, with compatibility checks.
- Checked the correction against CCL 3.1.11, where it is still needed.

## [0.4.1-dev](https://github.com/james-taplin/dads-toolbox/releases/tag/0.4.1-dev) — 16 October 2026

- Removed the H6F Consist Fix following the original developer's repair.
- Kept existing Toolbox settings compatible.

## [0.4.0-dev](https://github.com/james-taplin/dads-toolbox/releases/tag/0.4.0-dev) — 15 October 2026

- First combined development release, with independent switches for HUD Guard, CCL controls, sound pitch, two Skin Manager fixes, CCL smoke and DoubleTrack signs.
- Included the H6F Consist Fix, subsequently removed in 0.4.1-dev.
- Added sound settings import from SteamSizePitch.
