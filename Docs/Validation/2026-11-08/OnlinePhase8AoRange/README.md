# Online Phase 8 - Gojo Ao selected range (2026-11-08)

This is an independent verified change on top of the version-7 server-authoritative Ao orb, not a claim of full local/online parity.

## Local rule being ported

Source: `Assets/Scripts/Prototype/HeldSpell.cs`, `PlayerInputReader.cs`, and `PrototypeCamera.cs`. While a Gojo Ao orb is held, Shift+mouse wheel changes its selected launch range in increments of 2 m, defaulting to 12 m, clamped to 4..20 m. The selection persists after a shot so the next created orb uses the same range. Scrolling while the orb is flying/persistent or before creation does not change the range. Regular camera zoom must not also occur during range selection.

## Version 8 protocol and implementation

- The **Inputs** message now appends one signed 8-bit `rangeSteps` to every input record **after** the existing `flags` byte. The protocol version is 8 (v7 clients and servers are incompatible with v8). Actor snapshot field order does not change.
- Gojo range steps are validated in [-3,+3] per command; Sukuna must submit 0, or the entire malformed packet is rejected. Server alone owns `Actor.aoSelectedRange` and clamps it to [4,20] m.
- On held Ao, server processes range adjustment before the Q action in the same input tick; launch distance is the selected range, not the former hard-coded 12 m. The selected value persists between shots but resets to 12 m for a fresh actor/round.
- The Gojo client samples Shift+wheel over the playfield, normalizes +/-120 legacy wheel units, queues its signed delta to the next 60 Hz input command, and transmits it once. Current held distance appears on the Gojo HUD using the existing server `aoRemaining` snapshot.
- The optional `PrototypeCamera.SuppressZoom` property stops the **online Gojo** zoom on the matching range-selection input; default is false, so existing local camera behavior is preserved. Holding Q or flying without a held orb does not suppress normal zoom.

## Build and automated verification

- Native MSVC 2026 x64 C++17 server and native tests built in isolated `%TEMP%/JujutsuDuel_v8_range_build`. Unit tests passed (exit 0). Standard `Tools/BuildOnlineServer.ps1` subsequently built the current v8 `Server/build/Release/JujutsuServer.exe` and `JujutsuNet.dll`; standard native tests passed.
- Unity Windows Development build with Unity 6000.5.5f1: `Build/OnlinePhase12-20261108-013846`; `Logs/OnlinePhase12/build.json` reports Succeeded, 0 errors, 489 warnings. Native plugin hash in built client matches source plugin.
- Primary two-client Ao range test, using **separate Unity processes on one PC**, passed after fixing the spectator-side test assertion. Final standard-path run: `Logs/OnlinePhase8AoRange/Run-20261108-014124`. Both P1/P2 reports `passed=true`, `errors=0`. Observed held selection 12 -> 18 -> 14 m, first launch at 14 m, and second held/launch at persisted 14 m. Two Ao collisions produced Sukuna HP 100 -> 60 -> 20, Gojo energy 1000 -> 975 -> 950; 3-second fields, pull, and no unconditional Domain Amplification immunity observed. Same-tick actor states: **978** matched, **0** mismatches.
- Initial range run `Run-20261108-013713`: P1 passed, P2 failed because the test checked whether P2 itself had requested Gojo wheel steps instead of checking the server-visible range. This was a **test harness assertion mistake**, not an observed gameplay state disagreement. The assertion was repaired; `Run-20261108-013916` then passed both clients (998 states, 0 mismatches), followed by final standard-path pass above.
- Version-8 regressions on the standard server and same Unity build: basic combat and restart `Logs/OnlinePhase4/Run-20261108-014236` (136 states, 0 mismatches), defenses `Logs/OnlinePhase5Defense/Run-20261108-014315` (78 states, 0 mismatches), Cleave `Logs/OnlinePhase5Cleave/Run-20261108-014353` (146 states, 0 mismatches), aerial movement `Logs/OnlinePhase5Air/Run-20261108-014433` (722 states, 0 mismatches). Both client reports passed each test.

## Limitations and next step

The actual input hardware action Shift+wheel, subjective camera-zoom behavior, and two-physical-PC v8 interaction have **not** been manually verified: the development probe injected range commands using the same serializable input field. The previous two-physical-PC verification was on v7. Do not claim actual v8 laptop success before it has been observed.

The prior unported local features remain unported: camera-directed **spatial** aim (vertical targeting), map collision/line-of-sight and collision-safe pull, Gojo X-to-orb movement, and Ao/Aka fusion. Range selection should not be described as completing local Ao parity.

Version-8 laptop and desktop binaries must be distributed together. Existing v7 laptop zip must not be reused with v8 server.
