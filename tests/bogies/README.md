# Bogie visual smoothing checks

Run `Run.ps1` after building. It uses its own Unity 2019.4 project, never starts
Derail Valley or installs files, and records the DLL, source, reference and
verdict hashes in `evidence/bogies/receipt.json`.

## What the feature does

The game's rail guide has a point every half metre, but its direction comes from
straight pieces about 2 m long. A bogie holds one heading along each piece, then
turns within about half a metre. `BogieRailHeading` averages the guide over 2 m
either side of the bogie. `VisualRuntime` turns the bogie's visible parts to that
heading in `Camera.onPreCull` and puts them back in `Camera.onPostRender`.

## What is checked

The exact DLL runs in Play Mode with the real `Bogie`, `TrainCar`, `RailTrack`,
`EquiPointSet` and `PointSetTraveller` types on generated rail:

- the smoothed heading removes at least 85% of the guide's stepped turning on an
  80 m curve, without lag, across forward and reversed rail joints and at the end
  of a line;
- real camera renders draw the smoothed pose, then every transform is exactly
  native again, including after a render that never finishes;
- rigidbodies, colliders, wheel animation, couplers, chains and hoses are
  untouched, and no mesh is copied or hidden;
- stopped, derailed, kinematic or badly misaligned bogies are drawn native;
- parts tied to a bogie by constraints follow it;
- of 131 vehicles, only the nearby moving ones are mapped, one per frame;
- module, parent, camera callback and cleanup lifetimes.

## What is not checked

Game startup callbacks are suppressed. There is no game boot, moving physics,
real vehicle pack or VR. How it looks and what it costs in the game still need
to be checked there.
