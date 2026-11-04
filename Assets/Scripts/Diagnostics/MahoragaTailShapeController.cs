using System;
using System.Collections.Generic;
using UnityEngine;

namespace JujutsuDuel.Diagnostics
{
    [ExecuteAlways]
    [DisallowMultipleComponent]
    public sealed class MahoragaTailShapeController : MonoBehaviour
    {
        public SkinnedMeshRenderer body;
        public Mesh baselineMesh;
        public Transform character;
        public Vector3 meshUpAxis;
        public Transform[] tailBones = new Transform[6];
        public MahoragaTailShapeProfile savedProfile;
        public bool useVertexAlphaMask;
        public bool relativeToBaseline;
        [Range(0f, 0.6f)] public float protectedRootFraction = 0.28f;
        public MahoragaTailShapeParameters baselineParameters;
        public Mesh DisplayMesh => body == null ? null : body.sharedMesh;
        public int TailVertexCount => selected == null ? 0 : selected.Length;
        public int[] TailVertexIndices => selected;
        public Vector3[] PreviewDirections => (Vector3[])newDirections.Clone();
        public MahoragaTailShapeParameters PreviewParameters { get; private set; }
        public bool IsPreviewing { get; private set; }

        private const int Samples = 96;
        private Mesh workingMesh;
        private Mesh cachedBaseline;
        private Vector3[] sourceVertices, sourceNormals, outputVertices, outputNormals;
        private Vector4[] sourceTangents, outputTangents;
        private Color[] sourceColors;
        private int[] selected;
        private Vector3 axis, up, origin;
        private Vector3 cachedUpAxis;
        private float span;
        private readonly Vector3[] center = new Vector3[7];
        private readonly float[] knots = new float[7];
        private readonly Vector3[] oldCurve = new Vector3[Samples + 1];
        private readonly Vector3[] oldDirections = new Vector3[Samples + 1];
        private readonly float[] lengths = new float[Samples + 1];
        private readonly Vector3[] newCurve = new Vector3[Samples + 1];
        private readonly Vector3[] newDirections = new Vector3[Samples + 1];
        private bool pendingApply;
        private bool suspendedForSave;
        private Bounds baselineBounds;
        private bool hasBaselineBounds;

        private void OnEnable()
        {
            pendingApply = true;
            if (Configured()) ApplySaved();
        }

        private void OnValidate() { pendingApply = true; }
        private void Update()
        {
            if (pendingApply && Configured()) ApplySaved();
        }

        private bool Configured()
        {
            if (body == null || baselineMesh == null || character == null || savedProfile == null || tailBones == null || tailBones.Length != 6) return false;
            foreach (var bone in tailBones) if (bone == null) return false;
            return true;
        }

        public void ApplySaved()
        {
            pendingApply = false;
            if (Configured()) Preview(savedProfile.parameters);
        }

