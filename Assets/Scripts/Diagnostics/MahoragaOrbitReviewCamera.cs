using System;
using System.Collections;
using System.Collections.Generic;
using System.IO;
using UnityEngine;
using UnityEngine.InputSystem;

namespace JujutsuDuel.Diagnostics
{
    /// <summary>Review-scene camera only. Does not rotate or modify the character.</summary>
    [RequireComponent(typeof(Camera))]
    [DefaultExecutionOrder(250)]
    public sealed class MahoragaOrbitReviewCamera : MonoBehaviour
    {
        public enum View { Front, Back, Left, Right, Top, ThreeQuarter }
        public Transform focus;
        public Transform character;
        public float yaw = 20f;
        public float pitch = 10f;
        public float distance = 4.2f;
        public float minimumDistance = 0.65f;
        public float maximumDistance = 8f;
        public float verticalOffset = -0.35f;
        public Vector3 panOffset;
        public bool allowInput = true;
        public bool allowNumberViewShortcuts = true;
        public bool verificationCompleted;
        private Camera viewCamera;
        private bool verifying;
        private int verificationErrors;
        public Vector3 FocusPoint => focus.position + character.up * verticalOffset + panOffset;

        private void Awake() { viewCamera = GetComponent<Camera>(); }

        private void Update()
        {
            if (!allowInput || verifying || focus == null || character == null) return;
            var mouse = Mouse.current;
            if (mouse != null)
            {
                Vector2 delta = mouse.delta.ReadValue();
                if (mouse.leftButton.isPressed || mouse.rightButton.isPressed) OrbitPixels(delta);
                else if (mouse.middleButton.isPressed) PanPixels(delta);
                float scroll = mouse.scroll.ReadValue().y;
                if (Mathf.Abs(scroll) > 0.001f) ZoomSteps(scroll / 120f);
            }
            var keyboard = Keyboard.current;
            if (keyboard == null) return;
            if (allowNumberViewShortcuts)
            {
                if (keyboard.digit1Key.wasPressedThisFrame) SetView(View.Front);
                if (keyboard.digit2Key.wasPressedThisFrame) SetView(View.Back);
                if (keyboard.digit3Key.wasPressedThisFrame) SetView(View.Left);
                if (keyboard.digit4Key.wasPressedThisFrame) SetView(View.Right);
                if (keyboard.digit5Key.wasPressedThisFrame) SetView(View.Top);
            }
            if (keyboard.fKey.wasPressedThisFrame) ResetView();
            if (keyboard.hKey.wasPressedThisFrame)
            {
                verticalOffset = 0.18f;
                distance = 2f;
                panOffset = Vector3.zero;
            }
        }

        public void OrbitPixels(Vector2 delta)
        {
            yaw = Mathf.Repeat(yaw + delta.x * 0.2f, 360f);
            pitch = Mathf.Clamp(pitch - delta.y * 0.2f, -80f, 89.5f);
        }

        public void ZoomSteps(float steps)
        {
            distance = Mathf.Clamp(distance * Mathf.Exp(-Mathf.Clamp(steps, -100f, 100f) * 0.14f), minimumDistance, maximumDistance);
        }

        public void PanPixels(Vector2 delta)
        {
            var camera = GetViewCamera();
            float units = distance * Mathf.Tan(camera.fieldOfView * Mathf.Deg2Rad * 0.5f) * 2f / Mathf.Max(1, Screen.height);
            panOffset = Vector3.ClampMagnitude(panOffset - (transform.right * delta.x + transform.up * delta.y) * units, 3f);
        }

        public void SetView(View view)
        {
            pitch = view == View.Top ? 89.5f : 10f;
            yaw = view == View.Back ? 180f : view == View.Left ? 270f : view == View.Right ? 90f
                : view == View.ThreeQuarter ? 20f : 0f;
            panOffset = Vector3.zero;
        }

        public void ResetView()
        {
            verticalOffset = -0.35f;
            distance = 4.2f;
            SetView(View.ThreeQuarter);
        }

        public void ApplyNow()
        {
            if (focus == null || character == null) return;
            float elevation = pitch * Mathf.Deg2Rad;
            float heading = yaw * Mathf.Deg2Rad;
            Vector3 localOffset = new Vector3(Mathf.Sin(heading) * Mathf.Cos(elevation), Mathf.Sin(elevation),
                Mathf.Cos(heading) * Mathf.Cos(elevation)) * distance;
            Vector3 offset = character.TransformDirection(localOffset);
            // Pitch stops short of the pole, so keeping one up vector avoids a roll flip.
            transform.SetPositionAndRotation(FocusPoint + offset, Quaternion.LookRotation(-offset, character.up));
        }

