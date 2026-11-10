using System;
using System.Collections.Generic;
using JujutsuDuel.Prototype;
using UnityEngine;

namespace JujutsuDuel.NgoPrototype
{
    // Owns the client's visual offset. It never moves the NetworkObject or its collider.
    internal sealed class DuelNgoMovementPrediction
    {
        private const double ReplaySeconds = .16;
        private const float ChaseLeadSeconds = .08f;
        private const double SnapshotTimeout = .25;
        private const double StepAckTimeout = .45;
        private const float CorrectionSpeed = 26f;
        private readonly Transform actor;
        private readonly Transform visual;
        private readonly CharacterController body;
        private readonly Vector3 visualRestPosition;
        private readonly float speed;
        private readonly bool gojo;
        private readonly Queue<InputFrame> frames = new Queue<InputFrame>(16);
        private readonly SentInput[] sent = new SentInput[32];
        private readonly RaycastHit[] obstacles = new RaycastHit[16];
        private InputFrame latestFrame;
        private Vector3 serverPosition;
        private double confirmedThrough;
        private double receivedAt = double.NegativeInfinity;
        private uint pendingStepSequence;
        private double pendingStepAt;
        private float pendingStepTarget;
        private float serverStepTarget = -1f;
        private bool wasPredicting;

        private readonly struct InputFrame
        {
            internal readonly Vector3 Intent;
            internal readonly float Vertical;
            internal readonly bool Chase;
            internal readonly double End;
            internal readonly float Duration;

            internal InputFrame(Vector3 intent, float vertical, bool chase, double end, float duration)
            {
                Intent = intent;
                Vertical = vertical;
                Chase = chase;
                End = end;
                Duration = duration;
            }
        }

        private struct SentInput
        {
            internal uint Sequence;
            internal double At;
        }

        internal Vector3 Position { get; private set; }

        internal DuelNgoMovementPrediction(Transform actor, Transform visual, CharacterController body, float speed, bool gojo)
        {
            this.actor = actor;
            this.visual = visual;
            this.body = body;
            this.speed = speed;
            this.gojo = gojo;
            visualRestPosition = visual.localPosition;
            Position = actor.position;
        }

        internal void RecordFrame(Vector3 intent, float vertical, bool chase, double now, float duration)
        {
            if (vertical < 0f) pendingStepSequence = 0;
            latestFrame = new InputFrame(intent, vertical, chase, now, Mathf.Min(duration, .05f));
            while (frames.TryPeek(out var frame) && frame.End <= now - ReplaySeconds) frames.Dequeue();
            if (latestFrame.Duration > 0f) frames.Enqueue(latestFrame);
        }

        internal void RecordSent(uint sequence, double now)
        {
            sent[(int)(sequence % (uint)sent.Length)] = new SentInput { Sequence = sequence, At = now };
        }

        internal void PredictStep(uint sequence, double now)
        {
            pendingStepSequence = sequence;
            pendingStepAt = now;
            pendingStepTarget = Mathf.Min(Position.y + PlayerMotor.AirStepHeight, PlayerMotor.AirCeiling);
        }

        internal void Acknowledge(uint sequence, Vector3 position, float appliedSeconds, bool allowed,
            uint processedStep, float stepTarget, double now)
        {
            if (pendingStepSequence != 0 && processedStep != 0 &&
                unchecked((int)(processedStep - pendingStepSequence)) >= 0)
                pendingStepSequence = 0;
            serverStepTarget = stepTarget;
            var sample = sent[(int)(sequence % (uint)sent.Length)];
            if (!allowed || sequence == 0 || sample.Sequence != sequence)
            {
                receivedAt = double.NegativeInfinity;
                return;
            }
            serverPosition = position;
            // Replay only the part of the input timeline the host has yet to apply.
            confirmedThrough = sample.At + appliedSeconds;
            receivedAt = now;
        }

