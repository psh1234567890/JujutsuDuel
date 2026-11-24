# Result and rematch UI (2026-11-24)

This is the presentation layer for the existing local DuelResult and the
host-authoritative NGO result states. The change does not alter win conditions,
health damage, character spawning, network RPCs, or round timing.

## Local duel

- Victory, defeat, and draw each show a centered, dimmed result card.
- The card shows the actual player's and opponent's remaining health, plus
  the existing Rematch/R and Character Select actions.
- Rematch preserves the existing scene-reload reset: health, energy, queued
  attacks, and temporary combat state are recreated.
- Result labels derive exclusively from `DuelResult.Outcome`; the player cannot
  initiate a rematch until the verdict is latched.

## NGO LAN duel (protocol 43)

- Terminal `DuelNgoFighter.Round` network states (Won/Lost/Draw) trigger the
  centered result panel. Being eliminated while a multiplayer round is still
  active does not show an early final result.
- The host alone sees an enabled Next Round button when 2+ players remain in
  the room. Other participants see a host-waiting message and may leave.
- The result panel uses the existing `DuelNgoLobby.StartRound` entrypoint and
  preserves the host-owned round authority. No player-ready handshake exists.
- Its bounds scale inside the display and its region blocks combat pointer
  recapture when the result is visible. The camera already releases the cursor
  when the player's round is no longer active.

## Verification

- Local opt-in Windows build/QA `--local-duel-qa=...` validates each verdict,
  the results card and health values, old rematch keyboard/button routes,
  selection return, and all existing regression checks.
- NGO development build `--ngo-lobby-ui-qa=...` checks result state mapping
  and responsive geometry at five desktop resolutions.
- Same-PC NGO host and client combat smoke verifies authority, a round
  completion, disconnect, reconnect and next-round state reset.
- GPU-enabled 2-client LAN connection tests check for Unity IMGUI exceptions.

Still to review manually: real two-computer GUI clicks, mouse focus on the
result, artwork/font rendering at 4:3 and ultrawide resolutions, and actual
8-player usability. Do not imply manual QA or public internet support.
