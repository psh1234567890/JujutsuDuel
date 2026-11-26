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
  Players may choose either playable rig from LocalDuelGojo or LocalDuelSukuna.
  Auto selection alternates Gojo and Sukuna by slot. Spawn positions and
  facing come from the slot, including when two players pick the same fighter.
- Source: Assets/Scripts/NgoPrototype/{DuelNgoLobby,DuelNgoFighter,DuelNgoCamera}.cs
- Generator: Assets/Editor/DuelNgoSetup.cs. It generates the independent
  network test scene at Assets/Scenes/NgoPrototype/NgoFriendsArena.unity and
  actual playable-character-derived prefabs under Assets/Prefabs/NgoPrototype.
- Builds are isolated under Build/NgoPrototype/JujutsuDuelNGO.exe. Never
  package them via Tools/PublishOnlineLan.ps1 for v8.

## Initial gameplay implemented in source

- Movement requests are owner-checked RPCs, clamped on server and consumed
  by the real local PlayerMotor. Host updates movement at 60 Hz fixed time.
- The host runs the local combat rules for both fighters, including domains,
  Simple Domain, Mahoraga, punch combos, powered strikes and Black Flash.
  Domain targets are the opposing players and summons in the round. Overlapping
  Unlimited Voids each keep their own lock. Mahoraga selects a new target when
  its current opponent leaves or is defeated.
- Only host writes health, energy, position and orb states. Other clients
  do not run these combat MonoBehaviours and show simplified orb proxies.
- NetworkTransform handles remote movement presentation. Participants can
  predict their own movement and reconcile it with host snapshots.
- The new visual-only DuelNgoOrbProxy clones the original Ao/Aka/Murasaki
  prefabs' **Visual** child (not SpellOrb or Colliders) and renders the
  network-replicated phase/position. Flight trails, brief launch rings and
  Ao persistent pull-boundary rings are reconstructed on remote clients.
  Orb motion and hits remain exclusively server authoritative.
- Clients render authoritative domain fields, Simple Domain integrity, Mahoraga
  motion and wheel, Dismantle projectiles, Cleave impact, Black Flash and punch
  clips. For remote Black Flash, the host estimates one-way transit from its
  measured RTT and caps the correction and impact grace at 60 ms.
- The host sends accepted Ao, Aka and Murasaki cast events for the existing
  hand poses and spatial spell cues. Clients also show Aka's contact ring and
  Murasaki's impact or dissolve. Punch impact audio uses the original local
  clips and plays once per strike with confirmed damage. LAN impact audio
  leaves the host's time scale alone.
- Sukuna's air-step now uses a separate reliable edge-command rather than
  sampling a short keypress in 30 Hz unreliable movement updates. Action
  throttling is tracked per ability, so Q+E pressed together no longer
  silently discard one command merely because of a shared 80 ms gate.

## Internet play with a room code

The club Windows build opens a shared main menu. **로컬 대전 / LOCAL BATTLE**
opens CPU battles and stationary-target practice. **온라인 대전 / ONLINE BATTLE**
opens the NGO lobby. For a combined build from source, use
`DuelNgoSetup.BuildSavedArenaFromCommandLine` with `-club-combined` and
`-ngo-build-output <Windows exe path>`.

The lobby, combat HUD and results default to Korean. Use **English** or
**한국어** in the lobby header to change the display language on your PC.

Use the same Relay-enabled Windows build on both PCs. Each player can connect
from a different internet connection. Choose **ONLINE CODE** and a character.
The host clicks **CREATE ROOM** and **COPY CODE**. The guest pastes the code into
**ROOM CODE**, then clicks **JOIN ROOM**. When at least two players are listed,
the host clicks **START ROUND**.

The game signs players in anonymously through Unity Gaming Services. Unity
Relay carries the existing NGO traffic over secure WebSockets, and the host
still runs the match. The room code is valid while the host keeps the room
open. If the host leaves, create a new room and share its new code.

For a new Relay build, link the Unity project to a Cloud project with Relay
and anonymous Authentication available before building the saved NGO scene.
The checkout's Cloud link is local configuration. Builds can still use **LAN**
and a local address for direct connections.

## Manual preparation and launch