        private void LateUpdate() { ApplyNow(); }
        private Camera GetViewCamera() { if (viewCamera == null) viewCamera = GetComponent<Camera>(); return viewCamera; }

        public void BeginVerification()
        {
            if (verifying || focus == null || character == null) throw new InvalidOperationException("Orbit review target missing or test already running.");
            verificationCompleted = false; verificationErrors = 0; verifying = true;
            Application.logMessageReceived += ObserveError;
            StartCoroutine(VerifyViews());
        }

        private void ObserveError(string text, string stack, LogType type)
        {
            if (type == LogType.Error || type == LogType.Exception || type == LogType.Assert) verificationErrors++;
        }

        private IEnumerator VerifyViews()
        {
            const string folder = "Logs/MahoragaOrbit-20261031";
            Directory.CreateDirectory(folder);
            int startFrame = Time.frameCount;
            yield return null;
            yield return new WaitForSecondsRealtime(0.1f);
            var rows = new List<object>();
            bool viewsPassed = true;
            foreach (View view in Enum.GetValues(typeof(View)))
            {
                ResetView(); SetView(view); ApplyNow();
                yield return new WaitForSecondsRealtime(0.08f);
                ApplyNow();
                Vector3 center = GetViewCamera().WorldToViewportPoint(FocusPoint);
                float range = Vector3.Distance(transform.position, FocusPoint);
                bool valid = Mathf.Abs(center.x - 0.5f) < 0.001f && Mathf.Abs(center.y - 0.5f) < 0.001f
                    && center.z > 0 && Mathf.Abs(range - distance) < 0.0001f;
                viewsPassed &= valid;
                Capture(Path.Combine(folder, "view-" + view.ToString().ToLowerInvariant() + ".png"));
                rows.Add(new { view = view.ToString(), valid, distance, yaw, pitch, viewportX = center.x, viewportY = center.y });
            }
            bool upperAngleContinuityPassed = true;
            foreach (float heading in new[] { 0f, 90f, 180f, 270f })
            {
                yaw = heading; pitch = 78f; ApplyNow();
                Quaternion before = transform.rotation;
                pitch = 79f; ApplyNow();
                upperAngleContinuityPassed &= Quaternion.Angle(before, transform.rotation) < 2f;
                pitch = 89.5f; ApplyNow();
                upperAngleContinuityPassed &= !float.IsNaN(transform.rotation.w);
            }
            ResetView();
            OrbitPixels(new Vector2(100f, -50f));
            bool orbitPassed = Mathf.Abs(yaw - 40f) < 0.001f && Mathf.Abs(pitch - 20f) < 0.001f;
            ZoomSteps(10000f);
            bool zoomPassed = Mathf.Abs(distance - minimumDistance) < 0.001f;
            ZoomSteps(-10000f);
            zoomPassed &= Mathf.Abs(distance - maximumDistance) < 0.001f;
            ApplyNow(); PanPixels(new Vector2(150f, 70f));
            bool panPassed = panOffset.sqrMagnitude > 0;
            ResetView(); ApplyNow();
            bool resetPassed = panOffset == Vector3.zero && Mathf.Abs(distance - 4.2f) < 0.001f;
            File.WriteAllText(Path.Combine(folder, "verification.json"), Newtonsoft.Json.JsonConvert.SerializeObject(new
            {
                passed = viewsPassed && orbitPassed && zoomPassed && panPassed && resetPassed && upperAngleContinuityPassed && verificationErrors == 0,
                viewsPassed, orbitPassed, zoomPassed, panPassed, resetPassed, upperAngleContinuityPassed, errors = verificationErrors,
                firstFrame = startFrame, lastFrame = Time.frameCount, views = rows,
                actualMouseGestureTested = false,
                note = "Camera command paths and real Play renders verified. Real user mouse/keyboard gestures require a user-side check."
            }, Newtonsoft.Json.Formatting.Indented));
            verifying = false; verificationCompleted = true;
            Application.logMessageReceived -= ObserveError;
        }

        private void Capture(string path)
        {
            var camera = GetViewCamera();
            var oldTarget = camera.targetTexture;
            var oldActive = RenderTexture.active;
            var rt = RenderTexture.GetTemporary(1200, 900, 24);
            var image = new Texture2D(1200, 900, TextureFormat.RGB24, false);
            try
            {
                camera.targetTexture = rt; camera.Render(); RenderTexture.active = rt;
                image.ReadPixels(new Rect(0, 0, 1200, 900), 0, 0); image.Apply();
                File.WriteAllBytes(path, image.EncodeToPNG());
            }
            finally
            {
                camera.targetTexture = oldTarget; RenderTexture.active = oldActive;
                RenderTexture.ReleaseTemporary(rt); Destroy(image);
            }
        }

        private void OnDestroy() { Application.logMessageReceived -= ObserveError; }
    }
}
