#if UNITY_EDITOR || DEVELOPMENT_BUILD
using System;
using System.IO;
using UnityEngine;
using UnityEngine.SceneManagement;

namespace JujutsuDuel.Online
{
    // Two-player, opt-in v7 authoritative Ao lifecycle verification.
    internal sealed class OnlineAoProbe : MonoBehaviour
    {
        [Serializable]
        sealed class Report
        {
            public bool completed, passed, twoPlayers, heldOne, flyingOne, fieldOne, expiredOne,
                        heldTwo, flyingTwo, fieldTwo, expiredTwo, creationCost, noSecondCost,
                        firstHit, secondHit, pullObserved, amplificationSeen, amplificationDidNotBlock,
                        heldOrbVisual, flightOrbVisual, fieldRingVisual, noBlueSlash = true,
                        rangePlusThree, rangeMinusTwo, firstLaunchRange14, secondHeldRange14,
                        secondLaunchRange14, sukunaRangeZero = true;
            public int playerId, errors, aoRequests, sukunaHealth = 100, gojoEnergy;
            public uint firstCastTick, firstLaunchTick, firstFieldTick, firstExpiredTick,
                        secondCastTick, secondLaunchTick, secondFieldTick, secondExpiredTick,
                        maxAoSerial, maxAoHitSerial;
            public float pullDistance, firstFieldRemaining, secondFieldRemaining;
            public int requestedRangeSteps;
            public string failure;
        }

