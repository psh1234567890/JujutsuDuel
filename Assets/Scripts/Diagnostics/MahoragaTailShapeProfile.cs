using System;
using UnityEngine;

namespace JujutsuDuel.Diagnostics
{
    [Serializable]
    public struct MahoragaTailShapeParameters
    {
        public bool enabled;
        public float elevation;
        public float heading;
        public float bendStart;
        public float tipBend;

        public static MahoragaTailShapeParameters StraightTip => new MahoragaTailShapeParameters
        {
            enabled = true, elevation = 0f, heading = 0f, bendStart = 0.82f, tipBend = 55f
        };

        public MahoragaTailShapeParameters Clamped()
        {
            return new MahoragaTailShapeParameters
            {
                enabled = enabled, elevation = SafeClamp(elevation, -45f, 45f, 0f), heading = SafeClamp(heading, -60f, 60f, 0f),
                bendStart = SafeClamp(bendStart, 0.55f, 0.95f, 0.82f), tipBend = SafeClamp(tipBend, -90f, 110f, 55f)
            };
        }

        private static float SafeClamp(float value, float min, float max, float fallback)
            => float.IsNaN(value) || float.IsInfinity(value) ? fallback : Mathf.Clamp(value, min, max);

        public bool SameAs(MahoragaTailShapeParameters other)
            => enabled == other.enabled && Mathf.Abs(elevation - other.elevation) < 0.000001f
                && Mathf.Abs(heading - other.heading) < 0.000001f && Mathf.Abs(bendStart - other.bendStart) < 0.000001f
                && Mathf.Abs(tipBend - other.tipBend) < 0.000001f;
    }

    [CreateAssetMenu(menuName = "JujutsuDuel/Mahoraga Tail Shape")]
    public sealed class MahoragaTailShapeProfile : ScriptableObject
    {
        public MahoragaTailShapeParameters parameters = new MahoragaTailShapeParameters
        {
            enabled = false, bendStart = 0.82f, tipBend = 55f
        };
    }
}
