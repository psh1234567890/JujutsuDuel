#if DEVELOPMENT_BUILD
using System;
using System.Collections;
using System.Linq;
using JujutsuDuel.NgoPrototype;
using JujutsuDuel.Prototype;
using Unity.Netcode;
using UnityEngine;
using UnityEngine.InputSystem;
using UnityEngine.InputSystem.LowLevel;

namespace JujutsuDuel.Diagnostics
{
    internal sealed class DuelNgoCombatVerification : MonoBehaviour
    {
        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.AfterSceneLoad)]
        private static void StartIfRequested()
        {
            if (Array.IndexOf(Environment.GetCommandLineArgs(), "--ngo-combat-smoke") < 0) return;
            var lobby = FindAnyObjectByType<DuelNgoLobby>();
            if (lobby == null) return;
            var test = lobby.gameObject.AddComponent<DuelNgoCombatVerification>();
            test.StartCoroutine(test.Run(lobby));
        }

        private DuelNgoFighter OwnFighter => Fighter(true);
        private DuelNgoFighter OtherFighter => Fighter(false);

        private static DuelNgoFighter Fighter(bool owner) =>
            NetworkManager.Singleton.SpawnManager?.PlayerObjects
                .Where(player => player.IsOwner == owner)
                .Select(player => player.GetComponent<DuelNgoFighter>())
                .FirstOrDefault();

        private IEnumerator Run(DuelNgoLobby lobby)
        {
            var keyboard = InputSystem.AddDevice<Keyboard>();
            var mouse = InputSystem.AddDevice<Mouse>();
            yield return Until(() => OwnFighter != null && OtherFighter != null);
            if (!Check("two players spawned", OwnFighter != null && OtherFighter != null)) yield break;

            bool host = NetworkManager.Singleton.IsHost;
            if (host) lobby.StartRound();
            yield return Until(() => OwnFighter != null && OtherFighter != null &&
                OwnFighter.Round.Value == DuelNgoFighter.RoundState.Active &&
                OtherFighter.Round.Value == DuelNgoFighter.RoundState.Active);
            var local = OwnFighter;
            var remote = OtherFighter;
            if (!Check("round active with selected fighters", local != null && remote != null &&
                local.Round.Value == DuelNgoFighter.RoundState.Active && local.Gojo != host && remote.Gojo == host))
                yield break;

            var gojo = host ? remote : local;
            var sukuna = host ? local : remote;
            yield return new WaitForSeconds(.2f);
            if (!host)
            {
                InputSystem.QueueStateEvent(keyboard, new KeyboardState(Key.W));
                yield return Until(() => Vector3.Distance(local.transform.position, remote.transform.position) < 1.85f);
                InputSystem.QueueStateEvent(keyboard, new KeyboardState());
                if (!Check("client approaches via movement input",
                    Vector3.Distance(local.transform.position, remote.transform.position) < 1.85f))
                    yield break;
                yield return new WaitForSeconds(.2f);
                InputSystem.QueueStateEvent(mouse, new MouseState().WithButton(MouseButton.Left));
                yield return null;
                InputSystem.QueueStateEvent(mouse, new MouseState());
            }

            var gojoMotion = gojo.GetComponentInChildren<GojoTwoHitMotion>();
            yield return Until(() => gojoMotion.VisibleStage == 0 && gojoMotion.SourceTime > .18f);
            float jabTime = gojoMotion.SourceTime;
            float jabFrameTime = Time.time;
            yield return new WaitForSeconds(.06f);
            float sampled = gojoMotion.SourceTime - jabTime;
            if (!Check("trimmed Gojo jab plays at 1.5x on this peer", gojoMotion.VisibleStage == 0
                && jabTime >= 5f / 30f && Mathf.Abs(sampled - (Time.time - jabFrameTime) * 1.5f) < .045f))
                yield break;

            yield return Until(() => sukuna.HealthPoints.Value < 2000);
            if (!Check("remote punch replicated", sukuna.HealthPoints.Value == 1980)) yield break;
            yield return new WaitForSeconds(.9f);
            if (!host)
            {
                InputSystem.QueueStateEvent(keyboard, new KeyboardState(Key.G));
                yield return null;
                InputSystem.QueueStateEvent(keyboard, new KeyboardState());
            }

            yield return Until(() => gojo.CastingDomain);
            if (!Check("Gojo domain startup replicated", gojo.CastingDomain && !gojo.DomainActive)) yield break;
            yield return null;
            var voice = gojo.transform.Find("Unlimited Void chant")?.GetComponent<AudioSource>();
            if (!Check("Gojo domain chant plays on this peer", voice != null && voice.isPlaying
                && Mathf.Abs(voice.clip.length - 3.6644f) < .01f)) yield break;
            if (host)
            {
                var shrine = sukuna.GetComponent<DuelDomain>();
                yield return new WaitForSeconds(DuelDomain.GojoChantSeconds + DuelDomain.GojoBarrierSeconds
                    - shrine.CastSeconds + .15f);
                InputSystem.QueueStateEvent(keyboard, new KeyboardState(Key.G));
                yield return null;
                InputSystem.QueueStateEvent(keyboard, new KeyboardState());
            }
            yield return Until(() => gojo.CastingDomain && sukuna.CastingDomain);
            if (!Check("both domain startup states replicated", gojo.CastingDomain && sukuna.CastingDomain)) yield break;
            yield return Until(() => sukuna.transform.Find("Malevolent Shrine chant") != null);
            var shrineChant = sukuna.transform.Find("Malevolent Shrine chant")?.GetComponent<AudioSource>();
            if (!Check("Sukuna plays both domain lines before opening Shrine on this peer", shrineChant != null
                && shrineChant.clip.samples == 188416 && !sukuna.DomainActive)) yield break;
            yield return new WaitForSeconds(.75f);
            var shrineMotion = sukuna.GetComponentInChildren<GojoTwoHitMotion>();
            var leftMiddle = shrineMotion.animator.GetBoneTransform(HumanBodyBones.LeftMiddleDistal);
            var rightMiddle = shrineMotion.animator.GetBoneTransform(HumanBodyBones.RightMiddleDistal);
            if (!Check("Sukuna forms the two-handed seal on this peer", shrineMotion.ShowingDomainCast
                && Vector3.Distance(leftMiddle.position, rightMiddle.position) < .055f)) yield break;
            yield return Until(() => gojo.DomainActive && sukuna.DomainActive);
            if (!Check("both domains finished", gojo.DomainActive && sukuna.DomainActive)) yield break;
            var shrineMusic = sukuna.transform.Find("Malevolent Shrine music")?.GetComponent<AudioSource>();
            if (!Check("Shrine music waits after the chant", shrineMusic != null
                && shrineMusic.timeSamples == 0 && shrineMusic.clip.samples == 36 * shrineMusic.clip.frequency)) yield break;
            int gojoHealth = gojo.HealthPoints.Value;
            yield return new WaitForSeconds(.4f);
            if (!Check("overlap cancels sure hits", gojo.ClashesWith(sukuna) && !gojo.Locked && !sukuna.Locked
                && gojo.HealthPoints.Value == gojoHealth && gojoHealth >= 976
                && gojo.EnergyPoints.Value == 950 && sukuna.EnergyPoints.Value == 3800)) yield break;
            yield return Until(() => shrineMusic != null && shrineMusic.timeSamples > 0);
            if (!Check("Shrine music begins on this peer", shrineMusic != null && shrineMusic.timeSamples > 0)) yield break;

            if (!host)
            {
                NetworkManager.Singleton.Shutdown();
                yield return Until(() => !NetworkManager.Singleton.IsListening && !NetworkManager.Singleton.ShutdownInProgress);
                yield return new WaitForSeconds(.35f);
                lobby.RejoinForCombatVerification();
            }
            else
            {
                yield return Until(() => sukuna.Round.Value == DuelNgoFighter.RoundState.Won);
                if (!Check("disconnect awards remaining player the round", sukuna.Round.Value == DuelNgoFighter.RoundState.Won))
                    yield break;
            }

            yield return Until(() => OwnFighter != null && OtherFighter != null &&
                (host ? OtherFighter != gojo : OwnFighter != gojo));
            if (!Check("reconnected player spawned", OwnFighter != null && OtherFighter != null &&
                (host ? OtherFighter != gojo : OwnFighter != gojo))) yield break;
            if (host) lobby.StartRound();
            yield return Until(() => OwnFighter != null && OtherFighter != null &&
                OwnFighter.Round.Value == DuelNgoFighter.RoundState.Active);
            if (!Check("next round resets health and energy", OwnFighter != null && OtherFighter != null &&
                OwnFighter.Round.Value == DuelNgoFighter.RoundState.Active &&
                OwnFighter.HealthPoints.Value == (host ? 2000 : 1000) &&
                OtherFighter.HealthPoints.Value == (host ? 1000 : 2000) &&
                OwnFighter.EnergyPoints.Value == (host ? 4000 : 1000))) yield break;

            gojo = host ? OtherFighter : OwnFighter;
            sukuna = host ? OwnFighter : OtherFighter;
            if (!host) yield return Tap(keyboard, Key.Q);
            yield return Until(() => gojo.AoPhase.Value == (byte)SpellState.Holding);
            yield return Until(() => gojo.transform.Find("Gojo spell chant") != null);
            var chant = gojo.transform.Find("Gojo spell chant")?.GetComponent<AudioSource>();
            if (!Check("Ao chant starts on both peers", chant != null && chant.isPlaying
                && chant.clip == GojoSpellChant.ClipFor(AttackKind.Ao))) yield break;
            yield return new WaitForSeconds(.16f);
            if (!host) yield return Tap(keyboard, Key.Q);
            yield return new WaitForSeconds(.32f);
            if (!Check("the host rejects an early remote Ao release",
                gojo.AoPhase.Value == (byte)SpellState.Holding)) yield break;
            if (host)
            {
                yield return new WaitForSeconds(.25f);
                gojo.Health.ApplyDamage(55);
            }
            yield return Until(() => gojo.AoPhase.Value == (byte)SpellState.Empty && !chant.isPlaying);
            if (!Check("heavy damage clears Ao and stops its chant on both peers",
                gojo.AoPhase.Value == (byte)SpellState.Empty && !chant.isPlaying)) yield break;

            if (!host) yield return Tap(keyboard, Key.E);
            yield return Until(() => chant.isPlaying && chant.clip == GojoSpellChant.ClipFor(AttackKind.Aka));
            if (!Check("Aka starts a new chant after interruption", chant.isPlaying
                && chant.clip == GojoSpellChant.ClipFor(AttackKind.Aka))) yield break;
            yield return Until(() => !chant.isPlaying);
            yield return new WaitForSeconds(.15f);
            var gojoHands = gojo.GetComponentInChildren<GojoSpellHands>();
            if (!host) yield return Tap(keyboard, Key.E);
            // Both peers can observe when the host accepts the input. Only the guest sends it.
            yield return Until(() => gojo.AkaStatus == AkaAimStatus.Aiming);
            if (!Check("Aka enters the aiming state on this peer", gojo.AkaStatus == AkaAimStatus.Aiming))
                yield break;
            float aimStartedAt = Time.time;
            yield return new WaitForSeconds(HeldSpell.AkaFireDelay * .5f);
            if (!Check("Aka points before releasing the held orb on both peers",
                gojo.AkaPhase.Value == (byte)SpellState.Holding
                && gojoHands != null && gojoHands.AkaPhase == AkaCastPhase.Aiming)) yield break;
            yield return Until(() => gojo.AkaPhase.Value == (byte)SpellState.Flying);
            if (!Check("Aka automatically launches after half a second of aiming",
                gojo.AkaPhase.Value == (byte)SpellState.Flying
                && Mathf.Abs(Time.time - aimStartedAt - HeldSpell.AkaFireDelay) < .2f)) yield break;

            yield return Tap(keyboard, Key.C);
            yield return Until(() => gojo.Defending && sukuna.Defending);
            yield return null;
            var membrane = gojo.transform.Find("Infinity membrane")?.GetComponent<Renderer>();
            var sukunaAnimator = sukuna.GetComponentInChildren<GojoTwoHitMotion>().animator;
            var leftAura = sukunaAnimator.GetBoneTransform(HumanBodyBones.LeftHand)
                .Find("Left hand cursed energy")?.GetComponent<Renderer>();
            var rightAura = sukunaAnimator.GetBoneTransform(HumanBodyBones.RightHand)
                .Find("Right hand cursed energy")?.GetComponent<Renderer>();
            if (!Check("both defense effects appear on this peer", gojo.Defending && sukuna.Defending
                && membrane != null && membrane.enabled && leftAura != null && leftAura.enabled
                && rightAura != null && rightAura.enabled)) yield break;
            yield return Tap(keyboard, Key.C);
            yield return Until(() => !gojo.Defending && !sukuna.Defending);
            yield return null;
            if (!Check("both defense effects hide on this peer", !gojo.Defending && !sukuna.Defending
                && !membrane.enabled && !leftAura.enabled && !rightAura.enabled)) yield break;
            if (host) yield return Tap(keyboard, Key.F);
            yield return Until(() => sukuna.SummonHealth == 400);
            if (!Check("Mahoraga spawns with 400 HP on both peers", sukuna.SummonHealth == 400)) yield break;
            yield return Until(() => MahoragaAdaptation.SnapshotHasWheel(
                sukuna.MahoragaAdaptationSnapshot));
            if (!Check("Mahoraga adaptation identity replicates on both peers",
                MahoragaAdaptation.SnapshotHasWheel(sukuna.MahoragaAdaptationSnapshot)
                && MahoragaAdaptation.SnapshotSummoned(sukuna.MahoragaAdaptationSnapshot)))
                yield break;

            // Only the authoritative host mutates the actual adaptation model.
            // The remote Gojo client must see the identical packed progress.
            if (host)
            {
                var active = sukuna.GetComponent<MahoragaSummon>().Active;
                active.Adaptation.Observe(MahoragaAdaptation.Phenomenon.Blue);
                active.Adaptation.Observe(MahoragaAdaptation.Phenomenon.Red);
            }
            yield return Until(() =>
                MahoragaAdaptation.UnpackProgress(sukuna.MahoragaAdaptationSnapshot,
                    MahoragaAdaptation.Phenomenon.Blue, out _, out _, out _)
                && MahoragaAdaptation.UnpackProgress(sukuna.MahoragaAdaptationSnapshot,
                    MahoragaAdaptation.Phenomenon.Red, out _, out _, out _));
            if (!Check("Server simultaneously replicates Blue and Red adaptation to both peers",
                MahoragaAdaptation.UnpackProgress(sukuna.MahoragaAdaptationSnapshot,
                    MahoragaAdaptation.Phenomenon.Blue, out int blueStart, out _, out _)
                && blueStart == 0
                && MahoragaAdaptation.UnpackProgress(sukuna.MahoragaAdaptationSnapshot,
                    MahoragaAdaptation.Phenomenon.Red, out int redStart, out _, out _)
                && redStart == 0)) yield break;
            // The host may otherwise advance its authoritative model before
            // the other peer has received the first 0/0 snapshot (coalescing
            // NetworkVariable writes is legal and not a data-loss failure).
            if (host) yield return new WaitForSeconds(.8f);
            if (host)
            {
                var model = sukuna.GetComponent<MahoragaSummon>().Active.Adaptation;
                model.Observe(MahoragaAdaptation.Phenomenon.Blue);
                model.Tick(20f);
            }
            yield return Until(() =>
                MahoragaAdaptation.UnpackProgress(sukuna.MahoragaAdaptationSnapshot,
                    MahoragaAdaptation.Phenomenon.Blue, out int blue, out _, out _)
                && blue >= 1);
            if (!Check("Blue stage advances independently while Red remains at zero on both peers",
                MahoragaAdaptation.UnpackProgress(sukuna.MahoragaAdaptationSnapshot,
                    MahoragaAdaptation.Phenomenon.Blue, out int blueStage, out _, out _)
                && blueStage == 1
                && MahoragaAdaptation.UnpackProgress(sukuna.MahoragaAdaptationSnapshot,
                    MahoragaAdaptation.Phenomenon.Red, out int redStage, out _, out _)
                && redStage == 0)) yield break;
            Debug.Log("[NGO Combat] PASS complete");
        }

        private static IEnumerator Tap(Keyboard keyboard, Key key)
        {
            InputSystem.QueueStateEvent(keyboard, new KeyboardState(key));
            yield return null;
            InputSystem.QueueStateEvent(keyboard, new KeyboardState());
        }

        private static IEnumerator Until(Func<bool> condition)
        {
            float stopAt = Time.realtimeSinceStartup + 10f;
            while (!condition() && Time.realtimeSinceStartup < stopAt) yield return null;
        }

        private static bool Check(string label, bool passed)
        {
            Debug.Log("[NGO Combat] " + (passed ? "PASS " : "FAIL ") + label);
            if (!passed) Application.Quit(1);
            return passed;
        }
    }
}
#endif
