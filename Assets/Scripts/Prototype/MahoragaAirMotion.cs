using System;
using UnityEngine;

namespace JujutsuDuel.Prototype
{
    // Run after LAN interpolation and before the tail and wheel follow their anchors.
    [DefaultExecutionOrder(50)]
    internal sealed class MahoragaAirMotion : MonoBehaviour
    {
        private const float LandingSeconds = .38f;
        private const float LandingCompressionSeconds = .09f;

        private enum Bone
        {
            Hips, Spine, Neck, LeftUpLeg, LeftLeg, LeftFoot, RightUpLeg, RightLeg, RightFoot,
            LeftArm, LeftForeArm, LeftHand, RightArm, RightForeArm, RightHand
        }

        private Transform[] bones;
        private Quaternion[] originalRotations;
        private Vector3 originalHipsPosition, previousPosition, localVelocity;
        private float previousYaw, bank, flightWeight;
        private float landedAt = float.NegativeInfinity;
        private float appearedAt = float.NegativeInfinity;
        private bool flying, playingAction;
        private bool applied;

        internal void Bind(Animator animator)
        {
            var rig = animator.GetComponentsInChildren<Transform>(true);
            var names = Enum.GetNames(typeof(Bone));
            bones = new Transform[names.Length];
            originalRotations = new Quaternion[names.Length];
            for (int i = 0; i < names.Length; i++)
            {
                string name = "mixamorig:" + names[i];
                bones[i] = Array.Find(rig, bone => bone.name == name);
                if (bones[i] != null) continue;
                enabled = false;
                return;
            }
            previousPosition = transform.position;
            previousYaw = transform.eulerAngles.y;
        }

        internal void SetMotion(bool inFlight, bool action)
        {
            flying = inFlight;
            playingAction = action;
            if (inFlight) landedAt = float.NegativeInfinity;
            if (action || inFlight) appearedAt = float.NegativeInfinity;
        }

        internal void Appear() => appearedAt = Time.time;

        internal void Land()
        {
            landedAt = Time.time;
            flightWeight = 0f;
        }

        private void Update()
        {
            if (Time.deltaTime > 0f) RestorePose();
        }

        private void LateUpdate()
        {
            float dt = Time.deltaTime;
            if (dt <= 0f) return;

            Vector3 position = transform.position;
            float yaw = transform.eulerAngles.y;
            float blend = 1f - Mathf.Exp(-13f * dt);
            Vector3 velocity = transform.InverseTransformDirection((position - previousPosition) / dt);
            localVelocity = Vector3.Lerp(localVelocity, Vector3.ClampMagnitude(velocity, 36f), blend);
            float turn = Mathf.DeltaAngle(previousYaw, yaw) / dt;
            bank = Mathf.Lerp(bank, Mathf.Clamp(-turn * .029f - localVelocity.x * .95f, -19f, 19f), blend);
            previousPosition = position;
            previousYaw = yaw;

            flightWeight = Mathf.MoveTowards(flightWeight, flying ? 1f : 0f, dt * 12f);
            float landingTime = Time.time - landedAt;
            float compression = landingTime < LandingCompressionSeconds
                ? Mathf.SmoothStep(.32f, 1f, landingTime / LandingCompressionSeconds)
                : 1f - Mathf.SmoothStep(0f, 1f,
                    Mathf.InverseLerp(LandingCompressionSeconds, LandingSeconds, landingTime));
            float emerging = 1f - Mathf.SmoothStep(0f, 1f, (Time.time - appearedAt) / MahoragaCombat.AppearanceSeconds);
            if (flightWeight <= 0f && compression <= 0f && emerging <= 0f) return;

            originalHipsPosition = Joint(Bone.Hips).localPosition;
            for (int i = 0; i < bones.Length; i++) originalRotations[i] = bones[i].localRotation;
            applied = true;
            if (emerging > 0f) ApplyLanding(emerging);
            else if (compression > 0f) ApplyLanding(compression);
            else ApplyFlight(flightWeight);
        }