1. Open the project in Unity Editor (required version 6000.5.5f1).
2. Wait for NGO 2.13.3 package import, compilation and scene import.
3. Tools > JujutsuDuel > NGO > Create friends arena and prefabs.
   Never use this menu while the active editor scene has unsaved changes.
4. Open Assets/Scenes/NgoPrototype/NgoFriendsArena.unity and press Play.
   Select Auto, Gojo or Sukuna, then click Host on the desktop. Port is 27889.
5. To build standalone: Tools > JujutsuDuel > NGO >
   Build isolated Windows test client. The builder takes only this scene.
6. Extract the same portable Windows ZIP on both PCs. The host clicks
   **Copy Invite** to copy the local IPv4 and UDP port. On the other PC,
   paste it into **Host IP:port**, select a character and click **Join**.
   If the host lists multiple network adapters, use the one connected to
   the same LAN. **Refresh Adapters** rereads the host's addresses.
   If you enter a bare address, the separate UDP field supplies the port.
   To start from the command line, use one of these examples.

   ```text
   --ngo-host --ngo-port=27889 --ngo-character=sukuna
   --ngo-client --ngo-address=HOST_PRIVATE_IP:27889 --ngo-character=gojo
   ```

   Omitting `--ngo-character` uses Auto.

7. Once at least two players have joined, the host clicks **Start Round**.
   The last survivor wins. If nobody survives, the round ends in a draw.
   **Start Next Round** restores each connected player's health, energy, spawn
  and cooldowns, keeping their selected character. New players can join
  between rounds. Everyone in the room needs the same Unity NGO build. The current gameplay protocol is **43**.

- Both fighters use WASD to move, hold RMB to turn the camera, press Alt to
  descend and G to expand their domain. LMB advances the six-hit chain.
  Click RMB during each strike to infuse it, with Black Flash near contact.
- Scroll to zoom between 3 and 18 m during a round. At maximum zoom the
  camera switches to first person, with mouse look and a center reticle.
  Scroll back or press Esc to return to third person. The host uses the
  first-person aim pitch for casts, including downward aim from the ground.
- Gojo uses Space to ascend, Q for Ao, E for Aka, C for Infinity and H for
  Simple Domain. Q/E create and launch their orbs on separate presses. Hold
  both orbs and press F to fuse them, then F again to launch Murasaki.
  Aka can also detonate an established Ao field for a remote Murasaki.
  Shift + wheel adjusts the held orb's range without zooming. Hold X to
  chase the most recently launched active Ao. Ao fields can coexist. V is a separate short Ao dash.
- Sukuna uses Space to step, Q for Dismantle, E for Cleave, F to summon
  Mahoraga and C for Domain Amplification.
- During a round, hold R to heal and use B to repair technique burnout.
  The host replicates burnout, healing output and the number of repairs.
- Participants can press F2 to compare movement with prediction on and off.
  Their own rig and camera respond to horizontal movement, ascent, descent,
  Sukuna's air step and Gojo's Ao chase. The host sends the step target and
  acknowledges movement inputs so the participant can correct their view.
  Prediction checks local collision geometry and replays up to 160 ms of
  input. During Ao chase it uses the latest replicated position of the
  launched orb and caps the visual lead at 1.2 m.
- To try prediction under added latency, choose **Join test delay per
  direction** before pressing **Join**. The default is **Off**. The 40, 85
  and 150 ms presets delay the participant's outgoing and incoming gameplay
  packets. The participant HUD displays the transport's measured round-trip
  time and the chosen test delay. Rejoin to change the delay and press F2
  during the round to compare the two prediction settings.
- For a local comparison, start the host and a second game window on the
  same PC. Join `127.0.0.1:27889` from the second window, with a test delay
  selected. Command-line clients can set the preset with `--ngo-delay-ms=85`.

## Updated LAN lobby screen (2026-11-24)

- The **CREATE ROOM / JOIN ROOM** form keeps IP:port, UDP port, chosen
  character (Auto, Gojo, Sukuna), and artificial one-way delay presets in
  separate rows. A failed connection shows the real failure reason, not a
  false claim that a connection succeeded.
- The host's lobby shows **COPY INVITE**, **NEXT ADAPTER** and **REFRESH**.
  Other clients paste that LAN address; they must use the same protocol/build.
