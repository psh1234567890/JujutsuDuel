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
