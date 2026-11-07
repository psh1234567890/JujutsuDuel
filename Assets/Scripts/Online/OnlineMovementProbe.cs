#if UNITY_EDITOR || DEVELOPMENT_BUILD
using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using UnityEngine;
using UnityEngine.SceneManagement;
namespace JujutsuDuel.Online
{
// One short, explicit opt-in play check, not an experiment/benchmark runner.
internal sealed class OnlineMovementProbe : MonoBehaviour
{
    [Serializable]
    sealed class Record
    {
        public bool completed, passed, connected, twoPlayers, charactersVisible, released, reversed, boundary, peerRemoved;
        public bool airVerified, airReached, airHover, airFell, airLanded;
        public int playerId, snapshots, errors;
        public int latencyMs, maxPending, interpolatedFrames, predictedFrames;
        public bool interpolation, prediction, latencyVerified;
        public float maxRuleError, rttMs, maxOwnDisplayGap, maxRemoteDisplayGap, maxCorrectionMeters;
        public float maxY;
        public string failure;
    }
    OnlineDuelClient client;
    Record record = new Record();
    readonly Dictionary<uint, OnlineActorState> expected = new Dictionary<uint, OnlineActorState>();
    OnlineActorState predicted;
    bool seeded, captured;
    bool verifyLatency;
    bool verifyAir, sentStep;
    uint startTick;
    double started;
    float previousAxis;
    string output, capture;
    float Elapsed => startTick == 0 ? 0 : (client.ServerTick - startTick) / (float)OnlineRules.TickRate;
    [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.BeforeSceneLoad)]
    static void Install()
    {
        if (Array.Exists(Environment.GetCommandLineArgs(),
                         a => a.StartsWith("--online-probe=", StringComparison.Ordinal)))
        {
            SceneManager.sceneLoaded -= Loaded;
            SceneManager.sceneLoaded += Loaded;
        }
    }
    static void Loaded(Scene scene, LoadSceneMode mode)
    {
        if (scene.path == OnlineDuelClient.ScenePath && FindAnyObjectByType<OnlineMovementProbe>() == null)
            new GameObject("Opt-in online movement check").AddComponent<OnlineMovementProbe>();
    }
    void Start()
    {
        client = FindAnyObjectByType<OnlineDuelClient>();
        started = Time.realtimeSinceStartupAsDouble;
        foreach (var arg in Environment.GetCommandLineArgs())
        {
            if (arg.StartsWith("--online-probe=", StringComparison.Ordinal))
                output = arg.Substring(15);
            if (arg.StartsWith("--online-capture=", StringComparison.Ordinal))
                capture = arg.Substring(17);
            if (arg == "--online-verify-latency")
                verifyLatency = true;
            if (arg == "--online-verify-air")
                verifyAir = true;
        }
        client.ProbeIntent = Intent;
        if (verifyAir)
            client.ProbeAirFlags = AirFlags;
        client.InputGenerated += Generated;
        client.SnapshotReceived += Snapshot;
        Application.logMessageReceived += Log;
    }
    void Log(string message, string stack, LogType type)
    {
        if (type == LogType.Error || type == LogType.Exception || type == LogType.Assert)
        {
            record.errors++;
            record.failure = message;
        }
    }
    void Generated(MoveInput input)
    {
        if (!seeded)
        {
            seeded = true;
            predicted = new OnlineActorState { Id = client.PlayerId, X = client.PlayerId == 1 ? -4 : 4,
                                               Yaw = client.PlayerId == 1 ? 90 : -90 };
        }
        predicted = OnlineRules.Move(predicted, input);
        expected[input.Sequence] = predicted;
    }
    Vector3 Intent()
    {
        if (startTick == 0)
            return new Vector3(0, 0, client.PlayerId == 1 ? 90 : -90);
        float t = Elapsed, axis = t < 1.5f ? 1 : t < 2.5f ? 0 : t < 3.5f ? -1 : 1;
        if (client.PlayerId == 1)
            return new Vector3(axis, t >= 3.5f && t < 4.5f ? 1 : 0, t < 2.5f ? 90 : -90);
        return new Vector3(t >= 3.5f && t < 4.5f ? -1 : 0, -axis, t < 2.5f ? -180 : 0);
    }
    byte AirFlags()
    {
        if (startTick == 0)
            return 0;
        float t = Elapsed;
        if (client.PlayerId == 1)
            return t >= 4.5f && t < 5.6f ? MoveInput.Ascend :
                   t >= 6.6f && t < 8f ? MoveInput.Descend : (byte)0;
        if (!sentStep && t >= 4.5f)
        {
            sentStep = true;
            return MoveInput.Step;
        }
        return 0;
    }
    void Snapshot(uint tick, OnlineActorState[] states)
    {
        record.connected = true;
        record.playerId = client.PlayerId;
        record.snapshots++;
        if (client.HasActor(0) && client.HasActor(1))
        {
            record.twoPlayers = true;
            record.charactersVisible |= new[] { client.gojo, client.sukuna }.All(root =>
                root.GetComponentsInChildren<SkinnedMeshRenderer>().Any(r => r.enabled && !r.forceRenderingOff)
                && root.GetComponentsInChildren<JujutsuDuel.Prototype.GojoMotionPresenter>().Any(m => m.GraphReady));
            if (startTick == 0)
                startTick = tick;
        }
        foreach (var actor in states)
            if (actor.Id == client.PlayerId)
            {
                if (actor.LastInput != 0 && expected.TryGetValue(actor.LastInput, out var e))
                {
                    float error = Mathf.Max(Mathf.Abs(actor.X - e.X), Mathf.Abs(actor.Y - e.Y),
                                            Mathf.Abs(actor.Z - e.Z), Mathf.Abs(OnlineRules.Wrap(actor.Yaw - e.Yaw)));
                    record.maxRuleError = Mathf.Max(record.maxRuleError, error);
                }
                float t = Elapsed, axis = client.PlayerId == 1 ? actor.X : -actor.Z;
                if (t > 1.9f && t < 2.4f && Mathf.Abs(actor.Vx) < .001f && Mathf.Abs(actor.Vz) < .001f)
                    record.released = true;
                if (t > 2.9f && t < 3.4f && axis < previousAxis - .01f)
                    record.reversed = true;
                if (Mathf.Abs(actor.X) >= OnlineRules.Limit - .001f || Mathf.Abs(actor.Z) >= OnlineRules.Limit - .001f)
                    record.boundary = true;
                if (verifyAir)
                {
                    record.maxY = Mathf.Max(record.maxY, actor.Y);
                    record.airReached |= client.PlayerId == 1 ? actor.Y >= OnlineRules.AirCeiling - .1f
                                                              : actor.Y >= OnlineRules.AirStepHeight - .1f;
                    record.airHover |= client.PlayerId == 1 && t > 5.8f && t < 6.5f &&
                                       actor.Y >= OnlineRules.AirCeiling - .1f && Mathf.Abs(actor.Vy) < .01f;
                    // Sukuna's 1.2 s air step begins near t=4.5; falling can finish by t=6.05.
                    record.airFell |= client.PlayerId == 2 && t > 5.65f && t < 7.5f &&
                                      actor.Y > .1f && actor.Y < record.maxY - .1f && actor.Vy < 0;
                    record.airLanded |= t > 8f && actor.Y < .01f;
                }
                previousAxis = axis;
            }
        if (client.PlayerId == 1 && Elapsed > 18.2f && !client.HasActor(1))
            record.peerRemoved = true;
    }
    void Update()
    {
        if (record.completed)
            return;
        if (client.IsConnected && client.HasActor(0) && client.HasActor(1))
        {
            int own = client.PlayerId - 1, remote = 1 - own;
            var ownRoot = own == 0 ? client.gojo : client.sukuna;
            var remoteRoot = remote == 0 ? client.gojo : client.sukuna;
            var ownState = client.GetActor(own);
            var remoteState = client.GetActor(remote);
            record.maxOwnDisplayGap = Mathf.Max(record.maxOwnDisplayGap,
                Vector2.Distance(new Vector2(ownRoot.position.x, ownRoot.position.z),
                                 new Vector2(ownState.X, ownState.Z)));
            record.maxRemoteDisplayGap = Mathf.Max(record.maxRemoteDisplayGap,
                Vector2.Distance(new Vector2(remoteRoot.position.x, remoteRoot.position.z),
                                 new Vector2(remoteState.X, remoteState.Z)));
            record.maxCorrectionMeters = Mathf.Max(record.maxCorrectionMeters, client.LastCorrectionMeters);
            record.maxPending = Mathf.Max(record.maxPending, client.PendingInputs);
        }
        double wall = Time.realtimeSinceStartupAsDouble - started;
        if (!captured && Elapsed > 16 && capture != null)
        {
            captured = true;
            ScreenCapture.CaptureScreenshot(capture);
        }
        if (wall > 45)
        {
            record.failure = "Connection/movement check timed out";
            Finish();
            return;
        }
        if (startTick == 0)
            return;
        if ((client.PlayerId == 2 && Elapsed >= 18) || (client.PlayerId == 1 && Elapsed >= 20))
            Finish();
    }
    void Finish()
    {
        record.completed = true;
        record.rttMs = client.RttMs;
        record.latencyMs = client.ArtificialLatencyMs;
        record.interpolation = client.InterpolationEnabled;
        record.prediction = client.PredictionEnabled;
        record.interpolatedFrames = client.InterpolatedFrames;
        record.predictedFrames = client.PredictedFrames;
        record.latencyVerified = !verifyLatency ||
            (record.latencyMs == 200 && record.maxPending < 120 &&
             (record.prediction ? record.maxOwnDisplayGap > .1f && record.predictedFrames > 100
                                : record.maxOwnDisplayGap < .001f && record.predictedFrames == 0) &&
             (record.interpolation ? record.maxRemoteDisplayGap > .03f && record.interpolatedFrames > 100
                                   : record.maxRemoteDisplayGap < .001f && record.interpolatedFrames == 0));
        record.airVerified = !verifyAir ||
            (record.airReached && record.airLanded &&
             (record.playerId == 1 ? record.airHover : record.airFell));
        record.passed = record.connected && record.twoPlayers && record.charactersVisible && record.snapshots > 100 && record.released &&
                        record.reversed && record.boundary && record.maxRuleError < .005f && record.errors == 0 &&
                        (record.playerId == 2 || record.peerRemoved) && record.latencyVerified && record.airVerified &&
                        string.IsNullOrEmpty(record.failure);
        File.WriteAllText(output, JsonUtility.ToJson(record, true));
        Debug.Log("ONLINE_PROBE " + JsonUtility.ToJson(record));
        client.Disconnect("검사 완료");
        Application.Quit(record.passed ? 0 : 1);
    }
    void OnDestroy()
    {
        Application.logMessageReceived -= Log;
    }
}
}
#endif
