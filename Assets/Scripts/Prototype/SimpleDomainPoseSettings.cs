using System;
using UnityEngine;

namespace JujutsuDuel.Prototype
{
    [Serializable]
    public sealed class SimpleDomainPoseSettings
    {
        public const string ResourceName = "GojoSimpleDomainPose";

        // Keep the field names and degrees compatible with the Three.js editor's JSON.
        [Serializable] public struct RootAngles { public float yaw; }
        [Serializable] public struct SpineAngles { public float lean, side, twist; }
        [Serializable] public struct HeadAngles { public float pitch, side, yaw; }
        [Serializable] public struct LimbAngles { public float flex, abd, twist; }
        [Serializable] public struct HingeAngle { public float bend; }
        [Serializable] public struct AnkleAngles { public float pitch, yaw; }

        public RootAngles root = new RootAngles { yaw = 45f };
        public SpineAngles spine = new SpineAngles { lean = 19f, twist = 25f };
        public HeadAngles head = new HeadAngles { pitch = 6f, side = -16f, yaw = -57f };
        public LimbAngles armL = new LimbAngles { flex = 76f, abd = 35f, twist = -100f };
        public HingeAngle elbowL = new HingeAngle { bend = 110f };
        public LimbAngles armR = new LimbAngles { flex = 43f, abd = 9f, twist = -20f };
        public HingeAngle elbowR = new HingeAngle { bend = 117f };
        public LimbAngles hipL = new LimbAngles { flex = 72f, abd = -7f };
        public HingeAngle kneeL = new HingeAngle { bend = 146f };
        public AnkleAngles ankleL = new AnkleAngles { pitch = -40f, yaw = 20f };
        public LimbAngles hipR = new LimbAngles { flex = 57f, abd = 41f, twist = 9f };
        public HingeAngle kneeR = new HingeAngle { bend = 132f };
        public AnkleAngles ankleR = new AnkleAngles { pitch = -5f, yaw = 46f };

        public bool levelFeet = true;
        public bool claspHands = true;
        [Range(-.2f, .2f)] public float hipsHeightOffset;
        [Range(-.15f, .15f)] public float handForwardOffset;
        [Range(-.15f, .15f)] public float handHeightOffset;
        [Range(.08f, .30f)] public float wristGap = .159f;

        public void CopySide(bool fromLeft)
        {
            if (fromLeft)
            {
                armR = armL;
                elbowR = elbowL;
                hipR = hipL;
                kneeR = kneeL;
                ankleR = ankleL;
            }
            else
            {
                armL = armR;
                elbowL = elbowR;
                hipL = hipR;
                kneeL = kneeR;
                ankleL = ankleR;
            }
        }

        public static bool TryRead(string json, out SimpleDomainPoseSettings pose)
        {
            pose = null;
            if (string.IsNullOrWhiteSpace(json) || json.Length > 32_768 || !json.Contains("\"root\"")
                || !json.Contains("\"spine\"") || !json.Contains("\"hipL\"") || !json.Contains("\"hipR\""))
                return false;

            var parsed = new SimpleDomainPoseSettings();
            try { JsonUtility.FromJsonOverwrite(json, parsed); }
            catch (ArgumentException) { return false; }
            parsed.Clamp();
            pose = parsed;
            return true;
        }

        public static SimpleDomainPoseSettings LoadSaved(SimpleDomainPoseSettings fallback = null)
        {
            TextAsset saved = Resources.Load<TextAsset>(ResourceName);
            return saved != null && TryRead(saved.text, out var pose) ? pose :
                fallback ?? new SimpleDomainPoseSettings();
        }

        private void Clamp()
        {
            root.yaw = Limit(root.yaw, -180, 180);
            spine.lean = Limit(spine.lean, -30, 80);
            spine.side = Limit(spine.side, -40, 40);
            spine.twist = Limit(spine.twist, -70, 70);
            head.pitch = Limit(head.pitch, -50, 60);
            head.side = Limit(head.side, -40, 40);
            head.yaw = Limit(head.yaw, -80, 80);
            ClampLimb(ref armL, false);
            ClampLimb(ref armR, false);
            ClampLimb(ref hipL, true);
            ClampLimb(ref hipR, true);
            elbowL.bend = Limit(elbowL.bend, 0, 150);
            elbowR.bend = Limit(elbowR.bend, 0, 150);
            kneeL.bend = Limit(kneeL.bend, 0, 150);
            kneeR.bend = Limit(kneeR.bend, 0, 150);
            ClampAnkle(ref ankleL);
            ClampAnkle(ref ankleR);
            hipsHeightOffset = Limit(hipsHeightOffset, -.2f, .2f);
            handForwardOffset = Limit(handForwardOffset, -.15f, .15f);
            handHeightOffset = Limit(handHeightOffset, -.15f, .15f);
            wristGap = Limit(wristGap, .08f, .30f);
        }

        private static void ClampLimb(ref LimbAngles limb, bool hip)
        {
            limb.flex = Limit(limb.flex, hip ? -40 : -60, hip ? 140 : 180);
            limb.abd = Limit(limb.abd, hip ? -40 : -60, hip ? 90 : 170);
            limb.twist = Limit(limb.twist, hip ? -70 : -100, hip ? 70 : 100);
        }

        private static void ClampAnkle(ref AnkleAngles ankle)
        {
            ankle.pitch = Limit(ankle.pitch, -40, 50);
            ankle.yaw = Limit(ankle.yaw, -70, 70);
        }

        private static float Limit(float value, float min, float max) =>
            float.IsNaN(value) ? Mathf.Clamp(0f, min, max) : Mathf.Clamp(value, min, max);
    }
}