        private void ApplyFlight(float weight)
        {
            float speed = new Vector2(localVelocity.x, localVelocity.z).magnitude;
            float drive = Mathf.SmoothStep(0f, 1f, Mathf.InverseLerp(2f, 15f, speed));
            float rising = Mathf.Clamp01(localVelocity.y / 18f);
            float dropping = Mathf.Clamp01(-localVelocity.y / 12f);
            float breath = Mathf.Sin(Time.time * 5.6f) * (1f - .5f * drive);
            float hipLean = 35f * drive;
            float spineLean = Mathf.Lerp(4f + 4f * rising - 10f * dropping,
                39f - 20f * rising + 11f * dropping, drive);

            var hips = Joint(Bone.Hips);
            hips.position += transform.up * (.024f * breath * weight);
            Rotate(Bone.Hips, hipLean, bank * .52f, weight);
            Rotate(Bone.Spine, spineLean + breath * 1.7f, bank * .48f, weight);
            Rotate(Bone.Neck, -(hipLean + spineLean) * Mathf.Lerp(.45f, .42f, drive), -bank * .26f, weight);

            // The legs trail during a rush, with the right knee tucked higher.
            Rotate(Bone.LeftUpLeg, Mathf.Lerp(-13f - 9f * rising + 19f * dropping, 17f, drive), -2f, weight);
            Rotate(Bone.LeftLeg, Mathf.Lerp(25f + 10f * rising - 31f * dropping, 21f, drive) + breath * 2f, 0f, weight);
            Rotate(Bone.LeftFoot, Mathf.Lerp(-13f + 10f * dropping, -12f, drive), 0f, weight);
            Rotate(Bone.RightUpLeg, Mathf.Lerp(4f - 9f * rising + 9f * dropping, 28f, drive), 3f, weight);
            Rotate(Bone.RightLeg, Mathf.Lerp(16f + 7f * rising - 19f * dropping, 45f, drive) - breath * 2f, 0f, weight);
            Rotate(Bone.RightFoot, Mathf.Lerp(-8f + 8f * dropping, -16f, drive), 0f, weight);

            Rotate(Bone.LeftArm, -4f + 9f * dropping, -4f, weight);
            Rotate(Bone.RightArm, 6f + 5f * dropping, 5f, weight);
            Rotate(Bone.LeftForeArm, 5f, 0f, weight);
            Rotate(Bone.RightForeArm, 6f, 0f, weight);

            float spread = drive * weight;
            if (spread <= 0f) return;

            Quaternion armFrame = transform.rotation * Quaternion.AngleAxis(bank, Vector3.forward);
            // Keep the sword arm wider, with the other elbow folding farther back.
            ReachSideways(Bone.LeftArm, Bone.LeftForeArm, armFrame * new Vector3(-1f, -.20f, -.48f), spread);
            ReachSideways(Bone.LeftForeArm, Bone.LeftHand, armFrame * new Vector3(-.77f, -.38f, .27f), spread);
            ReachSideways(Bone.RightArm, Bone.RightForeArm, armFrame * new Vector3(1f, .04f, -.20f), spread);
            ReachSideways(Bone.RightForeArm, Bone.RightHand, armFrame * new Vector3(1f, -.15f, .32f), spread);
        }

        private void ApplyLanding(float weight)
        {
            Transform left = Joint(Bone.LeftFoot), right = Joint(Bone.RightFoot);
            Vector3 leftPosition = left.position, rightPosition = right.position;
            Quaternion leftRotation = left.rotation, rightRotation = right.rotation;
            if (playingAction) weight *= .65f;
            Joint(Bone.Hips).position -= (transform.up * .19f + transform.forward * .075f)
                * (weight * transform.lossyScale.y);
            if (!playingAction)
            {
                Rotate(Bone.Spine, 17f, 0f, weight);
                Rotate(Bone.Neck, -7f, 0f, weight);
                Rotate(Bone.LeftArm, -7f, -7f, weight);
                Rotate(Bone.RightArm, -5f, 7f, weight);
            }
            PlantFoot(Bone.LeftUpLeg, Bone.LeftLeg, left, leftPosition, leftRotation, -1f);
            PlantFoot(Bone.RightUpLeg, Bone.RightLeg, right, rightPosition, rightRotation, 1f);
        }

        private void PlantFoot(Bone thigh, Bone shin, Transform foot, Vector3 point, Quaternion rotation, float side)
        {
            Transform knee = Joint(shin);
            Vector3 hint = knee.position + transform.forward * .5f + transform.right * (side * .18f);
            GojoSpellHands.SolveArm(Joint(thigh), knee, foot, point, hint, .999f);
            foot.rotation = rotation;
        }

        private Transform Joint(Bone bone) => bones[(int)bone];

        private void ReachSideways(Bone bone, Bone end, Vector3 direction, float weight)
        {
            Transform joint = Joint(bone);
            Quaternion turn = Quaternion.FromToRotation(Joint(end).position - joint.position, direction);
            joint.rotation = Quaternion.Slerp(Quaternion.identity, turn, weight) * joint.rotation;
        }

        private void Rotate(Bone bone, float pitch, float roll, float weight)
        {
            Transform joint = Joint(bone);
            joint.rotation = Quaternion.AngleAxis(roll * weight, transform.forward)
                * Quaternion.AngleAxis(pitch * weight, transform.right) * joint.rotation;
        }

        private void RestorePose()
        {
            if (!applied) return;
            Joint(Bone.Hips).localPosition = originalHipsPosition;
            for (int i = 0; i < bones.Length; i++) bones[i].localRotation = originalRotations[i];
            applied = false;
        }

        private void OnDisable() => RestorePose();
    }
}