        public void Preview(MahoragaTailShapeParameters value)
        {
            if (!Configured()) throw new InvalidOperationException("Tail shape references are incomplete.");
            pendingApply = false;
            value = value.Clamped();
            PreviewParameters = value;
            IsPreviewing = value.enabled;
            if (!value.enabled)
            {
                body.sharedMesh = baselineMesh;
                if (hasBaselineBounds) body.localBounds = baselineBounds;
                return;
            }
            EnsureCache();
            Vector3 headingDirection = Quaternion.AngleAxis(value.heading, up) * axis;
            Vector3 direction = (headingDirection * Mathf.Cos(value.elevation * Mathf.Deg2Rad)
                + up * Mathf.Sin(value.elevation * Mathf.Deg2Rad)).normalized;
            Vector3 bendAxis = Vector3.Cross(direction, up).normalized;
            newCurve[0] = oldCurve[0];
            for (int i = 0; i <= Samples; i++)
            {
                float u = i / (float)Samples;
                float bend = Mathf.SmoothStep(0f, 1f, Mathf.InverseLerp(value.bendStart, 1f, u));
                Vector3 target = Quaternion.AngleAxis(value.tipBend * bend, bendAxis) * direction;
                if (relativeToBaseline)
                {
                    float originalBend = Mathf.SmoothStep(0f, 1f, Mathf.InverseLerp(baselineParameters.bendStart, 1f, u));
                    target = Quaternion.AngleAxis(value.heading - baselineParameters.heading, up) * oldDirections[i];
                    Vector3 localBendAxis = Vector3.Cross(target, up).normalized;
                    target = Quaternion.AngleAxis(value.elevation - baselineParameters.elevation
                        + value.tipBend * bend - baselineParameters.tipBend * originalBend, localBendAxis) * target;
                }
                float root = RootBlend(u);
                newDirections[i] = Vector3.Slerp(oldDirections[i], target, root).normalized;
                if (i > 0)
                {
                    Vector3 average = (newDirections[i - 1] + newDirections[i]).normalized;
                    if (relativeToBaseline)
                    {
                        Vector3 oldAverage = (oldDirections[i - 1] + oldDirections[i]).normalized;
                        newCurve[i] = newCurve[i - 1] + Quaternion.FromToRotation(oldAverage, average) * (oldCurve[i] - oldCurve[i - 1]);
                    }
                    else newCurve[i] = newCurve[i - 1] + average * lengths[i];
                }
            }
            foreach (int index in selected)
            {
                float u = Mathf.Clamp01(Vector3.Dot(sourceVertices[index] - origin, axis) / span);
                float f = u * Samples;
                int a = Mathf.Min(Samples - 1, Mathf.FloorToInt(f));
                float t = f - a;
                Vector3 oldPoint = Vector3.Lerp(oldCurve[a], oldCurve[a + 1], t);
                Vector3 newPoint = Vector3.Lerp(newCurve[a], newCurve[a + 1], t);
                Vector3 oldTangent = Vector3.Lerp(oldDirections[a], oldDirections[a + 1], t).normalized;
                Vector3 newTangent = Vector3.Lerp(newDirections[a], newDirections[a + 1], t).normalized;
                Quaternion rotation = Quaternion.FromToRotation(oldTangent, newTangent);
                float rootProtection = RootBlend(u) * (useVertexAlphaMask ? sourceColors[index].a : 1f);
                Vector3 mapped = newPoint + rotation * (sourceVertices[index] - oldPoint);
                outputVertices[index] = Vector3.Lerp(sourceVertices[index], mapped, rootProtection);
                if (!Finite(outputVertices[index])) throw new InvalidOperationException("Tail preview produced a non-finite vertex; saved data was not changed.");
                if (sourceNormals.Length == sourceVertices.Length)
                    outputNormals[index] = Vector3.Lerp(sourceNormals[index], rotation * sourceNormals[index], rootProtection).normalized;
                if (sourceTangents.Length == sourceVertices.Length)
                {
                    Vector4 tangent = sourceTangents[index];
                    Vector3 original = new Vector3(tangent.x, tangent.y, tangent.z);
                    Vector3 transformed = Vector3.Lerp(original, rotation * original, rootProtection).normalized;
                    outputTangents[index] = new Vector4(transformed.x, transformed.y, transformed.z, tangent.w);
                }
            }
            workingMesh.vertices = outputVertices;
            if (outputNormals.Length == outputVertices.Length) workingMesh.normals = outputNormals;
            if (outputTangents.Length == outputVertices.Length) workingMesh.tangents = outputTangents;
            workingMesh.RecalculateBounds();
            body.sharedMesh = workingMesh;
            body.localBounds = workingMesh.bounds;
        }

        private static bool Finite(Vector3 value)
            => !float.IsNaN(value.x) && !float.IsInfinity(value.x) && !float.IsNaN(value.y)
                && !float.IsInfinity(value.y) && !float.IsNaN(value.z) && !float.IsInfinity(value.z);

        private float RootBlend(float u) => useVertexAlphaMask
            ? Mathf.SmoothStep(0f, 1f, Mathf.InverseLerp(protectedRootFraction, protectedRootFraction + 0.20f, u))
            : Mathf.SmoothStep(0f, 1f, Mathf.Clamp01(u / 0.10f));

