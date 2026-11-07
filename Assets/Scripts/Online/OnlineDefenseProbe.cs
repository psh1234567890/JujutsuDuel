#if UNITY_EDITOR || DEVELOPMENT_BUILD
using System;
using System.IO;
using UnityEngine;
using UnityEngine.SceneManagement;

namespace JujutsuDuel.Online
{
// Opt-in server integration check; commands follow the same input path as live controls.
internal sealed class OnlineDefenseProbe : MonoBehaviour
{
    [Serializable]
    sealed class Report
    {
        public bool completed, passed, twoPlayers, infinitySeen, blocked, amplificationSeen, bypassed;
        public int playerId, errors, gojoHealth = 100, gojoEnergy, sukunaEnergy;
        public uint firstPunchTick, maxPunchSerial;
        public string failure;
    }

    const string Prefix = "--online-defense-probe=";
    readonly Report report = new Report();
    OnlineDuelClient client;
    string output;
    double started;
    bool gojoToggleSent, sukunaToggleSent, firstPunchSent, secondPunchSent;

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
        if (scene.path == OnlineDuelClient.ScenePath && FindAnyObjectByType<OnlineDefenseProbe>() == null)
            new GameObject("Opt-in online defense check").AddComponent<OnlineDefenseProbe>();
    }

    void Start()
    {
        client = FindAnyObjectByType<OnlineDuelClient>();
        foreach (string arg in Environment.GetCommandLineArgs())
            if (arg.StartsWith(Prefix, StringComparison.Ordinal))
                output = arg.Substring(Prefix.Length);
        started = Time.realtimeSinceStartupAsDouble;
        client.ProbeIntent = Intent;
        client.ProbePunch = Punch;
        client.ProbeDefense = Defense;
        client.SnapshotReceived += Snapshot;
        Application.logMessageReceived += Log;
    }

    Vector3 Intent()
    {
        if (client.PlayerId == 2 && client.RoundPhase == 1 && client.HasActor(1) &&
            client.GetActor(1).X > -2.38f)
            return new Vector3(-1, 0, -90);
        return new Vector3(0, 0, client.PlayerId == 1 ? 90 : -90);
    }

    bool Defense()
    {
        if (client.RoundPhase != 1 || !client.HasActor(0) || !client.HasActor(1))
            return false;
        if (client.PlayerId == 1 && !gojoToggleSent)
        {
            gojoToggleSent = true;
            return true;
        }
        if (client.PlayerId == 2 && report.blocked && !sukunaToggleSent)
        {
            sukunaToggleSent = true;
            return true;
        }
        return false;
    }

    bool Punch()
    {
        if (client.PlayerId != 2 || client.RoundPhase != 1 || !client.HasActor(0) || !client.HasActor(1))
            return false;
        var gojo = client.GetActor(0);
        var sukuna = client.GetActor(1);
        if (client.GetDefense(0) == 1 && sukuna.X <= -2.38f && !firstPunchSent)
        {
            firstPunchSent = true;
            return true;
        }
        if (report.blocked && client.GetDefense(1) == 2 && sukuna.PunchSerial == 1 &&
            client.ServerTick >= report.firstPunchTick + 30 && !secondPunchSent)
        {
            secondPunchSent = true;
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
        var sukuna = client.GetActor(1);
        report.infinitySeen |= client.GetDefense(0) == 1 && client.GetEnergy(0) == 990;
        report.amplificationSeen |= client.GetDefense(1) == 2 && client.GetEnergy(1) < 1000;
        report.maxPunchSerial = Math.Max(report.maxPunchSerial, sukuna.PunchSerial);
        if (sukuna.PunchSerial >= 1 && report.firstPunchTick == 0)
            report.firstPunchTick = tick;
        if (report.firstPunchTick > 0 && tick >= report.firstPunchTick + 12 &&
            sukuna.PunchSerial == 1 && gojo.Health == 100)
            report.blocked = true;
        report.bypassed |= report.blocked && sukuna.PunchSerial >= 2 && gojo.Health == 80;
        report.gojoHealth = gojo.Health;
        report.gojoEnergy = client.GetEnergy(0);
        report.sukunaEnergy = client.GetEnergy(1);
    }

    void Update()
    {
        if (report.completed)
            return;
        if (report.bypassed || Time.realtimeSinceStartupAsDouble - started > 20)
        {
            if (!report.bypassed)
                report.failure = "Defense round timed out";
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
        report.passed = report.twoPlayers && report.infinitySeen && report.blocked &&
            report.amplificationSeen && report.bypassed && report.errors == 0 &&
            string.IsNullOrEmpty(report.failure);
        File.WriteAllText(output, JsonUtility.ToJson(report, true));
        Debug.Log("ONLINE_DEFENSE_PROBE " + JsonUtility.ToJson(report));
        client.Disconnect("방어 검사 완료");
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
