# Gojo Ao online v7 — server-authoritative lifecycle

Applied and verified on 2026-11-08 (Korea local date). This is a **staged local-parity subset**, not a claim that every existing local-only interaction has been ported.

## Source rules and implementation

The local baseline is documented in `Docs/OnlineAoParityContract.md`, based on `HeldSpell.cs`, `SpellOrb.cs`, `LocalDuelGojo.unity`, `AoOrb.prefab`, and `Health.cs`. The former v6 one-Q instant 30-HP burst and blue Cleave lines were removed from the online Ao behavior.

- First Gojo Q creates a held blue orb and costs 25 energy. Second Q launches the same orb without charging again. No new Ao cooldown has been invented.
- A server-owned orb travels horizontally at 15 m/s for a default 12 m range; collision with the opposing actor causes 40 damage once. Native tests cover swept capsule contact, no repeated damage, range endpoint, and valid state transitions.
- On contact or range end, the orb becomes a 3 s persistent field with a 3 m horizontal pull radius and at most 3 m/s horizontal attraction. The server applies the movement to actor coordinates, and both clients receive those coordinates.
- Domain Amplification does **not** unconditionally block Ao contact; in local `Health.ApplyDamage`, the defense does not implement that immunity.
- Online protocol version changed 6 -> 7. After each actor's `aoHitSerial`, the server writes `u8 aoPhase, f32 aoX, f32 aoY, f32 aoZ, f32 aoRemaining`. Phases: 0 empty, 1 held, 2 flying, 3 persistent. Final scalar is travel distance remaining (m) while held/flying and time to expire (s) while persistent. Both clients render the same blue 0.48 m sphere and the field's 3 m ring/inward flows, based on server snapshots; the client does not own combat physics.

## Builds and automated integration evidence

- C++17 rules tests: PASS via MinGW g++ and native MSVC release binary (exit 0).
- MSVC v7 server, transport DLL and unit tests compiled in isolated `%TEMP%/JujutsuDuel_v7_ao_test_build`. Independent server started on localhost and stopped cleanly (exit 0). Original live/previous LAN server binary was not overwritten during the build.
- Unity 6000.5.5f1 Windows Development build: `Build/OnlinePhase12-20261108-001002`; `Logs/OnlinePhase12/build.json` reports Succeeded, 0 errors, 489 warnings.
- Ao two-client probe: `Logs/OnlinePhase7Ao/Run-20261108-001123`, both JSON results `passed=true`, errors=0. Two Q presses per orb, two orbs total. Held, flying, persistent, expiry observed both times; cost 25 per creation; Sukuna HP 100->60->20; Gojo energy 1000->975->950. A second shot hit despite Sukuna's active Domain Amplification. Orb visual and 3 m pull-field ring were instantiated, and the blue Cleave slash fallback did not appear. Reported attraction displacement approximately 0.4 m. Matching server tick/actor ID state rows: 998, mismatch=0, max difference <1e-7 m. Script exit 0.
- Base combat: `Logs/OnlinePhase4/Run-20261108-001306`, P1/P2 pass, same-tick 138 rows, 0 differences.
- Defenses: `Logs/OnlinePhase5Defense/Run-20261108-001347`, P1/P2 pass, same-tick 80 rows, 0 differences.
- Cleave: `Logs/OnlinePhase5Cleave/Run-20261108-001426`, P1/P2 pass, same-tick 148 rows, 0 differences.
- Air movement: `Logs/OnlinePhase5Air/Run-20261108-001510`, P1/P2 pass, same-tick 722 rows, 0 differences.
- Existing regressions accept an optional `-ServerExe` to exercise isolated protocol-v7 binaries instead of the previous `Server/build/Release` executable, without touching active sessions.

## Remaining behavioral gaps and limitations

**This is NOT full local Ao parity.** The fixed default 12 m launch does not yet implement Shift+wheel distance selection (4..20 m). Direction is derived from authoritative planar yaw, not local cursor/camera spatial aim. The native arena has no authored world collider mesh, so local wall sphere sweeps, line-of-sight checks and collision-aware target movement cannot yet be reproduced against arbitrary environmental objects. Local Gojo X-to-orb movement and Ao/Aka fusion contact are also not ported. The 0.48 m orb and field renderer are newly created representations; their subjective visual quality has not been personally reviewed in an actual game window.

The v7 two-client tests above were both Unity processes on ONE physical Windows PC using localhost. They do not verify the v7 build on the user's separate laptop, Wi-Fi jitter, human input handling, or two-physical-PC visual presentation. Older v6 LAN evidence is not applicable to these added mechanics. Both physical computers must run matching protocol-v7 server/client binaries before attempting cross-device v7 tests.



## Standard deployment build and repeat validation

- Canonical Tools/BuildOnlineServer.ps1 completed successfully with VS 2026;
  v7 Server/build/Release/JujutsuServer.exe and
  Assets/Plugins/x86_64/JujutsuNet.dll were updated.
- Final Unity Windows Development build:
  Build/OnlinePhase12-20261108-002612, result Succeeded,
  errors=0, warnings=489. Its packaged JujutsuNet.dll SHA-256
  matches the source plugin exactly.
- **Final standard-path integration:** Tools/VerifyOnlineAo.ps1 -Port 27979
  (no explicit server override) with evidence
  Logs/OnlinePhase7Ao/Run-20261108-002819.
  The two player reports both passed with errors=0. They saw two complete
  held/flying/field/expired lifecycles, Ao contact 40 twice, creation cost 25
  twice, pull and field visuals, and Ao damage despite active Domain
  Amplification. Same-tick actor states matched on 996 rows, failed=0,
  max numeric difference about 5e-8 metres; process/script exit=0.
- Optional VerifyOnlineAo.ps1 -CaptureVisual test used two visible
  windows and produced PNG files under
  Logs/OnlinePhase7Ao/Run-20261108-002148.
  While the game probe passed and screenshots were generated, review of
  these captures showed a partially gray scene with indistinct orb and
  actors. They are **not evidence that a human-visible Ao VFX is visually
  correct**; actual laptop/desktop visual quality still needs manual QA.
  Capture in hidden game windows raises Failed to capture screen shot, so
  capture remains opt-in and uses normal windows.

## Distribution and protocol compatibility

The user-facing Windows laptop archive is on the desktop under
JujutsuDuel_LAN_v7_20261108/JujutsuDuel_Online_v7_Laptop.zip,
with JOIN_LAPTOP.cmd using 172.30.1.54:27888 and an accompanying
SHA-256 checksum. This archive copies the **entire final v7 build folder**,
not the old v6 binary. Do not claim a separate-laptop v7 test until users
actually run this archive on both machines.
