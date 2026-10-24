using System;
using System.Collections;
using System.Collections.Generic;
using System.IO;
using UnityEngine;
using UnityEngine.Rendering;
using UnityEngine.Rendering.Universal;

namespace JujutsuDuel.Prototype
{
    // Only attached to GojoMotionReview, never the saved combat scenes.
    public sealed class GojoClipReview : MonoBehaviour
    {
        public Animator animator;
        public Camera previewCamera;
        public AnimationClip idle, walk, punch;
        private int errors;
        private bool previousBackground;
        private readonly List<PoseSample> poses = new List<PoseSample>();
        private string output;

        private IEnumerator Start()
        {
            output = Path.Combine(Directory.GetParent(Application.dataPath).FullName, "Logs", "GojoAnimation");
            Directory.CreateDirectory(output);
            previousBackground = Application.runInBackground;
            Application.runInBackground = true;
            Application.logMessageReceived += CountErrors;
            int began = Time.frameCount;
            Vector3 origin = animator.transform.position;
            yield return null;
            animator.Play("Idle", 0, 0);
            yield return new WaitForSeconds(0.5f);
            var before = animator.GetBoneTransform(HumanBodyBones.LeftHand).position;
            yield return new WaitForSeconds(0.7f);
            float idleMotion = Vector3.Distance(before, animator.GetBoneTransform(HumanBodyBones.LeftHand).position);
            SaveFrame("idle.png", 1024);
            animator.Play("Walk", 0, 0);
            yield return new WaitForSeconds(0.1f);
            float walkStart = animator.GetCurrentAnimatorStateInfo(0).normalizedTime;
            var kneeBefore = animator.GetBoneTransform(HumanBodyBones.LeftLowerLeg).position;
            yield return new WaitForSeconds(1.6f);
            float walkEnd = animator.GetCurrentAnimatorStateInfo(0).normalizedTime;
            float kneeMotion = Vector3.Distance(kneeBefore, animator.GetBoneTransform(HumanBodyBones.LeftLowerLeg).position);
            SaveFrame("walk.png", 1024);
            animator.Play("PunchCombo", 0, 0);
            yield return new WaitForSeconds(Mathf.Min(0.4f, punch.length));
            SaveFrame("punch-live.png", 1024);
            yield return new WaitForSeconds(Mathf.Max(0.1f, punch.length - 0.4f));
            var atlas = new Texture2D(1024, 1024, TextureFormat.RGB24, false);
            for (int index = 0; index < 16; index++)
            {
                float seconds = punch.length * index / 15f;
                animator.Play("PunchCombo", 0, Mathf.Min(0.9999f, seconds / punch.length));
                animator.Update(0);
                poses.Add(new PoseSample
                {
                    index = index,
                    seconds = seconds,
                    leftHand = animator.transform.InverseTransformPoint(animator.GetBoneTransform(HumanBodyBones.LeftHand).position),
                    rightHand = animator.transform.InverseTransformPoint(animator.GetBoneTransform(HumanBodyBones.RightHand).position)
                });
                var image = Render(256);
                atlas.SetPixels(index % 4 * 256, (3 - index / 4) * 256, 256, 256, image.GetPixels());
                Destroy(image);
            }
            atlas.Apply();
            File.WriteAllBytes(Path.Combine(output, "punch-poses.png"), atlas.EncodeToPNG());
            Destroy(atlas);
            animator.Play("Idle", 0, 0);
            var report = new ReviewReport
            {
                framesAdvanced = Time.frameCount - began,
                avatarValid = animator.avatar.isValid && animator.avatar.isHuman,
                idleMotionMeters = idleMotion,
                walkNormalizedAdvance = walkEnd - walkStart,
                kneeMotionMeters = kneeMotion,
                rootDriftMeters = Vector3.Distance(origin, animator.transform.position),
                errors = errors,
                poses = poses.ToArray(),
                passed = animator.avatar.isHuman && idleMotion > 0.00001f && walkEnd > walkStart && kneeMotion > 0.00001f && errors == 0
            };
            File.WriteAllText(Path.Combine(output, "clip-review.json"), JsonUtility.ToJson(report, true));
            Debug.Log("GOJO_CLIP_REVIEW_COMPLETE: " + report.passed);
        }

        private void CountErrors(string condition, string stack, LogType type)
        {
            if (type == LogType.Error || type == LogType.Assert || type == LogType.Exception)
            {
                errors++;
            }
        }

        private void OnDestroy()
        {
            Application.logMessageReceived -= CountErrors;
            Application.runInBackground = previousBackground;
        }

        private void SaveFrame(string name, int size)
        {
            var image = Render(size);
            File.WriteAllBytes(Path.Combine(output, name), image.EncodeToPNG());
            Destroy(image);
        }

        private Texture2D Render(int size)
        {
            var target = new RenderTexture(size, size, 24);
            var active = RenderTexture.active;
            var previousTarget = previewCamera.targetTexture;
            try
            {
                previewCamera.targetTexture = target;
                var request = new UniversalRenderPipeline.SingleCameraRequest { destination = target };
                if (!RenderPipeline.SupportsRenderRequest(previewCamera, request))
                {
                    throw new InvalidOperationException("The active render pipeline cannot capture this review camera.");
                }
                RenderPipeline.SubmitRenderRequest(previewCamera, request);
                RenderTexture.active = target;
                var image = new Texture2D(size, size, TextureFormat.RGB24, false);
                image.ReadPixels(new Rect(0, 0, size, size), 0, 0);
                image.Apply();
                return image;
            }
            finally
            {
                previewCamera.targetTexture = previousTarget;
                RenderTexture.active = active;
                target.Release();
                Destroy(target);
            }
        }

        [Serializable]
        private sealed class PoseSample
        {
            public int index;
            public float seconds;
            public Vector3 leftHand, rightHand;
        }

        [Serializable]
        private sealed class ReviewReport
        {
            public int framesAdvanced, errors;
            public bool avatarValid, passed;
            public float idleMotionMeters, walkNormalizedAdvance, kneeMotionMeters, rootDriftMeters;
            public PoseSample[] poses;
        }
    }
}