- The room roster shows connected network player objects, their character and
  round state, up to the existing 8-player connection cap. **CONNECTED is not
  READY:** there is currently no separate player-ready network protocol.
  The host may start a round once 2 or more participants have joined.
- While fighting, the lobby shrinks to the upper-left status strip, leaving
  the combat view visible. Click **SHOW ROOM DETAILS** to inspect the room,
  and **MINIMIZE** to collapse it again. Advanced network diagnostics and
  the controls list are optional expandable sections.
- The existing transport remains **Unity NGO UDP, protocol 43**. The lobby
  changes are UI-only; character choice and round rules are unchanged.
  An earlier uncommitted NGO HP/CE overlay is integrated alongside the lobby
  and displays the owner's replicated vitals only while in a round.
- The panel uses screen-relative safe bounds and a scroll area for large
  rosters. Automated layout checks cover 800x600, 1024x768, 1280x720,
  1920x1080 and 2560x1080. Final artistic review and two-physical-PC
  input/visibility QA are separate from these automated checks.

## Limits and safety

- Friends-only private LAN trial. No passwords, account authentication,
  anti-abuse protections, relay, NAT traversal or public internet hardening.
  Do not expose the prototype's UDP port to the public internet.
- Remote orbs use original meshes/materials when their prefab Visual children
  are present, but trail/ring timing is approximate (network snapshots).
  The current build still needs a two-PC review of visuals, timing and audio mix.
- Original local scripts may depend on scene-specific references,
  animation events and timings. Their network behavior requires actual
  in-game testing; successful compilation is NOT proof of ability parity.
- Free fall and combat outcomes follow the host. Movement prediction
  pauses during knockback and cast presentation.
- The 2-8-player architecture does not require restarting native v8, which
  must remain separately deployable.

## Verification checklist

### Protocol 33 aerial pursuit and Gojo stances

- Mahoraga tracks targets in the air and closes the gap after its melee knockback. Both peers see Purple aim before launch and Gojo's Simple Domain stance. Use the Windows builds under `Build/AirPressure-20261119/Ngo`.

### Protocol 32 projectile speeds and Purple effects

- Gojo and Sukuna move horizontally at 16 m/s. The host simulates Gojo's faster projectiles and Mahoraga's steered leaps. Remote Purple uses the same expanding shockwaves and rising cloud on each peer. Both players use the Windows builds under `Build/PowerPass-20261119/Ngo`.

### Protocol 31 shrine and technique voices

- The host publishes the shrine's position and rotation. In a ground cast it stands behind Sukuna. In an aerial cast its roof supports his feet. Both peers have shrine collision.
- The host relays accepted Dismantle and Cleave voice cues and synchronizes repeated Mahoraga attacks. Use the Windows builds under `Build/ShrineCombat-20261118/Ngo`.

### Protocol 30 combat cues

- The host publishes Aka readiness and aim status. The aiming cue and Black Flash prompt share the local HUD presentation. Both peers use the Windows builds under `Build/CombatCues-20261117/Ngo`.

### Protocol 29 ground dash animation

- The host synchronizes accepted dash state so both players see the hover pose during ground dashes. Host and joining players use the Windows builds under `Build/GroundDashHover-20261117/Ngo`.

### Protocol 28 Sukuna's borrowed wheel

- Sukuna presses N to pay the Mahoraga summon cost and equip the wheel. The host tracks exposure to Blue, Red, Infinity, and Unlimited Void. Domain Amplification pauses the adaptation clock and new exposures.
- F consumes the prepaid summon and transfers the adaptation state. The host replicates the borrowed wheel and its rotation while Sukuna wears it.
- Two Windows players on loopback verified N and F from a remote Sukuna, the 200-point payment, the replicated wheel, and the inherited adaptations. Use `Build/BorrowedWheel-20261116/Ngo` on both PCs for LAN play.

### Protocol 27 city-wide destruction

- All 780 buildings can be pierced by normal Purple. Remote Purple and Malevolent Shrine damage city-wide structures and road sections within range.
- The host queues changed buildings and road chunks for each peer. Rejoining after a result loads the changed entries, and starting the next round restores the city.
- Each peer rebuilds one queued building per frame during large damage updates instead of remeshing all affected facades in the same frame.
- Two Windows players on loopback with 85 ms of simulated delay per direction agreed on the state of 60 damaged buildings and 82 stripped road sections after attacks in two outer districts. The client rejoined with the same state and both peers recovered the intact map on round two. Use `Build/FullCity-20261116/Ngo` on both PCs for LAN play.