        internal void Present(bool enabled, double now, Vector3? aoTarget)
        {
            Vector3 root = actor.position;
            if (!enabled || !body.enabled || now - receivedAt > SnapshotTimeout ||
                (serverPosition - root).sqrMagnitude > 4f)
            {
                Reset();
                return;
            }

            double start = Math.Max(now - ReplaySeconds, confirmedThrough);
            bool pendingStep = pendingStepSequence != 0 && now - pendingStepAt <= StepAckTimeout;
            bool predictHeight = gojo || pendingStep || serverStepTarget >= 0f;
            bool replayedChase = false;
            Vector3 target = serverPosition;
            foreach (InputFrame frame in frames)
            {
                if (frame.End <= start) continue;
                predictHeight |= frame.Vertical != 0f;
                target = Advance(target, frame, start, pendingStep, aoTarget, ref replayedChase);
            }
            // Keep new input responsive while easing corrections from the host.
            Vector3 continued = wasPredicting ? Position : target;
            if (wasPredicting && latestFrame.End == now)
                continued = Advance(continued, latestFrame, now - latestFrame.Duration, pendingStep, aoTarget, ref replayedChase);
            if (!predictHeight) target.y = continued.y = root.y;
            Vector3 corrected = Vector3.Lerp(continued, target, 1f - Mathf.Exp(-CorrectionSpeed * Time.unscaledDeltaTime));
            Vector3 delta = corrected - root;
            delta.y = Mathf.Clamp(corrected.y, 0f, PlayerMotor.AirCeiling) - root.y;
            Vector3 offset;
            if (replayedChase)
            {
                // Chase is faster than walking, so lead the replica by a shorter interval.
                offset = Vector3.ClampMagnitude(delta, PlayerMotor.BlueTravelSpeed * ChaseLeadSeconds);
            }
            else
            {
                float verticalLimit = PlayerMotor.VerticalSpeed * (float)ReplaySeconds;
                offset = Vector3.ClampMagnitude(new Vector3(delta.x, 0f, delta.z), speed * (float)ReplaySeconds);
                offset.y = Mathf.Clamp(delta.y, -verticalLimit, verticalLimit);
            }
            // Resolve wall clearance before height, so touching a wall does not block an ascent.
            float verticalOffset = offset.y;
            offset.y = 0f;
            offset = ClampToColliders(offset, Vector3.zero);
            offset += ClampToColliders(Vector3.up * verticalOffset, offset);
            Position = root + offset;
            visual.localPosition = visualRestPosition + visual.parent.InverseTransformVector(offset);
            wasPredicting = true;
        }

        private Vector3 Advance(Vector3 position, InputFrame frame, double since, bool pendingStep,
            Vector3? aoTarget, ref bool replayedChase)
        {
            float duration = Mathf.Clamp((float)(frame.End - since), 0f, frame.Duration);
            if (frame.Chase && aoTarget is Vector3 target &&
                PlayerMotor.BlueChaseDisplacement(position, target, duration) is Vector3 chase)
            {
                replayedChase = true;
                return position + chase;
            }
            position += frame.Intent * (speed * duration);
            if (frame.Vertical != 0f)
            {
                position.y = Mathf.Clamp(position.y + frame.Vertical * PlayerMotor.VerticalSpeed * duration,
                    0f, PlayerMotor.AirCeiling);
            }
            else if (pendingStep)
            {
                // An earlier, confirmed step can still be rising when a new input arrives.
                float pendingDuration = Mathf.Clamp((float)(frame.End - pendingStepAt), 0f, duration);
                position.y = AdvanceStep(position.y, serverStepTarget, duration - pendingDuration);
                position.y = AdvanceStep(position.y, pendingStepTarget, pendingDuration);
            }
            else position.y = AdvanceStep(position.y, serverStepTarget, duration);
            return position;
        }

        private static float AdvanceStep(float height, float target, float duration) =>
            height + Mathf.Clamp(target - height, 0f, PlayerMotor.VerticalSpeed * duration);

        internal void Reset()
        {
            if (visual != null) visual.localPosition = visualRestPosition;
            Position = actor.position;
            wasPredicting = false;
        }

        private Vector3 ClampToColliders(Vector3 offset, Vector3 fromOffset)
        {
            float distance = offset.magnitude;
            if (distance <= .001f) return Vector3.zero;

            Vector3 scale = actor.lossyScale;
            float bodyRadius = body.radius * Mathf.Max(Mathf.Abs(scale.x), Mathf.Abs(scale.z));
            float radius = Mathf.Max(.01f, bodyRadius - body.skinWidth);
            float segment = Mathf.Max(0f, body.height * Mathf.Abs(scale.y) * .5f - bodyRadius);
            Vector3 center = actor.TransformPoint(body.center) + fromOffset;
            Vector3 up = Vector3.up * segment;
            Vector3 direction = offset / distance;
            int count = Physics.CapsuleCastNonAlloc(center - up, center + up, radius, direction,
                obstacles, distance, Physics.DefaultRaycastLayers, QueryTriggerInteraction.Ignore);
            if (count == obstacles.Length) return Vector3.zero;
            for (int i = 0; i < count; i++)
            {
                RaycastHit hit = obstacles[i];
                if (hit.collider.transform.IsChildOf(actor)) continue;
                distance = Mathf.Min(distance, Mathf.Max(0f, hit.distance - .02f));
            }
            return direction * distance;
        }
    }
}
