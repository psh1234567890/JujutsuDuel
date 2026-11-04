using System;
using System.Collections;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using UnityEngine;
using UnityEngine.InputSystem;

namespace JujutsuDuel.Diagnostics
{
    /// <summary>Isolated six-clip viewer. No combat, cutting, pose correction or animation mixing.</summary>
    public sealed class MahoragaMotionReview : MonoBehaviour
    {
        public Animator animator;
        public MahoragaOrbitReviewCamera orbit;
        public SkinnedMeshRenderer body;
        public Transform blade;
        public Transform[] sampleBones;
        public string[] stateNames;
        public string[] labels;
        public AnimationClip[] clips;
        public bool runVerification;
        public int Selected { get; private set; } = 3;
        public bool VerificationCompleted { get; private set; }
        private bool verifying;
        private int errors;
        public string evidenceFolder = "Logs/MahoragaMotions-20261101";

        private void Start()
        {
            animator.applyRootMotion = false;
            animator.cullingMode = AnimatorCullingMode.AlwaysAnimate;
            Select(3);
        }

        private void Update()
        {
            if (runVerification && !verifying && !VerificationCompleted)
            {
                BeginVerification();
                return;
            }
            if (verifying || Keyboard.current == null) return;
            var keyboard = Keyboard.current;
            if (keyboard.digit1Key.wasPressedThisFrame) Select(0);
            else if (keyboard.digit2Key.wasPressedThisFrame) Select(1);
            else if (keyboard.digit3Key.wasPressedThisFrame) Select(2);
            else if (keyboard.digit4Key.wasPressedThisFrame) Select(3);
            else if (keyboard.digit5Key.wasPressedThisFrame) Select(4);
            else if (keyboard.digit6Key.wasPressedThisFrame) Select(5);
            else if (keyboard.spaceKey.wasPressedThisFrame) Select(Selected);
            if (keyboard.qKey.isPressed) orbit.OrbitPixels(new Vector2(-300f * Time.unscaledDeltaTime, 0f));
            if (keyboard.eKey.isPressed) orbit.OrbitPixels(new Vector2(300f * Time.unscaledDeltaTime, 0f));
        }

        public void Select(int index)
        {
            if (index < 0 || index >= clips.Length) throw new ArgumentOutOfRangeException(nameof(index));
            Selected = index;
            animator.speed = 1f;
            animator.Play(stateNames[index], 0, 0f);
            animator.Update(0f);
        }

        public void BeginVerification()
        {
            if (!Application.isPlaying || verifying) throw new InvalidOperationException("Start a fresh Play session first.");
            StartCoroutine(Verify());
        }

        private IEnumerator Verify()
        {
            verifying = true;
            VerificationCompleted = false;
            errors = 0;
            Application.logMessageReceived += Observe;
            string evidence = evidenceFolder;
            Directory.CreateDirectory(evidence);
            int startFrame = Time.frameCount;
            Vector3 originalBladePosition = blade.localPosition;
            Quaternion originalBladeRotation = blade.localRotation;
            Vector3 originalBladeScale = blade.localScale;
            float bladeError = 0f;
            var rows = new List<object>();
            bool allPassed = true;
            try
            {
                for (int i = 0; i < 6; i++)
                {
                    Select(i);
                    yield return null;
                    float firstNormalized = animator.GetCurrentAnimatorStateInfo(0).normalizedTime;
                    int firstFrame = Time.frameCount;
                    Vector3[] firstPoints = sampleBones.Select(b => transform.InverseTransformPoint(b.position)).ToArray();
                    float maxMove = 0, maxAngle = 0;
                    Quaternion[] firstRotations = sampleBones.Select(b => b.localRotation).ToArray();
                    float elapsed = 0;
                    float captureAt = clips[i].length * .45f;
                    bool captured = false;
                    while (elapsed < clips[i].length + .06f)
                    {
                        yield return null;
                        elapsed += Time.deltaTime;
                        for (int b = 0; b < sampleBones.Length; b++)
                        {
                            maxMove = Mathf.Max(maxMove, Vector3.Distance(firstPoints[b], transform.InverseTransformPoint(sampleBones[b].position)));
                            maxAngle = Mathf.Max(maxAngle, Quaternion.Angle(firstRotations[b], sampleBones[b].localRotation));
                        }
                        bladeError = Mathf.Max(bladeError, Vector3.Distance(originalBladePosition, blade.localPosition),
                            Quaternion.Angle(originalBladeRotation, blade.localRotation), Vector3.Distance(originalBladeScale, blade.localScale));
                        if (!captured && elapsed >= captureAt)
                        {
                            orbit.ApplyNow();
                            Capture(evidence + "/" + (i + 1).ToString("00") + "-" + stateNames[i] + ".png");
                            captured = true;
                        }
                    }
                    var final = animator.GetCurrentAnimatorStateInfo(0);
                    var active = animator.GetCurrentAnimatorClipInfo(0);
                    bool clipMatch = active.Length == 1 && active[0].clip == clips[i];
                    bool stateMatch = final.shortNameHash == Animator.StringToHash(stateNames[i]);
                    bool advances = Time.frameCount > firstFrame && final.normalizedTime > firstNormalized + .1f;
                    bool movement = i == 3 || maxMove > .001f || maxAngle > 1f;
                    bool passed = clipMatch && stateMatch && advances && movement;
                    allPassed &= passed;
                    rows.Add(new { number = i + 1, label = labels[i], clip = clips[i].name, clips[i].length,
                        firstFrame, finalFrame = Time.frameCount, firstNormalized, finalNormalized = final.normalizedTime,
                        clipMatch, stateMatch, movement, maxMove, maxAngle, passed });
                }
                bool finite = body.bounds.extents.x < 5f && body.bounds.extents.y < 5f && body.bounds.extents.z < 5f;
                allPassed &= errors == 0 && bladeError < .00001f && finite;
                File.WriteAllText(evidence + "/runtime-verification.json", Newtonsoft.Json.JsonConvert.SerializeObject(new {
                    passed = allPassed, framesAdvanced = Time.frameCount - startFrame, errors, bladeError,
                    rendererBoundsReasonable = finite, results = rows,
                    note = "Six intact Generic clips, normal speed, no pose correction or combat. Actual frame/state/bone progression checked. Visual naturalness and all-frame cloth intersections are not automatically approved."
                }, Newtonsoft.Json.Formatting.Indented));
            }
            finally
            {
                Application.logMessageReceived -= Observe;
                verifying = false;
                VerificationCompleted = true;
                Select(3);
            }
        }

        private void Observe(string text, string stack, LogType type)
        {
            if (type == LogType.Error || type == LogType.Exception || type == LogType.Assert) errors++;
        }

        private void Capture(string path)
        {
            var camera = orbit.GetComponent<Camera>();
            var oldTarget = camera.targetTexture;
            var oldActive = RenderTexture.active;
            var target = RenderTexture.GetTemporary(1000, 1000, 24);
            var image = new Texture2D(1000, 1000, TextureFormat.RGB24, false);
            try
            {
                camera.targetTexture = target;
                camera.Render();
                RenderTexture.active = target;
                image.ReadPixels(new Rect(0, 0, 1000, 1000), 0, 0);
                image.Apply();
                File.WriteAllBytes(path, image.EncodeToPNG());
            }
            finally
            {
                camera.targetTexture = oldTarget;
                RenderTexture.active = oldActive;
                RenderTexture.ReleaseTemporary(target);
                Destroy(image);
            }
        }
    }
}
