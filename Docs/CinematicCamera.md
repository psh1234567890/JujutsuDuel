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

## Off-screen aerial opponent cue

- Local and NGO camera use one presentation-only arrow, distance and relative
  altitude cue for the nearby opponent. The NGO camera reuses its cached
  visible-opponent sample and verifies that the opponent remains active.
- The cue is limited to 45 metres, outside the camera viewport, with at least
  one actor airborne. Geometry occlusion from the actor or camera suppresses
  it. No target lock, rotation, input, balance or protocol changes.
- The marker stays in an inset screen lane, avoids corner HUD regions,
  and uses ASCII text plus a drawn arrow instead of Unicode font glyphs.
- Automated verification: 232 local and 51 NGO checks pass; two-process
  localhost combat, reconnect and graphical lobby connections pass.
  Live aerial HUD readability, edge transitions and actual multi-PC play
  still need manual verification.

## Combo input buffer

- The shared six-strike combo accepts one earlier followup input. The existing
  300ms recovery window becomes 420ms; the configured grace still applies
  after natural completion. Zero and larger custom grace settings are respected.
- No attack speed, impact timing, damage, cost or network protocol changes.
  A paused request cannot add an input; cancellation discards the queued
  followup, and a request that observes a newly started queued strike cannot
  also queue another strike.
- Local 240/240 and NGO 54/54 automated checks pass. The localhost two-process
  combat/reconnect smoke and graphical lobby connection also pass. The exact
  feel of the buffer and multiplayer latency-dependent timing need manual play.

## Aim alignment and Phase 2 validation

- Local reticles now project the resolved aim point in both view modes.
  The shoulder ray remains independent of render-camera effects.
- NGO preview and host share the same angle and aim-point reconstruction.
  Existing host authority, pitch limits, attack rules and protocol 43 remain.
- Final local regression: 245/245 checks, zero runtime errors. The sampled
  live reticle projection error is 0.000 pixels after LateUpdate; this is a
  single sample, not an error bound for every frame.
- NGO automated checks: 56/56, including 50 combinations of angle and view.
  Two-process localhost combat, reconnect and graphical lobby smoke pass.
- The eight Phase 2 implementation items are now covered at the code and
  regression-test level. Manual visual verification of live first-person
  and aerial targeting, occlusion, subjective camera feel and multi-PC
  latency remain release QA. No claim of exhaustive gameplay validation.
