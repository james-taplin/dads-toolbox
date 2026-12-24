# Troubleshooting

## A fix says inactive

Check its status in Dad's Toolbox. Make sure the required mod is installed, enabled and supported by the [compatibility list](README.md#compatibility). A blocked fix does not turn off the others.

After resolving an error, try **Retry optional features**. Restart if you have added, removed or disabled another mod.

## Sound pitch is unavailable

Check that CCL is active and ZSounds is not loaded. Existing Toolbox sound values are saved in Settings.xml.

## A bundled skin is missing

Enable embedded-skin registration and check that Skin Manager 4.4.1 and CCL 3.1.9 or newer are active. The correction helps skins load after their vehicles are registered; it cannot repair an invalid vehicle ID, missing texture or broken skin definition.

## Chuff Fix is blocked or requests a restart

Remove standalone MultiCylinderChuffFix and restart the game. Clearing its checkbox during a session may leave its patches loaded. If Toolbox reports an incomplete reader restoration, restart before making another comparison and include that message in your report.

With Chuff Fix active, Sound Pitch deliberately leaves recognised rhythmic running loops at native exhaust cadence. Other eligible sounds still use your pitch settings.

## Changes remain after turning a fix off

Some corrections modify vehicles or signs already loaded into the world. Restart for a clean comparison. The [toggle guide](README.md#toggles-and-restarts) explains what each switch can undo.

## Sign clearance stops after reloading the world

Update to 0.4.3-dev or newer. Sign clearance now waits while the railway loads and resumes automatically. For another reported scanning error, try **Re-scan signs** and include the error from Player.log if it persists.

## No conductor or passengers at a station

With DV People 3.1.1, check that **DV People: platform points on renamed tracks** is active, then restart. Stop with the middle of the train near the middle of the platform and stay in the cab. If it still fails, tick **Log each corrected platform point**, restart, and include the station name and Player.log in your report.

## Reporting a problem

Include the Toolbox, game and relevant mod versions, steps to reproduce, and Player.log messages around the failure. Mention which locomotive or map location is affected.
