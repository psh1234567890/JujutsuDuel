using System;
using UnityEngine;
using UnityEngine.InputSystem;

namespace JujutsuDuel.Prototype
{
    // Isolated review only: this component is not attached to a combat scene.
    [DefaultExecutionOrder(250)]
    public sealed class GojoFingerReview : MonoBehaviour
    {
        public enum PoseMode { Original, Fist, TwoFingers, Open }
        public Animator animator;
        public AnimationClip referenceIdle;
        public Camera leftCamera, rightCamera;
        public PoseMode mode;
        public bool backOfHand;
        [Range(0.10f, 0.35f)] public float closeupSize = 0.17f;
        public float transitionSeconds = 0.3f;
        public bool allowKeyboard = true;
        [Range(-90f, 90f)] public float orbitDegrees;
        // Lab-only extrapolation: stronger folding is not a production hand pose.
        public Vector3 closedFingerCurl = new Vector3(-1.8f, -1.4f, -1.1f);
        public float closedThumbCurl = -0.75f;

        private HumanPoseHandler handler;
        private HumanPose sourcePose, workingPose;
        private float[] currentMuscles;
        private Transform[] bones;
        private Vector3[] sourcePositions;
        private Quaternion[] sourceRotations;
        private Vector3 rootPosition;
        private Quaternion rootRotation;
        private Vector3 leftNormal, rightNormal, leftUp, rightUp;
        private bool initialized;
        public bool Ready => initialized;
        public int LastUpdatedFrame { get; private set; }
        public int FingerMuscleCount { get; private set; }

        private void OnEnable()
        {
            if (animator == null || referenceIdle == null || !animator.isHuman || !animator.avatar.isValid)
            {
                Debug.LogError("Finger review needs the existing valid Humanoid and Idle.", this);
                enabled = false;
                return;
            }
            animator.enabled = false;
            rootPosition = animator.transform.localPosition;
            rootRotation = animator.transform.localRotation;
            referenceIdle.SampleAnimation(animator.gameObject, 0.5f);
            animator.transform.SetLocalPositionAndRotation(rootPosition, rootRotation);
            // Inspection-only arm layout keeps the trousers from hiding the fingers.
            SpreadArm(HumanBodyBones.LeftUpperArm, HumanBodyBones.LeftLowerArm, HumanBodyBones.LeftHand, -animator.transform.right);
            SpreadArm(HumanBodyBones.RightUpperArm, HumanBodyBones.RightLowerArm, HumanBodyBones.RightHand, animator.transform.right);
            bones = animator.GetComponentsInChildren<Transform>();
            sourcePositions = new Vector3[bones.Length];
            sourceRotations = new Quaternion[bones.Length];
            for (int i = 0; i < bones.Length; i++)
            {
                sourcePositions[i] = bones[i].localPosition;
                sourceRotations[i] = bones[i].localRotation;
            }
            handler = new HumanPoseHandler(animator.avatar, animator.transform);
            handler.GetHumanPose(ref sourcePose);
            workingPose = new HumanPose { muscles = new float[HumanTrait.MuscleCount] };
            currentMuscles = (float[])sourcePose.muscles.Clone();
            FingerMuscleCount = 0;
            foreach (string name in HumanTrait.MuscleName)
                if (IsFingerMuscle(name)) FingerMuscleCount++;
            CameraBasis(true, out leftNormal, out leftUp);
            CameraBasis(false, out rightNormal, out rightUp);
            initialized = true;
        }

        private void Update()
        {
            if (!allowKeyboard || Keyboard.current == null) return;
            var keys = Keyboard.current;
            if (keys.digit1Key.wasPressedThisFrame) SetPose(PoseMode.Original);
            if (keys.digit2Key.wasPressedThisFrame) SetPose(PoseMode.Fist);
            if (keys.digit3Key.wasPressedThisFrame) SetPose(PoseMode.TwoFingers);
            if (keys.digit4Key.wasPressedThisFrame) SetPose(PoseMode.Open);
            if (keys.bKey.wasPressedThisFrame) backOfHand = !backOfHand;
        }

        private void SpreadArm(HumanBodyBones upperId, HumanBodyBones lowerId, HumanBodyBones handId, Vector3 direction)
        {
            Transform upper = animator.GetBoneTransform(upperId);
            Transform lower = animator.GetBoneTransform(lowerId);
            Transform hand = animator.GetBoneTransform(handId);
            upper.rotation = Quaternion.FromToRotation(lower.position - upper.position, direction) * upper.rotation;
            lower.rotation = Quaternion.FromToRotation(hand.position - lower.position, direction) * lower.rotation;
        }

        public void SetPose(PoseMode value, bool immediate = false)
        {
            mode = value;
            if (immediate && initialized)
            {
                for (int i = 0; i < currentMuscles.Length; i++) currentMuscles[i] = TargetMuscle(i);
                ApplyPose();
            }
        }

        private static bool IsFingerMuscle(string name)
        {
            return (name.StartsWith("Left ", StringComparison.Ordinal) || name.StartsWith("Right ", StringComparison.Ordinal))
                && (name.Contains("Thumb") || name.Contains("Index") || name.Contains("Middle") || name.Contains("Ring") || name.Contains("Little"));
        }