        private void EnsureCache()
        {
            if (cachedBaseline == baselineMesh && workingMesh != null && cachedUpAxis == meshUpAxis) return;
            ReleaseMesh();
            baselineBounds = body.localBounds;
            hasBaselineBounds = true;
            if (!baselineMesh.isReadable) throw new InvalidOperationException("The preserved baseline mesh must be readable.");
            sourceVertices = baselineMesh.vertices;
            sourceNormals = baselineMesh.normals;
            sourceTangents = baselineMesh.tangents;
            sourceColors = baselineMesh.colors;
            if (useVertexAlphaMask && sourceColors.Length != sourceVertices.Length)
                throw new InvalidOperationException("The repaired tail protection mask is missing.");
            outputVertices = (Vector3[])sourceVertices.Clone();
            outputNormals = (Vector3[])sourceNormals.Clone();
            outputTangents = (Vector4[])sourceTangents.Clone();
            int[] ids = new int[6];
            var bones = body.bones;
            for (int i = 0; i < 6; i++)
            {
                ids[i] = Array.IndexOf(bones, tailBones[i]);
                if (ids[i] < 0) throw new InvalidOperationException("A tail bone is not bound to the body.");
                center[i] = baselineMesh.bindposes[ids[i]].inverse.MultiplyPoint3x4(Vector3.zero);
            }
            var idSet = new HashSet<int>(ids);
            var chosen = new List<int>();
            var weights = baselineMesh.boneWeights;
            for (int i = 0; i < weights.Length; i++)
            {
                var w = weights[i];
                if ((w.weight0 > 0 && idSet.Contains(w.boneIndex0)) || (w.weight1 > 0 && idSet.Contains(w.boneIndex1))
                    || (w.weight2 > 0 && idSet.Contains(w.boneIndex2)) || (w.weight3 > 0 && idSet.Contains(w.boneIndex3))) chosen.Add(i);
            }
            selected = chosen.ToArray();
            if (selected.Length < 1000) throw new InvalidOperationException("The tail-only selection is unexpectedly small.");
            up = meshUpAxis.sqrMagnitude > 0.5f ? meshUpAxis.normalized : body.transform.InverseTransformDirection(character.up).normalized;
            axis = Vector3.ProjectOnPlane(center[1] - center[0], up).normalized;
            origin = center[0];
            float maximum = float.MinValue;
            foreach (int i in selected) maximum = Mathf.Max(maximum, Vector3.Dot(sourceVertices[i] - origin, axis));
            Vector3 tip = Vector3.zero; int tips = 0;
            foreach (int i in selected)
                if (Vector3.Dot(sourceVertices[i] - origin, axis) >= maximum - Mathf.Abs(maximum) * 0.012f)
                { tip += sourceVertices[i]; tips++; }
            if (tips == 0 || maximum <= 0) throw new InvalidOperationException("Tail end could not be located.");
            center[6] = tip / tips;
            span = Vector3.Dot(center[6] - origin, axis);
            for (int i = 0; i < 7; i++)
            {
                knots[i] = Vector3.Dot(center[i] - origin, axis) / span;
                if (i > 0 && knots[i] <= knots[i - 1]) throw new InvalidOperationException("Tail centerline is not monotonic.");
            }
            for (int i = 0; i <= Samples; i++) oldCurve[i] = SourceCurve(i / (float)Samples);
            for (int i = 0; i <= Samples; i++)
            {
                oldDirections[i] = (oldCurve[Mathf.Min(Samples, i + 1)] - oldCurve[Mathf.Max(0, i - 1)]).normalized;
                lengths[i] = i == 0 ? 0f : Vector3.Distance(oldCurve[i - 1], oldCurve[i]);
            }
            workingMesh = Instantiate(baselineMesh);
            workingMesh.name = "Mahoraga tail shape preview (temporary)";
            workingMesh.hideFlags = HideFlags.HideAndDontSave;
            workingMesh.MarkDynamic();
            cachedBaseline = baselineMesh;
            cachedUpAxis = meshUpAxis;
        }

        private Vector3 SourceCurve(float u)
        {
            int i = 0;
            while (i < 5 && u > knots[i + 1]) i++;
            float t = Mathf.Clamp01((u - knots[i]) / (knots[i + 1] - knots[i]));
            Vector3 a = i == 0 ? 2 * center[0] - center[1] : center[i - 1];
            Vector3 b = center[i], c = center[i + 1];
            Vector3 d = i + 2 < center.Length ? center[i + 2] : 2 * c - b;
            return 0.5f * (2 * b + (-a + c) * t + (2 * a - 5 * b + 4 * c - d) * t * t
                + (-a + 3 * b - 3 * c + d) * t * t * t);
        }

        public void SuspendForSceneSave()
        {
            suspendedForSave = true;
            if (body != null && baselineMesh != null) body.sharedMesh = baselineMesh;
            if (body != null && hasBaselineBounds) body.localBounds = baselineBounds;
        }

        public void ResumeAfterSceneSave()
        {
            if (!suspendedForSave) return;
            suspendedForSave = false;
            if (body != null && IsPreviewing && workingMesh != null)
            {
                body.sharedMesh = workingMesh;
                body.localBounds = workingMesh.bounds;
            }
        }

        private void ReleaseMesh()
        {
            if (body != null && workingMesh != null && body.sharedMesh == workingMesh) body.sharedMesh = baselineMesh;
            if (body != null && hasBaselineBounds) body.localBounds = baselineBounds;
            if (workingMesh != null)
            {
                if (Application.isPlaying) Destroy(workingMesh); else DestroyImmediate(workingMesh);
            }
            workingMesh = null; cachedBaseline = null;
        }

        private void OnDisable() { ReleaseMesh(); }
        private void OnDestroy() { ReleaseMesh(); }
    }
}
