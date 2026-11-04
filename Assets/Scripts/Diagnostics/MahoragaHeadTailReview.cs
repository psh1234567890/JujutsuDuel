using System;
using System.IO;
using System.Linq;
using UnityEngine;

namespace JujutsuDuel.Diagnostics
{
    [DefaultExecutionOrder(200)]
    public sealed class MahoragaHeadTailReview : MonoBehaviour
    {
        public Animator animator;
        public MahoragaHeadTailMotion motion;
        public Transform blade;
        public Camera reviewCamera;
        public Camera[] extraReviewCameras = new Camera[0];
        public Transform mountedWheel;
        public bool followExtraCameras;
        private MahoragaWheelLevelFollow wheelLevelFollow;
        public bool completed;
        private bool verifying;
        private float started, normalized, firstTip, minTip, maxTip;
        private int firstFrame, observations, errors, captures;
        private Vector3 bladePosition, bladeScale;
        private Quaternion bladeRotation, rootRotation;
        private float bladeError, rootError;
        private Vector3 wheelPosition, wheelScale, initialWheelWorld;
        private Quaternion wheelRotation;
        private float wheelPositionError, wheelRotationError, wheelScaleError, wheelWorldTravel;
        public string evidenceFolder = "Logs/MahoragaHeadTail-20261031";

        public void BeginVerification()
        {
            if (motion == null || motion.tail.Length != 6 || blade == null || reviewCamera == null)
                throw new InvalidOperationException("Head-tail review references missing.");
            var weighted = motion.GetComponentsInChildren<SkinnedMeshRenderer>().SelectMany(r => r.bones).ToArray();
            if (motion.tail.Any(b => b == null || !weighted.Contains(b)))
                throw new InvalidOperationException("A tail bone is not bound to the rendered skin.");
            bladePosition = blade.localPosition; bladeRotation = blade.localRotation; bladeScale = blade.localScale;
            rootRotation = motion.BaseRotation(0);
            if (mountedWheel != null)
            {
                wheelLevelFollow = mountedWheel.GetComponent<MahoragaWheelLevelFollow>();
                if (mountedWheel.parent != motion.head) throw new InvalidOperationException("Wheel mount is not a direct head child.");
                wheelPosition = mountedWheel.localPosition; wheelRotation = mountedWheel.localRotation;
                wheelScale = mountedWheel.localScale; initialWheelWorld = mountedWheel.position;
                wheelPositionError = wheelRotationError = wheelScaleError = wheelWorldTravel = 0;
            }
            firstTip = motion.head.InverseTransformPoint(motion.tail[5].position).z;
            minTip = maxTip = firstTip;
            firstFrame = Time.frameCount;
            normalized = animator.GetCurrentAnimatorStateInfo(0).normalizedTime;
            started = Time.realtimeSinceStartup;
            completed = false; verifying = true;
            observations = errors = captures = 0;
            bladeError = rootError = 0;
            Application.logMessageReceived += OnLog;
        }

        private void OnLog(string text, string stack, LogType type)
        {
            if (type == LogType.Error || type == LogType.Assert || type == LogType.Exception) errors++;
        }

