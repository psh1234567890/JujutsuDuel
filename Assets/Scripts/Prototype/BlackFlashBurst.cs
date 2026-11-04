using UnityEngine;

namespace JujutsuDuel.Prototype
{
    public sealed class BlackFlashBurst : MonoBehaviour
    {
        private LineRenderer[] lines;
        private float startedAt;
        private const float Duration = 0.28f;

        public static BlackFlashBurst Create(Vector3 position, Material black, Material red)
        {
            var burst = new GameObject("Black Flash impact").AddComponent<BlackFlashBurst>();
            burst.transform.position = position;
            burst.lines = new LineRenderer[16];
            burst.startedAt = Time.time;
            for (int i = 0; i < 8; i++)
            {
                float angle = i * 2.399963f;
                Vector3 direction = new Vector3(Mathf.Cos(angle), Mathf.Sin(angle * 1.7f) * 0.75f, Mathf.Sin(angle)).normalized;
                Vector3 side = Vector3.Cross(direction, Vector3.up).normalized;
                var points = new Vector3[7];
                for (int j = 0; j < points.Length; j++)
                {
                    float t = j / 6f;
                    float zigzag = j == 0 || j == 6 ? 0f : (j % 2 == 0 ? -1f : 1f) * 0.13f;
                    points[j] = direction * (t * (0.8f + i * 0.065f)) + side * zigzag;
                }
                burst.lines[i * 2] = burst.Line("Black contour", points, black, 0.10f);
                burst.lines[i * 2 + 1] = burst.Line("Red core", points, red, 0.028f);
            }
            return burst;
        }

        private LineRenderer Line(string name, Vector3[] points, Material material, float width)
        {
            var line = new GameObject(name).AddComponent<LineRenderer>();
            line.transform.SetParent(transform, false);
            line.useWorldSpace = false; line.positionCount = points.Length; line.SetPositions(points);
            line.sharedMaterial = material; line.widthMultiplier = width;
            line.numCornerVertices = 2; line.numCapVertices = 2;
            line.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
            line.receiveShadows = false;
            return line;
        }

        private void Update()
        {
            if (PracticeSessionControls.IsSimulationPaused(this)) return;
            float remaining = 1f - (Time.time - startedAt) / Duration;
            if (remaining <= 0f) { Destroy(gameObject); return; }
            for (int i = 0; i < lines.Length; i++)
                lines[i].widthMultiplier = (i % 2 == 0 ? 0.10f : 0.028f) * remaining;
        }
    }
}
