#if UNITY_EDITOR || DEVELOPMENT_BUILD
using System;
using System.IO;
using UnityEngine;
using UnityEngine.SceneManagement;

namespace JujutsuDuel.Online
{
internal sealed class OnlineAoProbe : MonoBehaviour
{
    [Serializable]
    sealed class Report
    {
        public bool completed, passed, twoPlayers, firstHit, cooldownRejected,
                    amplificationSeen, secondBlocked, castVisual, hitVisual;
        public int playerId, errors, aoRequests, sukunaHealth = 100, gojoEnergy;
        public uint firstCastTick, secondCastTick, maxAoSerial, maxAoHitSerial;
        public string failure;
    }

    const string Prefix = "--online-ao-probe=";
    readonly Report report = new Report();
    OnlineDuelClient client;
    string output;
    double started;
    uint cooldownAttemptTick;
    bool firstSent, cooldownSent, secondSent, defenseSent;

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
            new GameObject("Opt-in online Ao check").AddComponent<OnlineAoProbe>();
    }

    void Start()
    {
        client = FindAnyObjectByType<OnlineDuelClient>();
        foreach (string arg in Environment.GetCommandLineArgs())
            if (arg.StartsWith(Prefix, StringComparison.Ordinal))
                output = arg.Substring(Prefix.Length);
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
        if (client.PlayerId == 2 && client.RoundPhase == 1 && report.firstHit && !defenseSent)
        {
            defenseSent = true;
            return true;
        }
        return false;
    }

    bool Ao()
    {
        if (client.PlayerId != 1 || client.RoundPhase != 1 ||
            !client.HasActor(0) || !client.HasActor(1))
            return false;
        if (!firstSent && client.GetActor(1).X <= -1.95f && client.GetDefense(1) == 0)
        {
            firstSent = true;
            report.aoRequests++;
            return true;
        }
        if (!cooldownSent && report.firstCastTick > 0 && client.ServerTick >= report.firstCastTick + 20)
        {
            cooldownSent = true;
            cooldownAttemptTick = client.ServerTick;
            report.aoRequests++;
            return true;
        }
        if (!secondSent && report.cooldownRejected && client.GetDefense(1) == 2 &&
            client.ServerTick >= report.firstCastTick + 95)
        {
            secondSent = true;
            report.aoRequests++;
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
        var sukuna = client.GetActor(1);
        uint casts = client.GetAoSerial(0), hits = client.GetAoHitSerial(0);
        report.maxAoSerial = Math.Max(report.maxAoSerial, casts);
        report.maxAoHitSerial = Math.Max(report.maxAoHitSerial, hits);
        if (casts >= 1 && report.firstCastTick == 0)
            report.firstCastTick = tick;
        report.firstHit |= casts == 1 && hits == 1 && sukuna.Health == 70 &&
                           client.GetEnergy(0) == 965;
        report.amplificationSeen |= report.firstHit && client.GetDefense(1) == 2;
        if (client.PlayerId == 1 && cooldownAttemptTick > 0 &&
            tick >= cooldownAttemptTick + 12 && casts == 1 && client.GetEnergy(0) == 965)
            report.cooldownRejected = true;
        if (casts >= 2 && report.secondCastTick == 0)
            report.secondCastTick = tick;
        report.secondBlocked |= report.amplificationSeen && report.secondCastTick > 0 &&
            tick >= report.secondCastTick + 15 && casts == 2 && hits == 1 &&
            sukuna.Health == 70 && client.GetEnergy(0) == 930 &&
            client.GetDefense(1) == 2;
        report.sukunaHealth = sukuna.Health;
        report.gojoEnergy = client.GetEnergy(0);
        foreach (var visual in FindObjectsByType<OnlineCleaveVisual>(FindObjectsInactive.Exclude))
        {
            if (visual.name != "Online Cleave visual")
                continue;
            // Ao visuals are blue. Cleave (red) is never requested in this probe.
            report.castVisual |= !visual.IsHit;
            report.hitVisual |= visual.IsHit;
        }
    }

    void Update()
    {
        if (report.completed || client == null)
            return;
        // The defender exits after observing the blocked cast; the caster then checks the round end.
        bool ready = client.PlayerId == 1 ? report.secondBlocked && report.cooldownRejected && client.RoundPhase == 2 :
                                                report.secondBlocked && client.ServerTick >= report.secondCastTick + 30;
        if (ready || Time.realtimeSinceStartupAsDouble - started > 22)
        {
            if (!ready)
                report.failure = "Ao round timed out";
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
        report.passed = report.twoPlayers && report.firstHit && report.amplificationSeen &&
            report.secondBlocked && report.castVisual && report.hitVisual &&
            report.maxAoSerial == 2 && report.maxAoHitSerial == 1 &&
            report.sukunaHealth == 70 && report.gojoEnergy == 930 &&
            report.errors == 0 && (client.PlayerId != 1 ||
                report.cooldownRejected && report.aoRequests == 3) &&
            string.IsNullOrEmpty(report.failure);
        try
        {
            File.WriteAllText(output, JsonUtility.ToJson(report, true));
        }
        catch (Exception exception)
        {
            Debug.LogError("Online Ao report write failed: " + exception);
            report.passed = false;
        }
        Debug.Log("ONLINE_AO_PROBE " + JsonUtility.ToJson(report));
        client.Disconnect("Ao probe completed");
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
        }
    }
}
}
#endif
