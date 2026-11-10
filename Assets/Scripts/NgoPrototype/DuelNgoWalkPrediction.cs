using System;
using System.Collections.Generic;
using UnityEngine;

namespace JujutsuDuel.NgoPrototype
{
    // Owns the client's visual offset. It never moves the NetworkObject or its collider.
    internal sealed class DuelNgoWalkPrediction
    {
        private const double ReplaySeconds = .16;
        private const double SnapshotTimeout = .25;
        private const float CorrectionSpeed = 26f;
        private readonly Transform actor;
        private readonly Transform visual;
        private readonly CharacterController body;
        private readonly Vector3 visualRestPosition;
        private readonly float speed;
        private readonly Queue<InputFrame> frames = new Queue<InputFrame>(16);
        private readonly SentInput[] sent = new SentInput[32];
        private readonly RaycastHit[] obstacles = new RaycastHit[16];
        private Vector3 latestIntent;
        private Vector3 serverPosition;
        private double confirmedThrough;
        private double receivedAt = double.NegativeInfinity;
        private double lastFrameAt = double.NegativeInfinity;
        private float step;
        private bool wasPredicting;

        private readonly struct InputFrame
        {
            internal readonly Vector3 Intent;
            internal readonly double End;
            internal readonly float Duration;

            internal InputFrame(Vector3 intent, double end, float duration)
            {
                Intent = intent;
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

        internal DuelNgoWalkPrediction(Transform actor, Transform visual, CharacterController body, float speed)
        {
            this.actor = actor;
            this.visual = visual;
            this.body = body;
            this.speed = speed;
            visualRestPosition = visual.localPosition;
            Position = actor.position;
        }

        internal void RecordFrame(Vector3 intent, double now, float duration)
        {
            latestIntent = intent;
            lastFrameAt = now;
            step = Mathf.Min(duration, .05f);
            while (frames.TryPeek(out var frame) && frame.End <= now - ReplaySeconds) frames.Dequeue();
            if (step > 0f) frames.Enqueue(new InputFrame(intent, now, step));
        }

        internal void RecordSent(uint sequence, double now)
        {
            sent[(int)(sequence % (uint)sent.Length)] = new SentInput { Sequence = sequence, At = now };
        }

        internal void Acknowledge(uint sequence, Vector3 position, float appliedSeconds, bool walking, double now)
        {
            var sample = sent[(int)(sequence % (uint)sent.Length)];
            if (!walking || sequence == 0 || sample.Sequence != sequence)
            {
                receivedAt = double.NegativeInfinity;
                return;
            }
            serverPosition = position;
            // Replay only the part of the input timeline the host has yet to apply.
            confirmedThrough = sample.At + appliedSeconds;
            receivedAt = now;
        }

        internal void Present(bool enabled, double now)
        {
            Vector3 root = actor.position;
            if (!enabled || !body.enabled || now - receivedAt > SnapshotTimeout || root.y > .12f ||
                (serverPosition - root).sqrMagnitude > 4f)
            {
                Reset();
                return;
            }

            double start = Math.Max(now - ReplaySeconds, confirmedThrough);
            Vector3 replay = Vector3.zero;
            foreach (InputFrame frame in frames)
            {
                float remaining = Mathf.Clamp((float)(frame.End - start), 0f, frame.Duration);
                replay += frame.Intent * remaining;
            }
            Vector3 target = serverPosition + replay * speed;
            target.y = root.y;
            // Keep new input responsive while easing corrections from the host.
            Vector3 movement = lastFrameAt == now ? latestIntent * (speed * step) : Vector3.zero;
            Vector3 continued = wasPredicting ? Position + movement : target;
            continued.y = root.y;
            Vector3 corrected = Vector3.Lerp(continued, target, 1f - Mathf.Exp(-CorrectionSpeed * Time.unscaledDeltaTime));
            Vector3 offset = Vector3.ClampMagnitude(corrected - root, speed * (float)ReplaySeconds);
            offset = ClampToColliders(offset);
            Position = root + offset;
            visual.localPosition = visualRestPosition + visual.parent.InverseTransformVector(offset);
            wasPredicting = true;
        }

        internal void Reset()
        {
            if (visual != null) visual.localPosition = visualRestPosition;
            Position = actor.position;
            wasPredicting = false;
        }

        private Vector3 ClampToColliders(Vector3 offset)
        {
            float distance = offset.magnitude;
            if (distance <= .001f) return Vector3.zero;

            Vector3 scale = actor.lossyScale;
            float bodyRadius = body.radius * Mathf.Max(Mathf.Abs(scale.x), Mathf.Abs(scale.z));
            float radius = Mathf.Max(.01f, bodyRadius - body.skinWidth);
            float segment = Mathf.Max(0f, body.height * Mathf.Abs(scale.y) * .5f - bodyRadius);
            Vector3 center = actor.TransformPoint(body.center);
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
