# ADR-001: Local gameplay reuse for JujutsuDuel online combat

Reviewed: 2026-11-08. Status: architecture recommendation / implementation NOT started.
Baseline: stable LAN v8, protocol 8, server-authoritative C++.
Goal: retain local Unity C# combat behavior as one authoritative implementation
instead of duplicating movement, collision, damage and individual abilities in C++.

## Confirmed findings

- Assets/Scripts/Prototype has **60** C# files, **54** of which mention MonoBehaviour.
  Most gameplay uses GameObjects, scene-serialized references and Unity Physics.
  Direct text copy-paste into native Server/src/server.cpp is not feasible.
- Assets/Scripts/Prototype/HeldSpell.cs lines 31-92 owns held orb creation, cost
  and launch. SpellOrb.cs lines 51-171, 171-464 owns flight, impacts, field,
  pull and fusion with Unity physics/time/objects. Health.cs lines 49-72
  deduplicates AttackContext IDs and applies local defense / summon rules.
- PlayerInputReader.cs lines 87-285 simultaneously reads Keyboard/Mouse/camera,
  moves the actor via PlayerMotor and invokes spells. This must become a separate
  command adapter. PracticeOpponent.cs controls local AI and
  PracticeSessionControls.cs manages scene-local pause and timeScale; neither
  should autonomously drive characters on a multiplayer authority server.
- LocalDuelGojo.unity already contains TWO combatant roots. Its Sukuna
  opponent has Health, CharacterController, HeldSpell, PlayerMotor, an
  inactive PlayerInputReader (YAML around 1450-1565) and active practice AI;
  the playable Gojo has PlayerInputReader enabled (around 2745-2835).
  This is a useful scene/rig starting point, but **NOT an equivalent playable
  Sukuna configuration**: the practice opponent in LocalDuelGojo has
  maximumEnergy=100 and moveSpeed=3 (lines 1501,1563) while the actual
  playable Sukuna in LocalDuelSukuna.unity has maximumEnergy=1000 and moveSpeed=5.5
  (lines 2836,2737). It may differ in more serialized parameters.
  The host prototype must use/compare playable Sukuna components from
  LocalDuelSukuna and must not simply turn off AI and call it local parity.
- Assets/Editor/OnlineDuelSetup.cs lines 40-45,108-141 deliberately copies only
  local animator appearance and REMOVES MonoBehaviours and Colliders from the
  online scene. Environment Colliders are also removed; walls are cosmetic
  while native C++ applies simple arena bounds. This is the central reason
  online combat currently does not execute the local gameplay components.
- Server/src/protocol.h lines 92-397 reimplements defense, punch, Cleave, Ao,
  pull, collision approximation, and movement as C++ functions. Server/src/
  server.cpp lines 460-552 owns the 60 Hz simulation and 20 Hz snapshots.
  Assets/Scripts/Online/OnlineProtocol.cs lines 39-85 also duplicates movement
  for client prediction. These are separate implementations from PlayerMotor,
  Health, SpellOrb and other Unity-local gameplay.
- Server/src/transport.h and transport.cpp already export JD_Listen, JD_Poll,
  JD_Receive, JD_Send from the existing GameNetworkingSockets native DLL.
  Assets/Scripts/Online/NativeTransport.cs exposes client functions but not
  JD_Listen. A managed Unity authority bridge might reuse this transport;
  the server listener, connection lifecycle and snapshot adapter still require
  new code and runtime validation.
- Packages/manifest.json has no direct com.unity.netcode.gameobjects dependency.
  Using Netcode for GameObjects would add a networking migration on top of the
  authority migration, which is unnecessary for the first experiment.
- Some orb prefab YAML EditorClassIdentifier values still say AoOrb although
  their m_Script GUID matches the current SpellOrb.cs.meta GUID. The legacy
  class-name field alone is not evidence of a broken prefab; runtime loading
  must establish whether assets function in the new authority scene.

## Architecture comparison

A. Keep C++ authoritative gameplay:
   Strong existing v8 LAN baseline, network tests and simple native deployment.
   For each remaining local feature, someone must port Unity object lifecycle,
   Physics collision/raycast, energy, damage rules and interactions to C++.
   Low initial migration cost, HIGH long-term duplication and divergence risk.

B. Unity authoritative simulation, keep GameNetworkingSockets as transport:
   Start with the DESKTOP Unity Gojo game as graphical host and authority;
   it already has both local combatant objects and Unity physics in the scene.
   Gojo can keep the existing local keyboard route at first; a playable-
   configuration Sukuna is driven by validated network commands instead of
   PracticeOpponent. Do not promote the intentionally weaker practice opponent
   (energy 100 / speed 3) into a player without matching the playable scene.
   Only input intents travel from the laptop; authoritative transforms, HP,
   energy, ability events and state replicate outward. The already-tested GNS
   transport is a candidate. Headless dedicated Unity server is a later
   deployment mode once one-Unity-host parity actually works. HIGHER one-time
   command/snapshot work but STRONGEST near-term reuse of full local gameplay.
   This is the RECOMMENDED limited, separate PROOF OF CONCEPT.

