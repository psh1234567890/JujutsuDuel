using UnityEngine;
using UnityEngine.Rendering;

namespace JujutsuDuel.Prototype
{
    // Presentation owned by the local input reader. The slash prefab carries no visual.
    internal sealed class DuelAimVisuals
    {
        private const int ReticleSegments = 24;
        internal static readonly Color SukunaSlashColor = new Color(1f, 0.32f, 0.43f);
        private static readonly Color NeutralReticle = new Color(0.85f, 0.95f, 1f);
        private static readonly Color TargetReticle = new Color(0.25f, 1f, 0.72f);

        private readonly LineRenderer reticle;
        private readonly LineRenderer slashGuide;
        private readonly Material reticleMaterial;
        private readonly Material slashMaterial;
        private readonly Material worldSlashMaterial;
        private readonly Mesh slashMesh;

        internal DuelAimVisuals(Transform owner, Material source, bool sukuna)
        {
            reticleMaterial = new Material(source) { color = NeutralReticle };
            reticle = CreateLine(owner, "Aim reticle", reticleMaterial, ReticleSegments);
            reticle.loop = true;
            if (!sukuna) return;

            slashMaterial = new Material(source) { color = SukunaSlashColor };
            slashMaterial.SetInt("_Cull", (int)CullMode.Off);
            worldSlashMaterial = new Material(slashMaterial) { color = new Color(.7f, .89f, 1f) };
            slashGuide = CreateLine(owner, "Dismantle aim", slashMaterial, 5);
            slashMesh = CreateSlashMesh();
        }

        internal void Draw(Camera view, bool showAim, bool firstPerson, Vector3 aimPoint,
            bool spatialAim, bool hasTarget, DismantleAttack dismantle, bool rearFollow)
        {
            // Project the actual resolved aim point through the final rendered
            // camera, not its pre-impulse center. No targeting logic changes.
            Vector3 screen = firstPerson
                ? view.ViewportToScreenPoint(new Vector3(0.5f, 0.5f, 1f))
                : DuelCameraOrbit.AimScreenPoint(view, aimPoint);
            reticle.enabled = showAim && screen.z > 0f && view.pixelRect.Contains(screen);
            if (reticle.enabled)
            {
                reticleMaterial.color = hasTarget ? TargetReticle : NeutralReticle;
                screen.z = view.nearClipPlane + 0.5f;
                Vector3 center = view.ScreenToWorldPoint(screen);
                Vector3 pixel = view.ScreenToWorldPoint(screen + Vector3.right) - center;
                Vector3 right = pixel * 9f;
                Vector3 up = view.transform.up * right.magnitude;
                reticle.widthMultiplier = pixel.magnitude * 2f;
                for (int i = 0; i < ReticleSegments; i++)
                {
                    float angle = i * 2f * Mathf.PI / ReticleSegments;
                    reticle.SetPosition(i, center + right * Mathf.Cos(angle) + up * Mathf.Sin(angle));
                }
            }

            if (slashGuide == null || dismantle == null) return;
            slashGuide.enabled = showAim && !firstPerson && dismantle.CanPreview;
            if (slashGuide.enabled)
                DrawGuide(slashGuide, view, dismantle.AimOrigin, dismantle.AimDirection(aimPoint, spatialAim), 0.22f, dismantle.AimRange);

            foreach (SpellOrb shot in dismantle.Shots)
            {
                if (shot == null || !shot.IsAvailable || !shot.IsLaunched) continue;
                DrawSlash(view, shot.transform.position, shot.Kind == AttackKind.MahoragaWorldSlash);
            }
        }

        internal void DrawSlash(Camera view, Vector3 position, bool worldSlash = false)
        {
            // Render for this camera only, even if a second camera observes the same arena.
            var render = new RenderParams(worldSlash ? worldSlashMaterial : slashMaterial)
                { camera = view, shadowCastingMode = ShadowCastingMode.Off, receiveShadows = false };
            Quaternion tilt = view.transform.rotation * Quaternion.Euler(0f, 0f, -28f);
            Graphics.RenderMesh(render, slashMesh, 0, Matrix4x4.TRS(position, tilt, Vector3.one * (worldSlash ? 2f : 1f)));
        }

        internal static void DrawGuide(LineRenderer line, Camera view, Vector3 origin, Vector3 launch, float startOffset, float range)
        {
            Vector3 direction = launch.normalized;
            Vector3 end = origin + direction * Mathf.Min(range, Mathf.Max(startOffset + 0.5f, launch.magnitude));
            Vector3 wing = Vector3.Cross(view.transform.forward, direction).normalized * 0.12f;
            if (wing.sqrMagnitude < 0.001f) wing = view.transform.right * 0.12f;
            line.startWidth = 0.05f;
            line.endWidth = 0.033f;
            line.SetPosition(0, origin + direction * startOffset);
            line.SetPosition(1, end);
            line.SetPosition(2, end - direction * 0.22f + wing);
            line.SetPosition(3, end);
            line.SetPosition(4, end - direction * 0.22f - wing);
        }

        private static LineRenderer CreateLine(Transform owner, string name, Material material, int points)
        {
            var line = new GameObject(name).AddComponent<LineRenderer>();
            line.transform.SetParent(owner, false);
            line.useWorldSpace = true;
            line.positionCount = points;
            line.sharedMaterial = material;
            line.shadowCastingMode = ShadowCastingMode.Off;
            line.receiveShadows = false;
            line.enabled = false;
            return line;
        }

        private static Mesh CreateSlashMesh()
        {
            var mesh = new Mesh { name = "Local Dismantle blade" };
            mesh.vertices = new[] {
                new Vector3(-0.63f, -0.12f), new Vector3(-0.29f, 0.09f), new Vector3(0.08f, 0.16f),
                new Vector3(0.42f, 0.1f), new Vector3(0.63f, -0.01f), new Vector3(0.23f, 0.045f),
                new Vector3(-0.12f, 0.035f)
            };
            mesh.triangles = new[] { 0, 1, 6, 1, 2, 6, 2, 5, 6, 2, 3, 5, 3, 4, 5 };
            return mesh;
        }

        internal void Hide()
        {
            if (reticle != null) reticle.enabled = false;
            if (slashGuide != null) slashGuide.enabled = false;
        }

        internal void Dispose()
        {
            if (reticle != null) Object.Destroy(reticle.gameObject);
            if (slashGuide != null) Object.Destroy(slashGuide.gameObject);
            Object.Destroy(reticleMaterial);
            if (slashMaterial != null) Object.Destroy(slashMaterial);
            if (worldSlashMaterial != null) Object.Destroy(worldSlashMaterial);
            if (slashMesh != null) Object.Destroy(slashMesh);
        }
    }
}
