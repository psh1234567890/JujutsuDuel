#if UNITY_EDITOR || DEVELOPMENT_BUILD
using System;
using System.IO;
using UnityEngine;
using UnityEngine.SceneManagement;

namespace JujutsuDuel.Online
{
// Opt-in two-client check. Inputs are sent normally; HP and hit events come from the server.
internal sealed class OnlineCleaveProbe : MonoBehaviour
{
    [Serializable]
    sealed class Report
    {
        public bool completed, passed, twoPlayers, firstHit, cooldownRejected, infinitySeen,
                    secondBlocked, amplificationSeen, amplificationRejected, castVisual, hitVisual;
        public int playerId, errors, cleaveRequests, gojoHealth = 100, sukunaEnergy;
        public uint firstCastTick, secondCastTick, maxCleaveSerial, maxCleaveHitSerial;
        public string failure;
    }

    const string Prefix = "--online-cleave-probe=";
    readonly Report report = new Report();
    OnlineDuelClient client;
    string output;
    double started;
    uint cooldownAttemptTick, amplificationAttemptTick;
    bool firstSent, cooldownSent, secondSent, amplificationSent, gojoDefenseSent, sukunaDefenseSent;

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
        if (scene.path == OnlineDuelClient.ScenePath && FindAnyObjectByType<OnlineCleaveProbe>() == null)
            new GameObject("Opt-in online Cleave check").AddComponent<OnlineCleaveProbe>();
    }

    void Start()
    {
        client = FindAnyObjectByType<OnlineDuelClient>();
        foreach (string arg in Environment.GetCommandLineArgs())
            if (arg.StartsWith(Prefix, StringComparison.Ordinal))
                output = arg.Substring(Prefix.Length);
        started = Time.realtimeSinceStartupAsDouble;
        client.ProbeIntent = Intent;
        client.ProbeDefense = Defense;
        client.ProbeCleave = Cleave;
        client.SnapshotReceived += Snapshot;
        Application.logMessageReceived += Log;
    }

    Vector3 Intent()
    {
        if (client.PlayerId == 2 && client.RoundPhase == 1 && client.HasActor(1) &&
            client.GetActor(1).X > -1.95f)
            return new Vector3(-1, 0, -90);
        return new Vector3(0, 0, client.PlayerId == 1 ? 90 : -90);
    }

    bool Defense()
    {
        if (client.RoundPhase != 1 || !client.HasActor(0) || !client.HasActor(1))
            return false;
        if (client.PlayerId == 1 && report.firstHit && !gojoDefenseSent)
        {
            gojoDefenseSent = true;
            return true;
        }
        if (client.PlayerId == 2 && report.secondBlocked &&
            client.ServerTick >= report.secondCastTick + 42 && !sukunaDefenseSent)
        {
            sukunaDefenseSent = true;
            return true;
        }
        return false;
    }

    bool Cleave()
    {
        if (client.PlayerId != 2 || client.RoundPhase != 1 || !client.HasActor(0) || !client.HasActor(1))
            return false;
        var sukuna = client.GetActor(1);
        if (!firstSent && sukuna.X <= -1.95f && client.GetDefense(0) == 0)
        {
            firstSent = true;
            report.cleaveRequests++;
            return true;
        }
        if (!cooldownSent && report.firstCastTick > 0 && client.ServerTick >= report.firstCastTick + 15)
        {
            cooldownSent = true;
            cooldownAttemptTick = client.ServerTick;
            report.cleaveRequests++;
            return true;
        }
        if (!secondSent && report.cooldownRejected && client.GetDefense(0) == 1 &&
            client.ServerTick >= report.firstCastTick + 65)
        {
            secondSent = true;
            report.cleaveRequests++;
            return true;
        }
        if (!amplificationSent && report.secondBlocked && client.GetDefense(1) == 2 &&
            client.ServerTick >= report.secondCastTick + 65)
        {
            amplificationSent = true;
            amplificationAttemptTick = client.ServerTick;
            report.cleaveRequests++;
            return true;
        }
        return false;
    }

    void Snapshot(uint tick, OnlineActorState[] states)
    {
        report.playerId = client.PlayerId;
        report.twoPlayers |= client.HasActor(0) && client.HasActor(1);
        if (!report.twoPlayers || client.RoundPhase != 1)
            return;
        var gojo = client.GetActor(0);
        uint casts = client.GetCleaveSerial(1), hits = client.GetCleaveHitSerial(1);
        report.maxCleaveSerial = Math.Max(report.maxCleaveSerial, casts);
        report.maxCleaveHitSerial = Math.Max(report.maxCleaveHitSerial, hits);
        if (casts >= 1 && report.firstCastTick == 0)
            report.firstCastTick = tick;
        report.firstHit |= casts == 1 && hits == 1 && gojo.Health == 45 && client.GetEnergy(1) == 975;
        report.infinitySeen |= report.firstHit && client.GetDefense(0) == 1;
        if (client.PlayerId == 2 && cooldownAttemptTick > 0 && tick >= cooldownAttemptTick + 12 &&
            casts == 1 && client.GetEnergy(1) == 975)
            report.cooldownRejected = true;
        if (casts >= 2 && report.secondCastTick == 0)
            report.secondCastTick = tick;
        report.secondBlocked |= report.infinitySeen && report.secondCastTick > 0 &&
            tick >= report.secondCastTick + 15 && casts == 2 && hits == 1 && gojo.Health == 45 &&
            client.GetEnergy(1) == 950;
        report.amplificationSeen |= report.secondBlocked && client.GetDefense(1) == 2;
        if (client.PlayerId == 2 && amplificationAttemptTick > 0 && tick >= amplificationAttemptTick + 12 && casts == 2)
            report.amplificationRejected = true;
        report.gojoHealth = gojo.Health;
        report.sukunaEnergy = client.GetEnergy(1);
        foreach (var visual in FindObjectsByType<OnlineCleaveVisual>(FindObjectsInactive.Exclude))
        {
            report.castVisual |= !visual.IsHit;
            report.hitVisual |= visual.IsHit;
        }
    }

    void Update()
    {
        if (report.completed)
            return;
        // P2 checks the final rejected request before disconnecting. P1 waits for that
        // disconnect/result so its early exit cannot end the round before P2's check.
        bool ready = client.PlayerId == 1 ? report.amplificationSeen && client.RoundPhase == 2
                                          : report.amplificationRejected;
        if (ready || Time.realtimeSinceStartupAsDouble - started > 22)
        {
            if (!ready)
                report.failure = "Cleave round timed out";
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
        report.passed = report.twoPlayers && report.firstHit && report.infinitySeen &&
            report.secondBlocked && report.amplificationSeen &&
            report.castVisual && report.hitVisual && report.maxCleaveSerial == 2 &&
            report.maxCleaveHitSerial == 1 && report.gojoHealth == 45 && report.errors == 0 &&
            (client.PlayerId != 2 || report.amplificationRejected && report.cooldownRejected &&
             report.cleaveRequests == 4) &&
            string.IsNullOrEmpty(report.failure);
        File.WriteAllText(output, JsonUtility.ToJson(report, true));
        Debug.Log("ONLINE_CLEAVE_PROBE " + JsonUtility.ToJson(report));
        client.Disconnect("팔 검사 완료");
        Application.Quit(report.passed ? 0 : 1);
    }

    void OnDestroy()
    {
        Application.logMessageReceived -= Log;
        if (client != null)
            client.SnapshotReceived -= Snapshot;
    }
}
}
#endif
