#if UNITY_EDITOR || DEVELOPMENT_BUILD
using System;
using System.IO;
using UnityEngine;
using UnityEngine.SceneManagement;

namespace JujutsuDuel.Online
{
// Explicit opt-in integration check. It supplies intent but never changes HP or positions.
internal sealed class OnlineCombatProbe : MonoBehaviour
{
    [Serializable]
    sealed class Report
    {
        public bool completed, passed, twoPlayers, punchSeen, damageSeen, resultSeen, restarted;
        public int playerId, errors, lowestP2Health = 100;
        public uint firstRound, restartedRound, maxPunchSerial;
        public byte winner;
        public string failure;
    }

    readonly Report report = new Report();
    OnlineDuelClient client;
    string output;
    double started, nextPunchAt;
    bool requestedRestart;

    [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.BeforeSceneLoad)]
    static void Install()
    {
        if (Array.Exists(Environment.GetCommandLineArgs(),
                         a => a.StartsWith("--online-combat-probe=", StringComparison.Ordinal)))
        {
            SceneManager.sceneLoaded -= Loaded;
            SceneManager.sceneLoaded += Loaded;
        }
    }

    static void Loaded(Scene scene, LoadSceneMode mode)
    {
        if (scene.path == OnlineDuelClient.ScenePath && FindAnyObjectByType<OnlineCombatProbe>() == null)
            new GameObject("Opt-in online combat check").AddComponent<OnlineCombatProbe>();
    }

    void Start()
    {
        client = FindAnyObjectByType<OnlineDuelClient>();
        foreach (var arg in Environment.GetCommandLineArgs())
            if (arg.StartsWith("--online-combat-probe=", StringComparison.Ordinal))
                output = arg.Substring(22);
        started = Time.realtimeSinceStartupAsDouble;
        client.ProbeIntent = Intent;
        client.ProbePunch = Punch;
        client.SnapshotReceived += Snapshot;
        Application.logMessageReceived += Log;
    }

    Vector3 Intent()
    {
        if (report.firstRound == 0 || client.RoundId != report.firstRound || client.RoundPhase != 1)
            return new Vector3(0, 0, client.PlayerId == 1 ? 90 : -90);
        if (client.PlayerId == 1 && client.HasActor(0) && client.GetActor(0).X < 2.2f)
            return new Vector3(1, 0, 90);
        return new Vector3(0, 0, client.PlayerId == 1 ? 90 : -90);
    }

    bool Punch()
    {
        if (client.PlayerId != 1 || report.firstRound == 0 || client.RoundId != report.firstRound ||
            client.RoundPhase != 1 || !client.HasActor(0) || client.GetActor(0).X < 2.1f ||
            Time.realtimeSinceStartupAsDouble < nextPunchAt)
            return false;
        nextPunchAt = Time.realtimeSinceStartupAsDouble + .5;
        return true;
    }

    void Snapshot(uint tick, OnlineActorState[] states)
    {
        report.playerId = client.PlayerId;
        report.twoPlayers |= client.HasActor(0) && client.HasActor(1);
        if (client.RoundId == report.firstRound && report.twoPlayers)
        {
            var p1 = client.GetActor(0);
            var p2 = client.GetActor(1);
            report.maxPunchSerial = Math.Max(report.maxPunchSerial, p1.PunchSerial);
            report.punchSeen |= p1.PunchSerial > 0;
            report.lowestP2Health = Math.Min(report.lowestP2Health, p2.Health);
            report.damageSeen |= p2.Health < 100 && p1.Health == 100;
        }
        if (report.firstRound != 0 && client.RoundId > report.firstRound && client.HasActor(0) && client.HasActor(1))
        {
            var p1 = client.GetActor(0);
            var p2 = client.GetActor(1);
            report.restarted |= p1.Health == 100 && p2.Health == 100 &&
                Mathf.Abs(p1.X + 4) < .01f && Mathf.Abs(p2.X - 4) < .01f;
            report.restartedRound = client.RoundId;
        }
    }

    void Update()
    {
        if (report.completed)
            return;
        if (Time.realtimeSinceStartupAsDouble - started > 25)
        {
            report.failure = "Combat round timed out";
            Finish();
            return;
        }
        if (report.firstRound == 0 && client.RoundPhase == 1 && client.RoundId > 0)
            report.firstRound = client.RoundId;
        if (client.RoundId == report.firstRound && client.RoundPhase == 2)
        {
            report.resultSeen = true;
            report.winner = client.Winner;
            report.lowestP2Health = Math.Min(report.lowestP2Health, client.GetActor(1).Health);
            report.damageSeen |= client.GetActor(1).Health < 100 && client.GetActor(0).Health == 100;
            if (!requestedRestart)
            {
                requestedRestart = true;
                client.RequestRestart();
            }
        }
        if (report.restarted)
            Finish();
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
        report.passed = report.twoPlayers && report.punchSeen && report.damageSeen && report.resultSeen &&
            report.winner == 1 && report.lowestP2Health == 0 && report.restarted &&
            report.restartedRound == report.firstRound + 1 && report.errors == 0 &&
            string.IsNullOrEmpty(report.failure);
        File.WriteAllText(output, JsonUtility.ToJson(report, true));
        Debug.Log("ONLINE_COMBAT_PROBE " + JsonUtility.ToJson(report));
        client.Disconnect("전투 검사 완료");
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