### Protocol 26 Malevolent Shrine city destruction

- The host applies terrain cuts once per second during the active domain. Pilot roads are scored then stripped, and buildings lose facade sections before they collapse. Overlapping domains suspend the cuts at the affected road or building section.
- Peers receive each visible stage. Starting a round restores roads, buildings, colliders, and the accumulated exposure.
- Two Windows players on loopback reproduced the same three collapsed buildings and 15 stripped road sections. The crossing sheltered by Unlimited Void stayed intact, and round two restored the pilot on both peers. Use `Build/ShrineCity-20261116/Ngo` on both PCs for LAN play.

### Protocol 25 remote Purple city destruction

- Remote Purple collapses pilot buildings and tears up road sections inside the 60 m environment blast. The existing 12 m fighter damage radius applies separately.
- The host sends the collapsed building states and removed road sections. Starting a new round restores intact collision and street meshes on both peers.
- Two Windows players over loopback verified the same three collapsed buildings and 12 damaged road sections, followed by restoration on round two. Use `Build/CityBlast-20261116/Ngo` on both PCs for the LAN check.

### Protocol 24 city breach pilot

- The host sends the exact removed building sections, and both peers rebuild the same passage and collisions. The pilot covers the three buildings in the first block northeast of the central crossing. Starting the next round restores the structures.
- Use the `Build/CityBreach-20261116/Ngo` Windows build folder on both PCs.

### Protocol 23 city combat

- Both fighters hold Space to climb up to 160 m, hover on release and hold Alt to descend. V activates Gojo's 7 m dash or Sukuna's 6 m dash. Malevolent Shrine covers a 200 m radius.
- The host runs Mahoraga's obstacle avoidance and leap physics. Both peers display the summon and the leap animation.
- Use the `Build/CityCombat-20261116/Ngo` Windows build folder on both PCs.

### Protocol 22 rear follow camera

- Mouse look works during the round, and right click is reserved for energy infusion. The third-person view follows the fighter's heading and keeps aim steady while moving sideways or backing up. `Esc` releases the cursor. Click outside the HUD to resume mouse look.
- Use the `Build/RearFollow-20261116/Ngo` Windows build folder on both PCs.

### Protocol 21 city arena

- Use protocol 21 on both PCs. NGO and local duels share the 1.5 km × 1.5 km city with static building collision. Use the `Build/CityArena-20261116/Ngo` Windows build folder.

### Protocol 20 base movement speed

- Use protocol 20 on both PCs. Gojo and Sukuna both move at 8 m/s horizontally. The host and local movement prediction use the updated player prefabs.

### Protocol 19 defense visuals and Aka timing

- Use protocol 19 on both PCs. Aka fires after holding its aiming pose for half a second. Infinity surrounds Gojo with a transparent membrane and Domain Amplification follows both of Sukuna's hands as red cursed energy.

### Protocol 18 Aka aiming pose

- Gojo points his index and middle fingers at the selected aim point during the one-second wait before Aka launches. The host sends this pose to connected clients.

### Protocol 17 Sukuna domain chant

- Use protocol 17 on both PCs. The Shrine cast plays Sukuna's two Japanese lines while he holds the seal. Its music starts one second after the full chant.

### Protocol 16 Aka release and Gojo domain timing

- Use protocol 16 on both PCs. The host fires Aka one second after accepting the release input. Gojo's new chant determines the start of barrier expansion, and Gojo and Sukuna have shorter kick recovery.

### Protocol 15 Gojo technique chants

- Use protocol 15 on both PCs. The host permits Ao, Aka and fused Murasaki to launch after the corresponding Japanese chant. Heavy hits cancel the active chant and its preparation on both peers.

### Protocol 14 combo timing

- Use protocol 14 on both PCs. Gojo and Sukuna play their trimmed six-hit combos at 1.5× speed. Both peers use the same source-frame contact and the host's strike timing.

### Protocol 13 Sukuna V22

- Use the same protocol 13 build on both PCs. Sukuna uses the V22 body and the full original-speed Mixamo combo. The left roundhouse comes before the right roundhouse.

