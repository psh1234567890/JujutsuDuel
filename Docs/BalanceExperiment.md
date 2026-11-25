# NGO balance experiment (development QA)

This experiment runs two independent NGO players in real time using virtual
Unity Input System keyboards and mice. All moves and actions pass through
CollectLocalInput and the normal server-authoritative gameplay path. It does
not change character stats, attack rules, or the protocol. The controller
reads replicated actor positions/state; it is a deterministic-style scripted
policy, not a screen-only human player or a live language-model competitor.
Real-time frame and network scheduling can still vary between runs.

The experiment is compiled only into development builds and requires an
explicit balance QA argument and batch mode. It restricts the host listener
to loopback and rejects non-loopback client addresses. Never use it to play
on public servers.

## Running a matched pair

Build the NGO development executable using
JujutsuDuel.EditorTools.DuelNgoSetup.BuildSavedArenaFromCommandLine with
-ngo-development. Run two instances on the same PC, after closing unrelated
game instances. Example arguments (separate processes):

Host:
    -batchmode -nographics --ngo-host --ngo-port=27989 --ngo-character=gojo --balance-policy=mixed --balance-seconds=35 --ngo-balance-qa=host.json

Client:
    -batchmode -nographics --ngo-client --ngo-address=127.0.0.1 --ngo-port=27989 --ngo-character=sukuna --balance-policy=mixed --balance-seconds=35 --ngo-balance-qa=client.json

Use unique report/log paths per run, wait for both processes to exit, then
repeat with characters swapped. Duration is bounded to 10-120 seconds.
A timeout is not a win or a draw. Disconnection/start failures are invalid.
The close policy exercises basic close-range input; mixed was used for the
initial experiments and does not exercise every technique.

## Data

Each report contains the character, role, policy, duration, outcome, starting
and ending health, remaining energy, input request counts, and approximately
one-second snapshots of both fighters. The host additionally records damage
by target/attack kind using the existing Health.Damaged event, distinguishing
domain sure-hit damage. Input request counts are not accepted casts or hit
rates. Damage totals do not count blocked/zero-damage events. End state is
captured before either process shuts down; host values are authoritative.
Cross-check complementary outcomes and mirrored HP/energy values.

## Initial evidence (2026-11-24)

The first two mixed-policy pilot runs timed out at 22 seconds. Their final
client snapshots were invalidated by shutdown, but synchronized samples near
21 seconds showed Sukuna ahead. The capture bug was corrected before the
second matched pair.

| Host | Winner | Host elapsed seconds | Gojo final HP | Sukuna final HP |
| --- | --- | ---: | ---: | ---: |
| Gojo | Sukuna | 27.845 | 0/1000 | 1680/2000 |
| Sukuna | Sukuna | 27.991 | 0/1000 | 1760/2000 |

Both corrected runs agreed across peers on the outcome and final HP/energy.
Host damage totals received by Gojo: Dismantle 1844 and domain Cleave 156
across the two matches. Damage received by Sukuna: Ao 320 and Aka 240.
The NGO normal-mode automated QA remains 56/56 with the experiment disabled.

These results describe one limited scripted policy, not the human matchup
or a statistically reliable win rate. In particular, Gojo did not activate
Infinity, both fighters omitted healing, and fusion and Mahoraga were not
exercised. Improve and cross-match policies before considering numerical
balance changes. The host/client comparison does not substitute for a
multi-PC/latency test or screen-based play.
## Screen-based agent playtest

The same development player supports a second loopback mode driven by one
controller per player. Start the graphical executable twice. Use a fresh,
shared absolute output directory for each match and a free UDP port.

    JujutsuDuelNGO.exe --ngo-host --ngo-port=27991 --ngo-character=gojo --ngo-agent-qa=<directory>
    JujutsuDuelNGO.exe --ngo-client --ngo-address=127.0.0.1 --ngo-port=27991 --ngo-character=sukuna --ngo-agent-qa=<directory>

Quote the entire directory argument when it contains spaces. Use the
development-build procedure above and keep both game windows visible. The host
starts the round when the two players are connected.

- Read the PNG for your role and current step. The initial view is
  `host-0.png` or `client-0.png`. Its matching JSON appears once the image is
  ready. For a screen-only playtest, give each agent its own PNG and control
  reference. Keep the observation JSON and combat log with the match operator.
- Submit the next action through `host-command-1.json` or
  `client-command-1.json`, incrementing the number every turn. Write to a
  temporary file first, then rename it into place. Example content:
  `{"step":1,"keys":["W","C"],"dx":0,"dy":0,"left":false,"right":false}`.
  Keys apply for the two-second interval by default. Set `holdSeconds` from
  0.1 to 2 to release them sooner. Camera delta and mouse buttons are applied
  on its first input frame.
- The host schedules the interval on the NGO clock once both commands arrive,
  then freezes the host's gameplay clock at the boundary. NGO continues to
  replicate to both windows. Wait for the next image before deciding again.
- The game records each player's outcome in `<role>-result.txt`. A controller
  can submit `"quit":true` to stop at the next boundary. The development harness
  also stops on disconnection, a command timeout, or 80 turns.

The host's `combat.jsonl` records action acceptance, Gojo spell launches and
interruptions, Mahoraga summons, and HP damage as independent events. An accepted input may prepare a cast, buffer an attack, or activate a
technique. Use actual damage, summon HP and the resulting state to determine
what happened. Each observation includes root and presentation positions.
For a direct transport comparison, join host and client `movementSamples` by
tick. These samples are the host's sent and client's received owner movement
snapshots for the client character. The two screenshots can still render
different interpolation frames.

The first screen-only match used Gojo as host and Sukuna as client. Two
independent agents sent 30 input turns based on their own PNGs. Sukuna won
at 59.97 seconds of host gameplay. The final HP was Gojo 0/1000 and
Sukuna 1995/2000. All 31 paired observations agreed on HP and 2279 paired
owner movement samples matched their sent positions at the same server ticks.
The controlled role-swap smoke exercised Gojo on the client and Sukuna as
host, including a verified Mahoraga summon and a refused early Red release.
The Windows NGO combat and rejoin smoke passed with agent mode disabled.
