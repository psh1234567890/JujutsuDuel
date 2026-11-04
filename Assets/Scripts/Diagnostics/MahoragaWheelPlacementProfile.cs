using System;
using UnityEngine;

namespace JujutsuDuel.Diagnostics
{
    [Serializable]
    public struct MahoragaWheelPlacement
    {
        public float height;
        public float forward;
        public float lateral;

        public MahoragaWheelPlacement(float height, float forward, float lateral)
        {
            this.height = height;
            this.forward = forward;
            this.lateral = lateral;
        }

        public MahoragaWheelPlacement Clamped()
        {
            return new MahoragaWheelPlacement(
                Mathf.Clamp(height, 0.15f, 0.90f),
                Mathf.Clamp(forward, -0.35f, 0.40f),
                Mathf.Clamp(lateral, -0.35f, 0.35f));
        }

        public bool SameAs(MahoragaWheelPlacement other)
        {
            return Mathf.Abs(height - other.height) < 0.0001f
                && Mathf.Abs(forward - other.forward) < 0.0001f
                && Mathf.Abs(lateral - other.lateral) < 0.0001f;
        }
    }

    [CreateAssetMenu(menuName = "JujutsuDuel/Mahoraga Wheel Placement")]
    public sealed class MahoragaWheelPlacementProfile : ScriptableObject
    {
        public MahoragaWheelPlacement placement = new MahoragaWheelPlacement(0.4f, 0.04f, 0f);
    }
}