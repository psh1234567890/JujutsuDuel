using UnityEngine;
using UnityEngine.Rendering;

namespace JujutsuDuel.Prototype
{
    // Three brief contact slashes. No projectile or hit logic lives in this presentation.
    [DisallowMultipleComponent]
    public sealed class CleaveHitVisual : MonoBehaviour
    {
        private const int SlashCount = 3;
        private const float Duration = 0.32f;

        private readonly LineRenderer[] slashes = new LineRenderer[SlashCount];
        private Material slashMaterial;
        private float startedAt;
        private float size;

        public static void Show(Health target, Collider contact, Transform caster)
        {
            if (target == null || contact == null || caster == null)
            {
                return;
            }
            Show(contact.bounds, target.transform.forward, caster.position, target.transform);
        }

        internal static void Show(Bounds bounds, Vector3 targetForward, Vector3 casterPosition, Transform target = null)
        {
            Shader shader = Shader.Find("Universal Render Pipeline/Unlit");
            if (shader == null)
            {
                shader = Shader.Find("Sprites/Default");
            }

            if (shader == null)
            {
                Debug.LogWarning("Cleave hit effect: no compatible line shader.");
                return;
            }

            Vector3 towardCaster = Vector3.ProjectOnPlane(casterPosition - bounds.center, Vector3.up);
            if (towardCaster.sqrMagnitude < 0.0001f)
            {
                towardCaster = -targetForward;
            }
            towardCaster.Normalize();

            float extent = Mathf.Abs(towardCaster.x) * bounds.extents.x
                + Mathf.Abs(towardCaster.z) * bounds.extents.z;
            Vector3 surface = bounds.center + towardCaster * (extent + 0.07f);

            var effect = new GameObject("Cleave triple slash").AddComponent<CleaveHitVisual>();
            effect.transform.SetPositionAndRotation(surface, Quaternion.LookRotation(towardCaster, Vector3.up));
            if (target != null) effect.transform.SetParent(target, true);
            effect.startedAt = Time.time;
            effect.size = Mathf.Clamp(bounds.size.y * 0.5f, 0.7f, 1.35f);
            effect.slashMaterial = new Material(shader)
            {
                name = "Cleave slash red (runtime)",
                color = DuelAimVisuals.SukunaSlashColor
            };
            if (effect.slashMaterial.HasProperty("_BaseColor"))
            {
                effect.slashMaterial.SetColor("_BaseColor", DuelAimVisuals.SukunaSlashColor);
            }

            if (effect.slashMaterial.HasProperty("_Cull"))
            {
                effect.slashMaterial.SetInt("_Cull", (int)CullMode.Off);
            }

            for (int i = 0; i < SlashCount; i++)
            {
                effect.AddSlash(i);
            }
        }

        private void AddSlash(int index)
        {
            var line = new GameObject("Cleave slash " + (index + 1)).AddComponent<LineRenderer>();
            line.transform.SetParent(transform, false);
            line.useWorldSpace = false;
            line.positionCount = 2;
            line.sharedMaterial = slashMaterial;
            line.startColor = Color.white;
            line.endColor = Color.white;
            line.startWidth = 0.095f * size;
            line.endWidth = 0.026f * size;
            line.numCapVertices = 2;
            line.shadowCastingMode = ShadowCastingMode.Off;
            line.receiveShadows = false;
            line.alignment = LineAlignment.View;

            float offset = (index - 1) * 0.24f * size;
            float stagger = (index - 1) * 0.055f * size;
            line.SetPosition(0, new Vector3(-0.55f * size + stagger, offset - 0.20f * size, 0f));
            line.SetPosition(1, new Vector3(0.55f * size + stagger, offset + 0.20f * size, 0f));
            slashes[index] = line;
        }

        private void Update()
        {
            if (PracticeSessionControls.IsSimulationPaused(this))
            {
                return;
            }

            float remaining = 1f - (Time.time - startedAt) / Duration;
            if (remaining <= 0f)
            {
                Destroy(gameObject);
                return;
            }

            foreach (LineRenderer slash in slashes)
            {
                if (slash == null)
                {
                    continue;
                }

                slash.startWidth = 0.095f * size * remaining;
                slash.endWidth = 0.026f * size * remaining;
            }
        }

        private void OnDestroy()
        {
            if (slashMaterial != null)
            {
                Destroy(slashMaterial);
            }
        }
    }
}
