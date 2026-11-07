using System;
using System.Collections.Generic;
using UnityEngine;

namespace JujutsuDuel.Online
{
// The network states remain authoritative. This class only chooses where to draw them.
internal sealed class OnlinePresentation
{
    const double InterpolationSeconds = .1;
    const int MaxSamples = 16;

    struct Sample
    {
        internal double ReceivedAt;
        internal OnlineActorState State;
    }

    readonly List<Sample>[] history = { new List<Sample>(), new List<Sample>() };
    OnlineActorState predicted;
    bool hasPrediction;

    internal bool InterpolationEnabled { get; set; } = true;
    internal bool PredictionEnabled { get; set; } = true;
    internal float LastCorrectionMeters { get; private set; }
    internal int InterpolatedFrames { get; private set; }
    internal int PredictedFrames { get; private set; }

    internal void Reset()
    {
        foreach (var samples in history)
            samples.Clear();
        hasPrediction = false;
        LastCorrectionMeters = 0;
        InterpolatedFrames = PredictedFrames = 0;
    }

    internal void Predict(MoveInput input)
    {
        if (hasPrediction)
            predicted = OnlineRules.Move(predicted, input);
    }

    internal void Reconcile(OnlineActorState authoritative, List<MoveInput> unacknowledged)
    {
        OnlineActorState replayed = authoritative;
        foreach (var input in unacknowledged)
            replayed = OnlineRules.Move(replayed, input);
        LastCorrectionMeters = hasPrediction
            ? Vector3.Distance(new Vector3(predicted.X, predicted.Y, predicted.Z),
                               new Vector3(replayed.X, replayed.Y, replayed.Z))
            : 0;
        predicted = replayed;
        hasPrediction = true;
    }

    internal void AddRemote(OnlineActorState state, double receivedAt)
    {
        var samples = history[state.Id - 1];
        samples.Add(new Sample { ReceivedAt = receivedAt, State = state });
        if (samples.Count > MaxSamples)
            samples.RemoveAt(0);
    }

    internal void Remove(int index) => history[index].Clear();

    internal void Render(byte ownId, OnlineActorState[] states, bool[] present,
                         Transform gojo, Transform sukuna, double now)
    {
        for (int index = 0; index < 2; ++index)
        {
            if (!present[index])
                continue;
            OnlineActorState display = states[index];
            if (index + 1 == ownId && PredictionEnabled && hasPrediction)
            {
                display = predicted;
                ++PredictedFrames;
            }
            else if (index + 1 != ownId && InterpolationEnabled)
                display = Interpolate(index, now - InterpolationSeconds, display);
            var root = index == 0 ? gojo : sukuna;
            root.SetPositionAndRotation(new Vector3(display.X, display.Y, display.Z),
                                        Quaternion.Euler(0, display.Yaw, 0));
        }
    }

    OnlineActorState Interpolate(int index, double targetTime, OnlineActorState latest)
    {
        var samples = history[index];
        if (samples.Count == 0)
            return latest;
        while (samples.Count > 2 && samples[1].ReceivedAt < targetTime)
            samples.RemoveAt(0);
        if (samples.Count == 1 || targetTime <= samples[0].ReceivedAt)
            return samples[0].State;
        for (int i = 1; i < samples.Count; ++i)
        {
            if (targetTime > samples[i].ReceivedAt)
                continue;
            var before = samples[i - 1];
            var after = samples[i];
            float t = (float)Math.Clamp((targetTime - before.ReceivedAt) /
                                        Math.Max(.000001, after.ReceivedAt - before.ReceivedAt), 0, 1);
            latest.X = Mathf.Lerp(before.State.X, after.State.X, t);
            latest.Y = Mathf.Lerp(before.State.Y, after.State.Y, t);
            latest.Z = Mathf.Lerp(before.State.Z, after.State.Z, t);
            latest.Yaw = Mathf.LerpAngle(before.State.Yaw, after.State.Yaw, t);
            ++InterpolatedFrames;
            return latest;
        }
        return samples[samples.Count - 1].State; // Never extrapolate a missing snapshot.
    }
}
}
