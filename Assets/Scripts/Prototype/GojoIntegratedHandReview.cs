using UnityEngine;
using UnityEngine.Animations;
using UnityEngine.Playables;
using UnityEngine.InputSystem;
using System;
using System.Linq;

namespace JujutsuDuel.Prototype
{
    // Separate character/retarget review only; no gameplay or input bindings changed.
    public sealed class GojoIntegratedHandReview : MonoBehaviour
    {
        public Animator animator;
        public AnimationClip[] clips;
        public AnimationClip fist;
        public bool useCandidateFist = true;
        [Serializable]
        public struct FingerRotation { public string name; public Quaternion rotation; }
        public FingerRotation[] fistRotations;
        public Camera leftDetail, rightDetail;
        [Range(0.1f, 2f)] public float playbackSpeed = 0.75f;
        public int mode;
        public int LastUpdatedFrame { get; private set; }
        public float SourceTime { get; private set; }
        private PlayableGraph graph;
        private AnimationClipPlayable playable;
        private AnimationPlayableOutput output;
        private Transform[] fingerBones;

        private void OnEnable()
        {
            if (!Application.isPlaying) return;
            if (animator == null || animator.avatar == null || !animator.avatar.isValid || !animator.avatar.isHuman)
            {
                Debug.LogError("Integrated hand candidate requires its own valid Humanoid Avatar.", this);
                enabled = false;
                return;
            }
            animator.applyRootMotion = false;
            animator.cullingMode = AnimatorCullingMode.AlwaysAnimate;
            graph = PlayableGraph.Create("Separate integrated-hand existing-clip review");
            graph.SetTimeUpdateMode(DirectorUpdateMode.Manual);
            output = AnimationPlayableOutput.Create(graph, "Existing Humanoid clips", animator);
            var bones = animator.GetComponentsInChildren<Transform>();
            fingerBones = fistRotations.Select(p => bones.Single(t => t.name == p.name)).ToArray();
            graph.Play();
            SetMode(mode);
        }

        public void SetMode(int value)
        {
            if (!graph.IsValid() || value < 0 || value >= clips.Length) return;
            if (playable.IsValid()) graph.DestroyPlayable(playable);
            mode = value;
            playable = AnimationClipPlayable.Create(graph, clips[value]);
            playable.SetApplyFootIK(false);
            output.SetSourcePlayable(playable);
            SourceTime = 0;
            graph.Evaluate(0);
        }

        public void SetFistEnabled(bool value)
        {
            useCandidateFist = value;
            if (!graph.IsValid()) return;
            graph.Evaluate(0);
            ApplyFingers();
        }

        private void ApplyFingers()
        {
            if (!useCandidateFist || mode < 2 || fingerBones == null) return;
            for (int i = 0; i < fingerBones.Length; i++) fingerBones[i].localRotation = fistRotations[i].rotation;
        }

        private void Update()
        {
            if (Keyboard.current == null) return;
            if (Keyboard.current.digit1Key.wasPressedThisFrame) SetMode(0);
            if (Keyboard.current.digit2Key.wasPressedThisFrame) SetMode(1);
            if (Keyboard.current.digit3Key.wasPressedThisFrame) SetMode(2);
            if (Keyboard.current.digit4Key.wasPressedThisFrame) SetMode(3);
        }

        private void LateUpdate()
        {
            if (!graph.IsValid()) return;
            SourceTime = (SourceTime + Time.deltaTime * playbackSpeed) % clips[mode].length;
            playable.SetTime(SourceTime);
            graph.Evaluate(0);
            ApplyFingers();
            Detail(leftDetail, HumanBodyBones.LeftHand, HumanBodyBones.LeftIndexProximal, HumanBodyBones.LeftLittleProximal);
            Detail(rightDetail, HumanBodyBones.RightHand, HumanBodyBones.RightIndexProximal, HumanBodyBones.RightLittleProximal);
            LastUpdatedFrame = Time.frameCount;
        }

        private void Detail(Camera camera, HumanBodyBones wrist, HumanBodyBones index, HumanBodyBones pinky)
        {
            if (camera == null) return;
            var h = animator.GetBoneTransform(wrist);
            var i = animator.GetBoneTransform(index);
            var p = animator.GetBoneTransform(pinky);
            if (h == null || i == null || p == null) return;
            Vector3 up = ((i.position + p.position) * 0.5f - h.position).normalized;
            Vector3 normal = Vector3.Cross(i.position - h.position, p.position - h.position).normalized;
            if (wrist == HumanBodyBones.RightHand) normal = -normal;
            Vector3 center = h.position + up * 0.05f;
            camera.transform.SetPositionAndRotation(center + normal * 0.65f, Quaternion.LookRotation(-normal, up));
        }

        private void OnDisable()
        {
            if (graph.IsValid()) graph.Destroy();
        }

        private void OnGUI()
        {
            GUI.Label(new Rect(16, 12, 1300, 25), "CONNECTED HAND CANDIDATE | 1 Idle  2 Walk  3 Left jab  4 Right straight | Existing clips, separate Avatar");
            GUI.Label(new Rect(16, Screen.height - 35, 1300, 25), "Separate visual test. Original combat scenes and source model remain unchanged.");
        }
    }
}
