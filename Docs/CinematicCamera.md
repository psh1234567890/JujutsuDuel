# Dynamic combat camera (2026-11-24)

The camera remains a third-person over-the-shoulder combat rig with first-person
zoom support. The new cinematic controller adds **presentation-only** effects:
it never moves the fighter, changes network authority, or applies hit-stop.

## New layers

- Fast movement and aerial dash: expanding field of view, a short springy camera
  trailing movement and a backwards dash kick.
- Receiving/dealing damage in the local game: bounded trauma, camera offset and
  subtle roll. NGO clients trigger received-damage feedback from their
  replicated health. The existing local hit-stop and sound stay unchanged.
- Domain casting/opening: brief focus zoom and a small camera motion accent.
  Aimed Red retains a tighter view.
- Original orbit geometry and aim direction remain authoritative. Reapply the
  existing CityArena.CameraPosition collision check after camera offsets so
  the impulse cannot push the camera through static buildings.
- First-person mode suppresses roll and travel lag to avoid disorienting or
  steering a player's combat aim. Visual effects decay using unscaled time
  and cap yaw-independent roll at 1.6 degrees.

## Controls and comfort

- Local duel: Esc -> Settings -> **Camera Motion** slider, 0-100 percent.
  The value is saved in JujutsuDuel.Local.Settings.Motion and restored on
  startup. A previously saved value is also read by NGO when it attaches the
  local camera. Both builds use the same maximum intensity.
- At 0 percent, motion offsets and roll are off; the old local impact shake
  is suppressed on the new rear-follow rig, so it cannot bypass this setting.
  This does not disable the local combat hit-stop.
- Mouse look sensitivity is a separate setting. F4 still switches the
  existing classic framing, and normal scroll/first-person input is retained.

## Validation boundaries

- Test pure camera model: dash expands FOV; strong hits remain bounded;
  impulses decay; casting briefly zooms; 0 percent removes motion.
- Run the full local duel regression suite, including selection, settings,
  attack aim, shot range, spell behavior, first-person, pause and rematch.
- Run NGO geometry/state tests and 2-process host/client combat/reconnect
  smoke to verify the presentation change did not affect server authority.
- **Manual visual QA still required:** actual dash/Black Flash/domain
  sequences, wall occlusion, 30 vs 144 FPS, low- and high-sensitivity
  control, and two physical computers. Do not treat automated tests as
  verification of subjective feel or frame-pacing quality.

## Adaptive close-combat and aerial framing

- Rear-follow distance reacts to a nearby visible opponent, aerial movement
  speed and vertical separation. It never automatically rotates aim.
- Teleport-sized steps are rejected by the speed sampler. Framing and
  wall recovery use exponential smoothing.
- Geometry occlusion retracts the camera immediately; unobstructed recovery
  eases out. Nearby-opponent framing ignores targets behind city geometry.
- First-person camera translation and roll from combat impulses are disabled.
  Third-person reticles project the resolved local aim point or NGO aim ray
  endpoint through the final camera pose.
- Motion intensity scales adaptive framing; F4 classic mode and aimed Red
  framing remain available. No protocol or combat balance change.
- Automated QA covers 224 local and 44 NGO checks, including synthetic
  wall obstruction and 30/144 Hz smoothing comparison. Two-process NGO
  combat/reconnect and graphical lobby connection pass. Subjective camera
  feel, visual reticle alignment in live battles, and multi-PC QA remain
  manual verification items.