        private void LateUpdate()
        {
            if (!verifying) return;
            observations++;
            float elapsed = Time.realtimeSinceStartup - started;
            bladeError = Mathf.Max(bladeError, Vector3.Distance(blade.localPosition, bladePosition),
                Quaternion.Angle(blade.localRotation, bladeRotation), Vector3.Distance(blade.localScale, bladeScale));
            rootError = Mathf.Max(rootError, Quaternion.Angle(motion.tail[0].localRotation, rootRotation));
            if (mountedWheel != null)
            {
                wheelPositionError = Mathf.Max(wheelPositionError, wheelLevelFollow == null
                    ? Vector3.Distance(mountedWheel.localPosition, wheelPosition)
                    : Vector3.Distance(mountedWheel.position, wheelLevelFollow.ExpectedPosition));
                wheelRotationError = Mathf.Max(wheelRotationError, wheelLevelFollow == null
                    ? Quaternion.Angle(mountedWheel.localRotation, wheelRotation)
                    : Quaternion.Angle(mountedWheel.rotation, wheelLevelFollow.ExpectedRotation));
                wheelScaleError = Mathf.Max(wheelScaleError, Vector3.Distance(mountedWheel.localScale, wheelScale));
                wheelWorldTravel = Mathf.Max(wheelWorldTravel, Vector3.Distance(mountedWheel.position, initialWheelWorld));
            }
            float tip = motion.head.InverseTransformPoint(motion.tail[5].position).z;
            minTip = Mathf.Min(minTip, tip); maxTip = Mathf.Max(maxTip, tip);
            if (captures < 16 && elapsed >= 1f + captures * 0.125f)
            {
                if (followExtraCameras)
                {
                    Vector3 target = motion.head.position + motion.transform.up * 0.27f;
                    for (int i = 0; i < extraReviewCameras.Length; i++)
                    {
                        if (extraReviewCameras[i] == null) continue;
                        Vector3 offset = i == 0 ? new Vector3(0.85f, 0.8f, 3f)
                            : i == 1 ? new Vector3(3f, 0.6f, 0.15f) : new Vector3(0, 3f, 0);
                        extraReviewCameras[i].transform.position = target + motion.transform.TransformDirection(offset);
                        extraReviewCameras[i].transform.LookAt(target, i == 2 ? motion.transform.forward : motion.transform.up);
                    }
                }
                Capture(Path.Combine(evidenceFolder, "unity-tail-" + captures.ToString("00") + ".png"));
                if (captures == 0 || captures == 8)
                    for (int i = 0; i < extraReviewCameras.Length; i++)
                        if (extraReviewCameras[i] != null)
                            Capture(Path.Combine(evidenceFolder, "unity-extra-" + i + "-" + captures.ToString("00") + ".png"), extraReviewCameras[i]);
                captures++;
            }
            if (elapsed < 12f) return;
            float advance = animator.GetCurrentAnimatorStateInfo(0).normalizedTime - normalized;
            bool passed = Time.frameCount - firstFrame > 60 && observations > 60 && advance > 0.5f
                && motion.MaxAppliedAngle > 0.5f && motion.MaxAppliedAngle < 8f
                && maxTip - minTip > 0.01f && rootError < 0.05f && bladeError < 0.0001f && errors == 0;
            bool wheelAttachmentPassed = mountedWheel == null || (mountedWheel.parent == motion.head
                && wheelPositionError < 0.0001f && wheelRotationError < 0.05f && wheelScaleError < 0.0001f && wheelWorldTravel > 0.001f);
            passed &= wheelAttachmentPassed;
            File.WriteAllText(Path.Combine(evidenceFolder, "unity-runtime.json"), Newtonsoft.Json.JsonConvert.SerializeObject(new
            {
                passed, observations, firstFrame, lastFrame = Time.frameCount, normalizedTimeAdvance = advance,
                elapsedSeconds = elapsed, maxSecondaryAngle = motion.MaxAppliedAngle, rootError, bladeError,
                tipLocalRange = maxTip - minTip, errors, captures, tailSkinBindings = 6,
                wheelTested = mountedWheel != null, wheelAttachmentPassed, wheelPositionError, wheelRotationError,
                wheelScaleError, wheelWorldTravel,
                wheelConstraint = wheelLevelFollow == null ? "rigid head child" : "horizontal above head",
                note = "Isolated walking and secondary-motion review only; no collision-aware physics or combat integration."
            }, Newtonsoft.Json.Formatting.Indented));
            verifying = false; completed = true;
            Application.logMessageReceived -= OnLog;
            Debug.Log("MAHORAGA_HEAD_TAIL_RUNTIME: " + passed);
        }

        private void Capture(string path, Camera camera = null)
        {
            if (camera == null) camera = reviewCamera;
            Directory.CreateDirectory(evidenceFolder);
            var oldTarget = camera.targetTexture;
            var oldActive = RenderTexture.active;
            var rt = RenderTexture.GetTemporary(1100, 850, 24);
            var image = new Texture2D(1100, 850, TextureFormat.RGB24, false);
            try
            {
                camera.targetTexture = rt;
                camera.Render();
                RenderTexture.active = rt;
                image.ReadPixels(new Rect(0, 0, 1100, 850), 0, 0);
                image.Apply();
                File.WriteAllBytes(path, image.EncodeToPNG());
            }
            finally
            {
                camera.targetTexture = oldTarget;
                RenderTexture.active = oldActive;
                RenderTexture.ReleaseTemporary(rt);
                Destroy(image);
            }
        }

        private void OnDestroy() { Application.logMessageReceived -= OnLog; }
    }
}
