# Dad's Toolbox

A collection of fixes and tweaks for Derail Valley, together in one Unity Mod Manager mod. Turn each fix on or off independently, with extra settings for sound pitch and sign clearance.

**1.0.0-rc.5** is a release candidate for testing. [Changelog](CHANGELOG.md) · [User guide](docs/README.md)

Download the [1.0.0-rc.5 prerelease](https://github.com/james-taplin/dads-toolbox/releases/tag/1.0.0-rc.5).

## What's included

| Fix | What it does |
| --- | --- |
| HUD Guard | Prevents certain HUD errors when reading locomotive force, power and wheel slip. |
| CCL Control Fix | Repairs missing control connections and fixes some shared-control, rear-cab and HUD input issues on CCL locomotives. |
| Loco Sound Pitch | Adjusts native exterior locomotive sounds to better suit the mass of CCL steam and diesel locomotives. |
| Chuff Fix | Matches steam chuff banks and running loops to each engine's native exhaust timing, including articulated and multi-cylinder locomotives. Supports vanilla and CCL stock. |
| Skin Manager fixes | Four switches preserve scorch damage, register embedded CCL skins, repaint loaded doors and controls with the body, and prevent automatic primer. The last is on by default and leaves saved and manual paint alone. |
| CCL Smoke Fix | Corrects stack-smoke colour and opacity on affected CCL locomotives. |
| DoubleTrack sign clearance | Moves generated signs clear of nearby tracks. |
| DV People platform points | Brings back the conductor and passengers at stations where DoubleTrack, or another mod, has renamed the platform track. DV People's files are not changed. |
| Bogie Visual Smoothing | Smooths how nearby moving bogies turn along the rail. Native steering, physics and wheel/rod animation are unchanged. Supports vanilla and CCL stock. |

Only the fixes relevant to your installed mods run. A missing dependency leaves that fix inactive and keeps your chosen settings.

## Installation

1. Close Derail Valley and install the release ZIP through Unity Mod Manager.
2. Start the game and open Dad's Toolbox in UMM to choose your fixes.

Remove standalone copies of the included fixes before starting the game. The ZIP contains only the mod DLL, UMM metadata and MIT licence notice; settings are created automatically.

Keep CCL, Skin Manager, HeadsUpDisplay, DoubleTrack and DV People installed if you use their fixes. Loco Sound Pitch cannot run alongside ZSounds.

Restart after changing mods or when you need to undo changes already applied to vehicles or signs. See the [user guide](docs/README.md) for compatibility and toggle behaviour.

## Building from source

On Windows, with a .NET SDK and Derail Valley installed:

~~~powershell
.\Build.ps1 -GamePath 'C:\path\to\Derail Valley'
~~~

[Technical validation](docs/VALIDATION-1.0.0-rc.5.md) is available for contributors.

## Credits and permissions

See [credits](CREDITS.txt). Toolbox's original code is released under the [MIT License](LICENSE).
