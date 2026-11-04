using System;
using UnityEngine;
using UnityEngine.InputSystem;

namespace JujutsuDuel.Prototype
{
    // Isolated replacement-hand inspection. Never attached to the combat scenes.
    public sealed class GojoHandSurfaceReview : MonoBehaviour
    {
        public Animation player;
        public string[] poseClips;
        public Camera leftCamera, rightCamera;
        public Transform leftHand, rightHand, leftIndex, leftPinky, rightIndex, rightPinky;
        public int mode;
        public bool backOfHand, sideView;
        public bool allowKeyboard = true;
        public float transitionSeconds = 0.25f;
        public int LastUpdatedFrame { get; private set; }
        public bool Ready => player != null && poseClips != null && poseClips.Length == 4;

        private Vector3 leftNormal, rightNormal, leftUp, rightUp, leftCenter, rightCenter;

        private void OnEnable()
        {
            if (!Ready)
            {
                Debug.LogError("Hand surface review requires four imported review clips.", this);
                enabled = false;
                return;
            }
            CacheCamera(leftHand, leftIndex, leftPinky, out leftCenter, out leftUp, out leftNormal);
            CacheCamera(rightHand, rightIndex, rightPinky, out rightCenter, out rightUp, out rightNormal);
            foreach (AnimationState state in player) state.wrapMode = WrapMode.ClampForever;
            SetPose(mode, true);
        }

        public void SetPose(int value, bool immediate = false)
        {
            if (!Ready || value < 0 || value >= 4) throw new ArgumentOutOfRangeException(nameof(value));
            mode = value;
            if (immediate) player.Play(poseClips[mode]);
            else player.CrossFade(poseClips[mode], transitionSeconds);
        }

        private void Update()
        {
            if (!allowKeyboard || Keyboard.current == null) return;
            var keyboard = Keyboard.current;
            if (keyboard.digit1Key.wasPressedThisFrame) SetPose(0);
            if (keyboard.digit2Key.wasPressedThisFrame) SetPose(1);
            if (keyboard.digit3Key.wasPressedThisFrame) SetPose(2);
            if (keyboard.digit4Key.wasPressedThisFrame) SetPose(3);
            if (keyboard.bKey.wasPressedThisFrame) backOfHand = !backOfHand;
            if (keyboard.vKey.wasPressedThisFrame) sideView = !sideView;
        }

        private void LateUpdate()
        {
            ApplyCamera(leftCamera, leftCenter, leftUp, leftNormal);
            ApplyCamera(rightCamera, rightCenter, rightUp, rightNormal);
            LastUpdatedFrame = Time.frameCount;
        }

        private static void CacheCamera(Transform hand, Transform index, Transform pinky,
            out Vector3 center, out Vector3 up, out Vector3 normal)
        {
            up = ((index.position + pinky.position) * 0.5f - hand.position).normalized;
            normal = Vector3.Cross(index.position - hand.position, pinky.position - hand.position).normalized;
            center = hand.position + up * 0.10f;
        }

        private void ApplyCamera(Camera camera, Vector3 center, Vector3 up, Vector3 normal)
        {
            float angle = (backOfHand ? 180 : 0) + (sideView ? 90 : 0);
            Vector3 direction = Quaternion.AngleAxis(angle, up) * normal;
            camera.transform.SetPositionAndRotation(center + direction * 0.6f, Quaternion.LookRotation(-direction, up));
        }

        private void OnGUI()
        {
            GUI.Label(new Rect(20, 12, 1250, 25), "HAND SURFACE LAB | 1 Rest  2 Four-finger fist  3 Two fingers  4 Open | B Reverse | V Side");
            GUI.Label(new Rect(20, Screen.height - 40, 1300, 25), "Separate hand candidate only. Thumb pose, wrist/body attachment and skin texture are not finalized.");
        }
    }
}
