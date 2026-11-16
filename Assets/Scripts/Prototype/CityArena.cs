using UnityEngine;

namespace JujutsuDuel.Prototype
{
    public static class CityArena
    {
        public const float Size = 1500f;
        public const float HalfSize = Size / 2f;
        public const float FlightCeiling = 160f;
        public const float RoadTileSize = 25f;
        public const int RoadTilesPerBlock = 4;
        public const int RoadTilesPerChunk = 10;
        public const string GeometryLayer = "CityGeometry";
        internal static readonly int GeometryMask = LayerMask.GetMask(GeometryLayer);

        internal static Vector3 CameraPosition(Vector3 focus, Vector3 desired)
        {
            const float cameraRadius = .20f;
            const float wallClearance = .08f;
            Vector3 offset = desired - focus;
            float distance = offset.magnitude;
            if (distance < .001f) return desired;

            Vector3 direction = offset / distance;
            return Physics.SphereCast(focus, cameraRadius, direction, out RaycastHit hit, distance,
                GeometryMask, QueryTriggerInteraction.Ignore)
                ? focus + direction * Mathf.Max(0f, hit.distance - wallClearance)
                : desired;
        }
    }
}