C. Unity authoritative simulation plus Netcode for GameObjects:
   Unity GameObjects supported and mature multiplayer primitives, but would
   replace the now-tested custom native transport, protocol, prediction and
   client lifecycle, creating two migrations at once. Consider if B's transport
   adapter actually proves harder, not merely because an NGO package exists.

D. Native C++ plus Unity both deciding combat outcomes:
   Two authorities produce divergence and inconsistent damage. REJECT.

Do not claim numerical speedup or a percentage of scripts reusable before
testing. A MonoBehaviour running in Unity server is plausible but still may
depend on client cameras, Animator callbacks, materials, audio or a singleton.

## Recommended design: Unity physics authority, C++ network transport only

1. Preserve current C++ server v8, GitHub Release, laptop updater and five
   two-client regressions as a rollback baseline. DO NOT overwrite/deploy
   an unverified new server or alter existing modified ProjectSettings.
2. Create a separate prototype branch and a COPY of LocalDuelGojo.unity
   rather than modifying either original local scene. It contains both
   combatant roots, colliders and many valid prefab references. However,
   the built-in Sukuna is a practice opponent with intentionally different
   stats, so bring across the ACTUAL playable Sukuna configuration from
   LocalDuelSukuna or explicitly verify and reproduce all serialized combat
   fields first. Initially run desktop as graphical Unity authority/host:
   preserve Gojo's local input, disable PracticeOpponent AI, inject validated
   remote Sukuna commands. Avoid duplicate UI/session singletons and verify
   prefab references in the Unity runtime.
3. Refactor action invocation behind a narrow server-driven command adapter:
   move/facing, target/3D aim, Q/E/F/C intent, hold/release. Local Keyboard
   and Mouse remain one caller; validated remote input is the second caller.
   Both MUST reach the same local skill methods and obey the same energy
   and damage validation, with the server holding authoritative state.
4. In the FIRST TEST run one local Ao end-to-end in the copied graphical
   desktop host scene: Q create, Q launch, swept contact, loss of 40 HP,
   persistence for 3 sec, 3 m pull, geometry occlusion, defense and teardown.
   Check that identical local scripts run, with no C++ Ao logic involved.
   Only then execute the same scenario in desktop headless mode
   (-batchmode -nographics), and afterward validate the Windows Dedicated
   Server subtarget and its module requirements. Do not assume animation
   events or physics semantics are equal without runtime evidence.
5. Add Unity-side P/Invoke JD_Listen and a server event/packet coordinator in
   a new namespace. Reuse existing reliable/unreliable network library if
   verified; write a distinct protocol version and serialize entity state
   including ability IDs, positions, transitions, resource/HP, and events.
   Run it on a different UDP port from v8. Clients never send damage/HP.
6. Connect two automated clients and compare authoritative server results with
   a local single-player simulation under equivalent input and geometry.
   Verify no double damage, peer agreement per tick, colliders, correction
   errors, malformed command rejection, restart/disconnect and visual
   representation. Keep existing LAN deployment process working.
7. Only after stage 6 succeeds, port Aka, fusion, Murasaki, Domain and other
   local gameplay by reusing the same Unity classes. Stop extending C++
   combat rules once the authority transition has been validated.

## Decision gates

SUCCESS: Unity authority uses the actual existing HeldSpell, SpellOrb, Health,
PlayerMotor for both players without rewriting their combat algorithms, headless
tests reproduce local geometry/physics outcomes, and two-client networking works
with validated commands and server event replay.

FAILURE: Camera/animation/AI/scene singleton dependencies prevent a robust
headless runtime, local combat behavior differs under server timing, or custom
GNS interop costs exceed tested NGO alternative. Then compare NGO or extract
a shared pure C# simulation layer before switching. Until then C++ v8 remains
the playable baseline.

## Current state and uncertainty

Confirmed: v8 runs successfully on two physical PCs; current online scene is
presentation-only and the C++ combat model is a duplicate implementation.
Feasible according to Unity 6 public docs: headless and dedicated Windows
server build targets. NOT YET TESTED: creating the copied graphical authority
scene, driving Sukuna gameplay from validated network commands, their headless
physics/Animator behavior, runtime bridge to JD_Listen, networked client
replication, or any parity/speed gains from this migration.

Official references:
- Unity 6 Dedicated Server Build:
  https://docs.unity3d.com/kr/6000.0/Manual/dedicated-server-build.html
- Unity 6 Dedicated Server overview:
  https://docs.unity3d.com/kr/current/Manual/dedicated-server-introduction.html
- Unity Netcode packages:
  https://docs.unity.com/en-us/multiplayer/netcode/netcode