        private float TargetMuscle(int index)
        {
            string name = HumanTrait.MuscleName[index];
            if (mode == PoseMode.Original || !IsFingerMuscle(name)) return sourcePose.muscles[index];
            bool extended = mode == PoseMode.Open || (mode == PoseMode.TwoFingers && (name.Contains("Index") || name.Contains("Middle")));
            if (name.Contains("Spread")) return extended && mode == PoseMode.TwoFingers ? 0.15f : 0f;
            if (name.Contains("Thumb")) return mode == PoseMode.Open ? 0.35f : closedThumbCurl;
            if (extended) return 0.65f;
            if (name.Contains(" 1 ")) return closedFingerCurl.x;
            if (name.Contains(" 2 ")) return closedFingerCurl.y;
            return closedFingerCurl.z;
        }

        private void LateUpdate()
        {
            if (!initialized) return;
            float step = Time.deltaTime * 2f / Mathf.Max(0.01f, transitionSeconds);
            for (int i = 0; i < currentMuscles.Length; i++)
                currentMuscles[i] = Mathf.MoveTowards(currentMuscles[i], TargetMuscle(i), step);
            ApplyPose();
            PositionCamera(leftCamera, true, leftNormal, leftUp);
            PositionCamera(rightCamera, false, rightNormal, rightUp);
            LastUpdatedFrame = Time.frameCount;
        }

        private void ApplyPose()
        {
            if (mode == PoseMode.Original && AllAtSource())
            {
                RestoreSource();
                return;
            }
            workingPose.bodyPosition = sourcePose.bodyPosition;
            workingPose.bodyRotation = sourcePose.bodyRotation;
            Array.Copy(currentMuscles, workingPose.muscles, currentMuscles.Length);
            handler.SetHumanPose(ref workingPose);
            animator.transform.SetLocalPositionAndRotation(rootPosition, rootRotation);
        }

        private bool AllAtSource()
        {
            for (int i = 0; i < currentMuscles.Length; i++)
                if (Mathf.Abs(currentMuscles[i] - sourcePose.muscles[i]) > 0.001f) return false;
            return true;
        }

        private void RestoreSource()
        {
            if (bones == null) return;
            for (int i = 0; i < bones.Length; i++)
                if (bones[i] != null) bones[i].SetLocalPositionAndRotation(sourcePositions[i], sourceRotations[i]);
        }

        private void CameraBasis(bool left, out Vector3 normal, out Vector3 up)
        {
            Transform hand = animator.GetBoneTransform(left ? HumanBodyBones.LeftHand : HumanBodyBones.RightHand);
            Transform index = animator.GetBoneTransform(left ? HumanBodyBones.LeftIndexProximal : HumanBodyBones.RightIndexProximal);
            Transform little = animator.GetBoneTransform(left ? HumanBodyBones.LeftLittleProximal : HumanBodyBones.RightLittleProximal);
            Transform middle = animator.GetBoneTransform(left ? HumanBodyBones.LeftMiddleProximal : HumanBodyBones.RightMiddleProximal);
            up = ((index.position + little.position + middle.position) / 3f - hand.position).normalized;
            normal = Vector3.Cross(index.position - hand.position, little.position - hand.position).normalized * (left ? -1f : 1f);
        }

        private void PositionCamera(Camera camera, bool left, Vector3 normal, Vector3 up)
        {
            if (camera == null) return;
            Transform hand = animator.GetBoneTransform(left ? HumanBodyBones.LeftHand : HumanBodyBones.RightHand);
            Vector3 target = hand.position + up * 0.065f;
            Vector3 direction = normal * (backOfHand ? -1f : 1f);
            direction = Quaternion.AngleAxis(orbitDegrees, up) * direction;
            camera.transform.position = target + direction * 0.55f + up * 0.035f;
            camera.transform.rotation = Quaternion.LookRotation(target - camera.transform.position, up);
            camera.orthographicSize = closeupSize;
        }

        private void OnGUI()
        {
            float sx = Screen.width / 1200f, sy = Screen.height / 700f;
            GUI.matrix = Matrix4x4.Scale(new Vector3(sx, sy, 1f));
            GUI.Box(new Rect(0, 0, 1200, 82), "GOJO V1 / FINGER LAB - skin distortion unresolved; not production ready");
            string[] labels = { "1  Original fingers", "2  Fist", "3  Index + Middle", "4  Open hand" };
            for (int i = 0; i < labels.Length; i++)
            {
                GUI.color = mode == (PoseMode)i ? new Color(0.6f, 0.9f, 1f) : Color.white;
                if (GUI.Button(new Rect(22 + i * 234, 32, 220, 34), labels[i])) SetPose((PoseMode)i);
            }
            GUI.color = Color.white;
            if (GUI.Button(new Rect(960, 32, 218, 34), "B  Flip hand view")) backOfHand = !backOfHand;
            GUI.Label(new Rect(35, 90, 500, 28), "LEFT HAND");
            GUI.Label(new Rect(635, 90, 500, 28), "RIGHT HAND");
            GUI.Box(new Rect(0, 650, 1200, 50), "Check finger separation, thumb overlap and skin stretching.  Stop Play to exit.  Pose: " + mode);
        }

        private void OnDisable()
        {
            RestoreSource();
            handler?.Dispose();
            handler = null;
            initialized = false;
        }
    }
}