### Protocol 12 Gojo Mixamo combo

- Use the same protocol 12 build on both PCs. Gojo plays the full Mixamo takes at original speed: left jab, right punch, left roundhouse, right roundhouse, uppercut, cross punch. Both peers sample the V10 source bones.

### Protocol 10 domain chant timing

- Use the same protocol 10 build on both PCs. Gojo's 3.2-second chant ends
  before the barrier starts growing. The barrier expands for 1.2 seconds
  before Unlimited Void takes effect. Sukuna's cast takes 1.6 seconds.

### Protocol 9 combat, reconnect and audio

- Two Windows development processes on one PC verify movement, a remote punch,
  both domains, the Gojo chant on each peer, the disconnect result and
  reconnect into a new round. Use the same build on both PCs for LAN play.
- The local combat smoke checks Mahoraga's Ao and Aka interceptions and
  cancellation of Gojo's chant when a cast is interrupted.

### Protocol 8 combat and reconnect

- On one PC, the Windows development player connected two processes over UDP
  loopback. The remote Gojo moved and punched the host Sukuna. Both processes
  observed the same health, domain startup, completion and clash cancellation.
  Disconnect awarded the host the round. The same client rejoined slot 1, and
  the next round reset health and energy.
- Reproduce with a development build made using `-ngo-development` and
  `-ngo-build-output <absolute path to JujutsuDuelNGO.exe>` for
  `DuelNgoSetup.BuildSavedArenaFromCommandLine`. Run
  `Tools/VerifyNgoFriends.ps1 -Players 2 -Combat -BuildRoot <build directory>`.
- Review current visuals, audio and reconnect on two PCs on the same LAN.

### Protocol 7 combat rework

- Windows NGO build and two-process loopback join/replication passed on 2026-11-12.
- A loopback client exit released its slot, and a second client joined that slot.
- The local Windows build passed 19 focused combat checks with
  `--combat-rules-smoke`, including clash cancellation, both collapse
  conditions, healing during Shrine, brain repair, Aka preparation,
  Murasaki penetration and the Ao dash.
- Protocol 7 two-PC play, animation and sound review remain open.

### Earlier builds

[x] Unity 6000.5.5f1 source compilation and isolated Windows standalone build
[x] Automated 8-process join and replication smoke: 8 clients accepted,
    ninth rejected, every remote peer sees all 8 NetworkObjects; 2026-11-08
    log Logs/NgoSmoke/20261108-164303 (generated from the validated new build)
[x] Character-choice build, 2026-11-09 loopback: explicit Gojo and Sukuna,
    Auto, two Sukuna at distinct spawns, replication to every peer, eight
    total players and ninth rejected. After a normal Disconnect, a new
    player could choose Gojo and reuse the vacated Sukuna slot.
[x] Windows loopback recovery after a force-quit: the remaining client
    stayed connected and a replacement reused the vacated slot.
[x] Earlier NGO build connected on two real PCs (user confirmed basic play).
[x] Protocol 2 Windows build and two processes on one PC, 2026-11-10:
    domain damage and lock, Simple Domain protection and drain, Mahoraga
    spawning and cleanup, Ao range/chase, Aka, Dismantle, Cleave damage,
    Black Flash, remote hook animation state, both Murasaki routes and
    round restart. Technique checks sent actions through the game RPCs.
[x] Protocol 3 Windows feedback smoke, two processes on one PC: 12 checks per
    process. Verified cast pose and audio cues, fusion rings, Murasaki
    dissolve, Aka hit feedback, and a single original punch sound for a hit.
    The smoke checks presentation state and sound playback calls.
[x] Windows invite build on 2026-11-10: 13 endpoint parser cases, eight
    players joining on one PC and the ninth rejected. On one PC the host's
    private Wi-Fi IPv4 and a custom port worked with the pasted endpoint
    format. A client on the prior protocol 3 feedback build also joined.
    An unused port returned a connection hint after about nine seconds.
[x] Eight-process combat smoke on one PC, 2026-11-10: eight independent
    movements, four Ao casts and four Mahoraga summons, round results and
    clean rematch. In the rematch, overlapping Unlimited Voids kept their
    locks until the last domain ended, Simple Domain protected its caster,
    and each process showed at least four distinct Shrine slash renderers.
    The test sent movement and technique requests through the game RPCs
    and used scripted placement and KO to set up the domain and rematch cases.
