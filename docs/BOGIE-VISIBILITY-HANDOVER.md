> **Superseded on 24 December 2026.** Bogie smoothing no longer makes mesh copies or
> hides native renderers, so the presenter described below no longer exists. See
> [the current checks](../tests/bogies/README.md). Kept as the record of the
> December 10 investigation.

# Bogie visibility repair — 10 December 2026

Local candidate: 1.0.0-rc.5. Not installed, pushed or published. The public rc.4
release and the installed Toolbox are unchanged.

## Cause and correction

The old presenter left native `forceRenderingOff` set between frames and enabled
its copies from `Renderer.enabled` alone. A later external hide could therefore
leave a copy visible; disposal also restored an old flag snapshot. Native coupling
parts beneath a bogie or linked by a constraint could enter the copy set.

Suppression now lasts only for the relevant camera render. Copies follow both
native visibility flags and the active source hierarchy. Post-render restores
only suppression acquired by Toolbox and disables copies. Nested non-player
cameras use native rendering, then resume the outer presentation without
resampling. Shutdown, replacement and an interrupted render restore native
visibility. Smoothing constants, native animation and physics are unchanged.

Native coupling, buffer-controller and hose-rig component hierarchies remain
native. `VisualCouplerInit` chain/hose references cover reparented parts; changes
to those references invalidate the cached layout. This uses native identities,
not locomotive names or a blanket exclusion of all constrained visuals.

## S060 evidence

James identified Rearranged S060. Its consolidated source moved during this
investigation; the inspected current line is
`B:\GitHub repo\rearranged-s060\development-0.4-polish\v0.4-work`.
`docs/S060-TENDER.md` describes the failed one-time hide and its existing watcher
for rear buffers, hook plate, chain and late-created hoses. S060 was read only;
do not remove its watcher here, as it also discovers later native rope renderers.

The actual installed S060 DLL used by the final fixture has SHA256
`6947115BA8F5853E7C180C1CE362B7D1E8DA4483E1989C16538ACB6EDBAE82B4`.
Its real hide/restore and watcher methods ran against synthetic native geometry.
No full arrangement, locomotive pack or gameplay session was run.

## Validation

- Unchanged rc.4 baseline: 66 native checks passed.
- Added reproduction against rc.4: 67 passed, three relevant failures (external
  hide, disposal revealing hidden parts, native coupler ownership).
- Final candidate: 99 native checks, 608 parent/settings checks and 63 managed
  checks passed; zero failures. Other module suites were not rerun.
- Native filter/output comparisons with standalone bogie visuals 0.4.2 remain
  passing for single, constrained and long articulated synthetic layouts.

Final DLL SHA256:
`5F962757B64F833A1EAB9BCE88EA981E13A8ED2A05355A7190F6D8C22875C548`.
Exact source/reference hashes are in `build/build-receipt.json`. Private detailed
results are under `evidence/bogie-visibility-20261207`, `evidence/bogies`,
`evidence/combined` and `evidence/managed`. The old release-wide validation
aggregate describes rc.4; do not present it as a fresh rc.5 all-module run.

James's next gameplay check: enable smoothing, switch S060 to/from its tender
arrangement and check hidden rear gear/late hose ropes, ordinary bogie motion,
coupling/braking, then save/reload. Actual player-camera/VR ordering, arbitrary
third-party render callbacks and gameplay performance are not universally
certified by the controlled manual-camera fixture. Install only on separate
authorisation; use the existing rc.4 ZIP if a reinstall is needed, without a
duplicate rollback folder.
