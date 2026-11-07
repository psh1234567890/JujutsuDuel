# Online Gojo Ao parity contract (local source of truth)

This document records the existing *local* rules to be implemented in the online
authoritative server; it does not by itself claim that every rule has been ported.

## Verified local sources (2026-11-07)

- `Assets/Scripts/Prototype/HeldSpell.cs`: first Q creates a held orb and charges
  cursed energy once; second Q releases the same orb without a second cost.
  No local Ao cooldown is specified. Only while held, Shift+wheel changes
  travel range in 2 m steps, clamped to 4..maximumDistance, starting at 12 m.
- `Assets/Scenes/LocalDuelGojo.unity`: Ao `creationCost: 25`.
- `Assets/Prefabs/Prototype/AoOrb.prefab`: `damage: 40`,
  `speed: 15` m/s, `maximumDistance: 20` m, sphere `radius: 0.24` m,
  `persistenceDuration: 3` s, `pullRadius: 3` m,
  `pullSpeed: 3` m/s, `fusionContactRadius: 0.6` m,
  and `knockbackDistance: 0`.
- `Assets/Scripts/Prototype/SpellOrb.cs`: launch has explicit target direction,
  sphere-sweep/overlap collision with non-owner objects, applies contact
  damage once, and forms a persistent Ao field on hit or reaching chosen range.
  Pull happens horizontally each physics step toward field center and checks
  line of sight, active target health, and physics collision via CombatMotion.
  Ao field can fuse when a later Aka shot meets its radius.
- `Assets/Scripts/Prototype/Health.cs`: damage checks SimpleDomain and
  InfinityDefense, but **not** DomainAmplification as an Ao immunity.
  `DomainAmplification.cs` bypasses Infinity for attacks at contact range;
  it does not supply universal protection from Gojo Ao.
- `Assets/Scripts/Prototype/PlayerInputReader.cs`: Gojo Q uses HeldSpell;
  player aim can be camera-dependent, and X can interact with a launched Ao.

## Acceptance criteria for the online parity port

- A server-owned Q press creates one held orb at energy 975/1000; second
  accepted Q launches without another charge, using an explicit or documented
  authoritative aim and default 12 m range if range selection is unavailable.
- Orb state is authoritative: idle / held / flying / persistent; start position,
  position, life tick, and relevant events are sent to both clients. Client
  visuals display an orb and a persistent attraction field, *not* Cleave lines.
- Projectile speed 15 m/s; contact damage 40, at most once per orb.
  Persistent field lasts 3 s and pulls a valid other actor horizontally toward
  its actual field center, at most 3 m/s while in the 3 m radius.
- Domain Amplification is not used as an unconditional Ao immunity.
  Server simulation is bounded and rejects spoofed actor/orb state and
  invalid repeated actions; clients cannot dictate damage or positions.
- Two-client tests check the full lifecycle, hit, damage, energy accounting,
  movement convergence/pull, persistence expiry, and no regressions to combat
  or defenses; use identical server tick / actor ID when comparing snapshots.

## Explicit limitations requiring separate verification

- Map collider sweep, occlusion, contact-height geometry, camera-driven
  directional targeting, X-to-orb movement,
  and Ao/Aka fusion need verification or dedicated porting. An implementation
  that omits any of these is a staged subset, **not complete local parity**.
- Existing two-PC v6 sessions are not v7 evidence. The server and all
  clients must run the same incremented protocol version; do not hot-swap
  the native DLL or server executable under an active LAN session.

## Phase 8 update (2026-11-08)

The original missing Shift+wheel held-Ao range selection has now been implemented
and automatically tested under **protocol v8**: 2 m step, 4..20 m clamp,
12 m default, server-owned selection that persists between Ao shots. See
[Phase 8 range implementation and verification](Validation/2026-11-08/OnlinePhase8AoRange/README.md).
This update does **not** resolve 3D camera targeting, collider/LOS handling,
X movement toward Ao, or Ao/Aka fusion. Older two-PC v7 verification does not
demonstrate two-physical-PC v8 range control.
