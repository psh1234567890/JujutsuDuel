# JujutsuDuel NGO Friends LAN prototype

Architecture test started 2026-11-08.
Branch: feature/ngo-8p-host-poc.
The existing C++ LAN v8 release remains the working baseline. This new build
is incompatible with the v8 updater, connection protocol and binary.

## Target and source

- Unity Editor 6000.5.5f1. Netcode for GameObjects 2.13.3, Unity Transport.
- Host runs Unity gameplay and owns all combat authority; other PCs submit
  intentions and display replicated state. UDP port 27889, separate from v8.
- Server admission cap 8, using dynamic owner IDs and reusable spawn slots.
  Slots alternate playable Gojo / playable Sukuna rigs extracted from the
  real LocalDuelGojo and LocalDuelSukuna player actor, not practice NPC stats.
- Source: Assets/Scripts/NgoPrototype/{DuelNgoLobby,DuelNgoFighter,DuelNgoCamera}.cs
- Generator: Assets/Editor/DuelNgoSetup.cs. It generates the independent
  network test scene at Assets/Scenes/NgoPrototype/NgoFriendsArena.unity and
  actual playable-character-derived prefabs under Assets/Prefabs/NgoPrototype.
- Builds are isolated under Build/NgoPrototype/JujutsuDuelNGO.exe. Never
  package them via Tools/PublishOnlineLan.ps1 for v8.

## Initial gameplay implemented in source

- Movement requests are owner-checked RPCs, clamped on server and consumed
  by the real local PlayerMotor. Host updates movement at 60 Hz fixed time.
- Server calls the original local combat methods for Q/E/F/C and LMB on
  genuine local gameplay components: HeldSpell, SpellOrb, Health,
  CursedEnergy, PunchAttack, DismantleAttack, CleaveAttack, InfinityDefense,
  DomainAmplification and MurasakiSpell.
- Only host writes health, energy, position and orb states. Other clients
  do not run these combat MonoBehaviours and show simplified orb proxies.
- NetworkTransform handles remote movement presentation; no custom local
  movement prediction/reconciliation has been added in this prototype yet.

## Manual preparation and launch

1. Open the project in Unity Editor (required version 6000.5.5f1).
2. Wait for NGO 2.13.3 package import, compilation and scene import.
3. Tools > JujutsuDuel > NGO > Create friends arena and prefabs.
   Never use this menu while the active editor scene has unsaved changes.
4. Open Assets/Scenes/NgoPrototype/NgoFriendsArena.unity, press Play,
   then click Host on the desktop. Port is 27889.
5. To build standalone: Tools > JujutsuDuel > NGO >
   Build isolated Windows test client. The builder takes only this scene.
6. Copy the new isolated test build to an additional PC, then click Join
   and enter the host's private WiFi/Ethernet address. Alternatively use:
   --ngo-host --ngo-port=27889
   --ngo-client --ngo-address=HOST_PRIVATE_IP --ngo-port=27889

Gameplay input: WASD move, hold RMB and move mouse to rotate camera,
Space Gojo ascend / Sukuna step, Alt descend, Q/E main abilities,
F Gojo fusion, C defense, left-click normal action.

## Limits and safety

- Friends-only private LAN trial. No passwords, account authentication,
  anti-abuse protections, relay, NAT traversal or public internet hardening.
  Do not expose the prototype's UDP port to the public internet.
- Client-side orb proxies are temporary spheres; no fully synchronized
  original VFX, animation events, domain scenes or summoning effects.
- Original local scripts may depend on scene-specific references,
  animation events and timings. Their network behavior requires actual
  in-game testing; successful compilation is NOT proof of ability parity.
- Host-based game may have input-latency advantage; remote players currently
  have no local movement prediction. Performance for 8 players is not yet
  established until load tests measure CPU/RAM, bandwidth, frame times.
- The 2-8-player architecture does not require restarting native v8, which
  must remain separately deployable.

## Verification checklist

[ ] NUnit / Unity compilation and Windows standalone build
[ ] Host and second client connect with independent network player objects
[ ] Both clients can move and see each other's server-authoritative state
[ ] Gojo Q (create) then Q (launch) applies the SAME local Ao mechanics
[ ] Sukuna and Gojo techniques consume energy / deal damage only on host
[ ] Eight clients connected, ninth rejected, disconnected slot reused
[ ] Actual two-PC LAN test (not just multiple processes on one desktop)
[ ] Camera/animation/VFX, latency, stress and bandwidth tests
[ ] Do not touch the four pre-existing dirty ProjectSettings files

Do not merge this branch into main or replace v8 Release until the tests
above pass. A prototype proving networking is not yet a finished online game.