[x] Protocol 4 movement smoke on one PC, 2026-11-11: with 85 ms of added
    delay each way, Gojo and Sukuna's own views started walking before their
    replicated positions changed. Turning prediction off followed the
    replicated position. Verified stop convergence, arena wall clearance,
    Gojo flight and Sukuna air step. Both runs used two Windows processes.
[x] In-game delay smoke on one PC, 2026-11-11. All four presets joined and
    exchanged reliable combat updates. In one run, the displayed round-trip
    times were 34, 166, 233 and 367 ms for the Off, 40, 85 and 150 ms
    presets, respectively. Ground prediction responded before replication
    with 85 and 150 ms of added delay and settled after release.
[x] Protocol 5 air movement smoke on one PC, 2026-11-11. Gojo's ascent and
    descent passed at 85 ms each way. Sukuna's step and descent passed at
    85 and 150 ms each way. The local view responded before replication and
    settled at the host's height. The runs also checked the 5 m ceiling,
    landing, ground walking and movement with prediction off.
[x] Ao chase smoke on one PC, 2026-11-11. With 85 ms of added delay each
    way, Gojo's view moved ahead of replication for both flying and
    persistent Ao. The visual offset stayed within 1.2 m during each
    sample. The run also checked convergence after releasing X, stopping
    after Ao expired while X was held, and chase with prediction disabled.
[x] Protocol 6 camera smoke on one PC, 2026-11-11. Simulated keyboard and
    mouse input exercised zoom, first-person eye height and body visibility,
    Esc, wheel exit and disconnect. With 85 ms of added delay each way,
    Shift + wheel adjusted the held Ao range without zooming and the host
    launched Ao downward from the participant's first-person aim.
[x] Protocol 6 on two Windows PCs, 2026-11-11, build b9fa0b5. The player
    confirmed basic attacks, domain expansion, Mahoraga and first-person Ao
    aiming. The host log recorded both players starting and finishing 19
    rounds and respawning with their chosen fighters, 100 HP and 1000 energy.
[ ] Both clients show equivalent visual orb phases/trails/fusion and real hit reactions
[ ] Gojo Q (create) then Q (launch) applies identical local Ao geometry and damage
[ ] Sukuna and Gojo techniques consume energy / deal damage only on host
[ ] Reconnect and reuse the vacated slot in a two-PC LAN session
[ ] Detailed two-PC review of animation, effects and sound during combat
[Deferred] Measure latency, CPU/RAM, frame times and bandwidth with eight active fighters
[ ] Do not touch the four pre-existing dirty ProjectSettings files

Do not merge this branch into main or replace v8 Release until the tests
above pass. A prototype proving networking is not yet a finished online game.
The Windows host ignores UDP port-unreachable notifications from closed peers.
It frees an unresponsive player's slot after about eight seconds.


## Concurrent Mahoraga adaptation HUD (protocol 43, 2026-11-24)

- Both the borrowed wheel and the summoned Mahoraga keep six independent
  adaptation analyses: Blue, Red, Purple, Slash, Infinity, Unlimited Void.
  Observing another phenomenon never resets an existing timer.
- Local HUD shows up to six simultaneously observed techniques with stage,
  stage limit, remaining seconds, and a combined progress meter.
  Domain Amplification pauses each adaptation timer; summoning retains all
  previously observed wheel progress. All values come directly from the
  simulation model.
- The authoritative host replicates one compact 57-bit NetworkVariable with
  six independent stages and quantized remaining seconds, plus wheel,
  summoned and paused flags. It updates only when the packed value changes.
  The remote player displays the same adaptation rows in a read-only top-right
  overlay, independent of combat inputs and damage calculations.
- Protocol changes from 42 to **43** because the NGO player's replicated
  NetworkVariable schema has changed. All players need the same updated build.
  Older protocol 42 clients are not compatible.
- Validate with local gameplay QA, NGO serialization/UI QA, and a two-process
  combat smoke in which the host observes two phenomena and the client
  receives their independent progress. Do not infer two-physical-PC GUI
  validation from localhost tests.