        const string Prefix = "--online-ao-probe=";
        const double MinimumElapsedSeconds = 25.0;
        const double MaxElapsedSeconds = 57.0;
        readonly Report report = new Report();
        OnlineDuelClient client;
        string output, capturePath;
        bool captured;
        double started;
        bool firstCreateSent, firstLaunchSent, secondCreateSent, secondLaunchSent, amplificationSent,
             plusThreeSent, minusTwoSent;
        float pullStartX;
        uint firstFieldStartTick;
        bool fieldPullReference;

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.BeforeSceneLoad)]
        static void Install()
        {
            if (Array.Exists(Environment.GetCommandLineArgs(), a => a.StartsWith(Prefix, StringComparison.Ordinal)))
            {
                SceneManager.sceneLoaded -= Loaded;
                SceneManager.sceneLoaded += Loaded;
            }
        }

        static void Loaded(Scene scene, LoadSceneMode mode)
        {
            if (scene.path == OnlineDuelClient.ScenePath && FindAnyObjectByType<OnlineAoProbe>() == null)
                new GameObject("Opt-in online Ao lifecycle check").AddComponent<OnlineAoProbe>();
        }

        void Start()
        {
            client = FindAnyObjectByType<OnlineDuelClient>();
            foreach (string arg in Environment.GetCommandLineArgs())
            {
                if (arg.StartsWith(Prefix, StringComparison.Ordinal))
                    output = arg.Substring(Prefix.Length);
                if (arg.StartsWith("--online-ao-capture=", StringComparison.Ordinal))
                    capturePath = arg.Substring("--online-ao-capture=".Length);
            }
            started = Time.realtimeSinceStartupAsDouble;
            if (client == null || string.IsNullOrEmpty(output))
            {
                Debug.LogError("Online Ao probe requires client and output path.");
                enabled = false;
                return;
            }
            client.ProbeIntent = Intent;
            client.ProbeDefense = Defense;
            client.ProbeAo = Ao;
            client.ProbeAoRangeSteps = RangeSteps;
            client.InputGenerated += Input;
            client.SnapshotReceived += Snapshot;
            Application.logMessageReceived += Log;
        }

        // Stand at the server's initial x=-4/+4, z=0. Gojo aims along +X toward Sukuna.
        // Keep the defender stationary so sphere contact and 3m field pull can be measured.
        Vector3 Intent() => new Vector3(0f, 0f, client.PlayerId == 1 ? 90f : -90f);

        bool Defense()
        {
            if (client.PlayerId == 2 && report.firstHit && !amplificationSent && client.RoundPhase == 1)
            {
                amplificationSent = true;
                return true;
            }
            return false;
        }

        bool Ao()
        {
            if (client.PlayerId != 1 || client.RoundPhase != 1 || !client.HasActor(0) || !client.HasActor(1))
                return false;
            byte phase = client.GetAoPhase(0);
            uint tick = client.ServerTick;
            if (!firstCreateSent && client.GetAoSerial(0) == 0)
            {
                firstCreateSent = true;
                report.aoRequests++;
                return true;
            }
            if (firstCreateSent && !firstLaunchSent && phase == 1 && report.firstCastTick != 0 &&
                tick >= report.firstCastTick + 21)
            {
                firstLaunchSent = true;
                report.aoRequests++;
                return true;
            }
            if (!secondCreateSent && report.expiredOne && report.firstHit &&
                client.GetDefense(1) == 2 && phase == 0 && tick >= report.firstExpiredTick + 9)
            {
                secondCreateSent = true;
                report.aoRequests++;
                return true;
            }
            if (secondCreateSent && !secondLaunchSent && phase == 1 && report.secondCastTick != 0 &&
                tick >= report.secondCastTick + 9)
            {
                secondLaunchSent = true;
                report.aoRequests++;
                return true;
            }
            return false;
        }

        sbyte RangeSteps()
        {
            if (client.PlayerId != 1 || client.RoundPhase != 1 ||
                client.GetAoPhase(0) != 1 || report.firstCastTick == 0)
                return 0;
            uint tick = client.ServerTick;
            if (!plusThreeSent && tick >= report.firstCastTick + 3)
            {
                plusThreeSent = true;
                report.requestedRangeSteps += 3;
                return 3;
            }
            if (plusThreeSent && report.rangePlusThree && !minusTwoSent &&
                tick >= report.firstCastTick + 10)
            {
                minusTwoSent = true;
                report.requestedRangeSteps -= 2;
                return -2;
            }
            return 0;
        }

        void Input(MoveInput command)
        {
            if (client.PlayerId == 2 && command.RangeSteps != 0)
                report.sukunaRangeZero = false;
        }
        void Snapshot(uint tick, OnlineActorState[] states)
        {
            report.playerId = client.PlayerId;
            report.twoPlayers |= client.HasActor(0) && client.HasActor(1);
            if (!report.twoPlayers || client.RoundPhase != 1)
                return;
            byte phase = client.GetAoPhase(0);
            float distanceOrSeconds = client.GetAoRemaining(0);
            Vector3 orb = client.GetAoPosition(0);
            var target = client.GetActor(1);
            uint casts = client.GetAoSerial(0), hits = client.GetAoHitSerial(0);
            int energy = client.GetEnergy(0);
            report.maxAoSerial = Math.Max(report.maxAoSerial, casts);
            report.maxAoHitSerial = Math.Max(report.maxAoHitSerial, hits);

            if (casts == 1 && phase == 1)
            {
                report.heldOne = true;
                if (report.firstCastTick == 0) report.firstCastTick = tick;
                report.creationCost |= energy == 975;
                report.rangePlusThree |= Mathf.Abs(distanceOrSeconds - 18f) < .05f;
                report.rangeMinusTwo |= Mathf.Abs(distanceOrSeconds - 14f) < .05f;
            }
            if (casts == 1 && phase == 2)
            {
                report.flyingOne = true;
                if (report.firstLaunchTick == 0) report.firstLaunchTick = tick;
                report.noSecondCost |= energy == 975;
                report.firstLaunchRange14 |= distanceOrSeconds > 0f && distanceOrSeconds <= 14f;
            }
            if (casts == 1 && phase == 3)
            {
                report.fieldOne = true;
                if (report.firstFieldTick == 0)
                {
                    report.firstFieldTick = tick;
                    firstFieldStartTick = tick;
                    pullStartX = target.X;
                    fieldPullReference = true;
                }
                report.firstFieldRemaining = Math.Max(report.firstFieldRemaining, distanceOrSeconds);
                report.firstHit |= hits == 1 && target.Health == 60 && energy == 975;
                if (fieldPullReference && tick > firstFieldStartTick)
                {
                    report.pullDistance = Math.Max(report.pullDistance, Mathf.Abs(target.X - pullStartX));
                    report.pullObserved |= report.pullDistance > .10f;
                }
            }
            if (casts == 1 && phase == 0 && report.fieldOne && report.firstExpiredTick == 0)
            {
                report.expiredOne = true;
                report.firstExpiredTick = tick;
            }
            if (report.firstHit && client.GetDefense(1) == 2)
                report.amplificationSeen = true;

            if (casts == 2 && phase == 1)
            {
                report.heldTwo = true;
                if (report.secondCastTick == 0) report.secondCastTick = tick;
                report.creationCost &= energy == 950;
                report.secondHeldRange14 |= Mathf.Abs(distanceOrSeconds - 14f) < .05f;
            }
            if (casts == 2 && phase == 2)
            {
                report.flyingTwo = true;
                if (report.secondLaunchTick == 0) report.secondLaunchTick = tick;
                report.noSecondCost &= energy == 950;
                report.secondLaunchRange14 |= distanceOrSeconds > 0f && distanceOrSeconds <= 14f;
            }
            if (casts == 2 && phase == 3)
            {
                report.fieldTwo = true;
                if (report.secondFieldTick == 0) report.secondFieldTick = tick;
                report.secondFieldRemaining = Math.Max(report.secondFieldRemaining, distanceOrSeconds);
                report.secondHit |= hits == 2 && target.Health == 20 && energy == 950;
                report.amplificationDidNotBlock |= report.amplificationSeen &&
                    client.GetDefense(1) == 2 && hits == 2 && target.Health == 20;
            }
            if (casts == 2 && phase == 0 && report.fieldTwo && report.secondExpiredTick == 0)
            {
                report.expiredTwo = true;
                report.secondExpiredTick = tick;
            }
            // Ao center must be finite, and the server's field lifetime must remain bounded.
            if (!OnlineRules.Finite(orb.x) || !OnlineRules.Finite(orb.y) || !OnlineRules.Finite(orb.z) ||
                !OnlineRules.Finite(distanceOrSeconds) || distanceOrSeconds < 0f || distanceOrSeconds > 20.01f)
            {
                report.failure = "Invalid authoritative Ao phase/position/remaining";
            }
            report.sukunaHealth = target.Health;
            report.gojoEnergy = energy;
        }

        void Update()
        {
            if (report.completed || client == null)
                return;
            var visual = FindAnyObjectByType<OnlineAoVisual>();
            if (visual != null)
            {
                bool orb = GameObject.Find("Online Ao orb (snapshot)") != null;
                report.heldOrbVisual |= report.heldOne && visual.Phase == 1 && orb;
                report.flightOrbVisual |= report.flyingOne && visual.Phase == 2 && orb;
                if (visual.Phase == 3 && orb)
                {
                    foreach (LineRenderer line in FindObjectsByType<LineRenderer>(FindObjectsInactive.Exclude,
                                 FindObjectsSortMode.None))
                    {
                        if (line.name == "Ao pull radius" && line.enabled && line.positionCount == 64)
                        {
                            report.fieldRingVisual = true;
                            break;
                        }
                    }
                }
            }
            if (!captured && visual != null && visual.Phase == 3 && report.fieldRingVisual
                && !string.IsNullOrEmpty(capturePath))
            {
                captured = true;
                ScreenCapture.CaptureScreenshot(capturePath);
            }
            // The former blue three-slash effect must never be created by Ao.
            foreach (OnlineCleaveVisual line in FindObjectsByType<OnlineCleaveVisual>(FindObjectsSortMode.None))
                if (line != null && line.name == "Online Cleave visual")
                    report.noBlueSlash = false;

            double elapsed = Time.realtimeSinceStartupAsDouble - started;
            bool complete = report.twoPlayers && report.expiredTwo && report.secondHit &&
                client.ServerTick >= report.secondExpiredTick + 30 &&
                elapsed >= MinimumElapsedSeconds;
            if (complete || elapsed >= MaxElapsedSeconds)
            {
                if (!complete && string.IsNullOrEmpty(report.failure))
                    report.failure = "Ao lifecycle timed out: phase=" + client.GetAoPhase(0) +
                                     " tick=" + client.ServerTick;
                Finish();
            }
        }

        void Log(string message, string stack, LogType type)
        {
            if (type == LogType.Error || type == LogType.Exception || type == LogType.Assert)
            {
                report.errors++;
                report.failure = message;
            }
        }

        void Finish()
        {
            report.completed = true;
            report.passed = report.twoPlayers && report.heldOne && report.flyingOne &&
                report.fieldOne && report.expiredOne && report.heldTwo && report.flyingTwo &&
                report.fieldTwo && report.expiredTwo && report.creationCost && report.noSecondCost &&
                report.firstHit && report.secondHit && report.pullObserved &&
                report.amplificationSeen && report.amplificationDidNotBlock &&
                report.heldOrbVisual && report.flightOrbVisual && report.fieldRingVisual &&
                report.noBlueSlash && report.rangePlusThree && report.rangeMinusTwo &&
                report.firstLaunchRange14 && report.secondHeldRange14 &&
                report.secondLaunchRange14 && report.sukunaRangeZero &&
                report.requestedRangeSteps == (client.PlayerId == 1 ? 1 : 0) &&
                report.maxAoSerial == 2 && report.maxAoHitSerial == 2 &&
                report.firstFieldRemaining > 0f && report.secondFieldRemaining > 0f &&
                report.sukunaHealth == 20 && report.gojoEnergy == 950 && report.errors == 0 &&
                string.IsNullOrEmpty(report.failure) && (client.PlayerId != 1 || report.aoRequests == 4);
            try
            {
                File.WriteAllText(output, JsonUtility.ToJson(report, true));
            }
            catch (Exception exception)
            {
                Debug.LogError("Online Ao probe report write failed: " + exception);
                report.passed = false;
            }
            Debug.Log("ONLINE_AO_PROBE " + JsonUtility.ToJson(report));
            client.Disconnect("Ao lifecycle probe completed");
            Application.Quit(report.passed ? 0 : 1);
        }

        void OnDestroy()
        {
            Application.logMessageReceived -= Log;
            if (client != null)
            {
                client.SnapshotReceived -= Snapshot;
                client.ProbeIntent = null;
                client.ProbeDefense = null;
                client.ProbeAo = null;
                client.ProbeAoRangeSteps = null;
                client.InputGenerated -= Input;
            }
        }
    }
}
#endif
