using UnityEngine;
using UnityEngine.Rendering;

namespace JujutsuDuel.Online
{
// Server snapshots own cast and hit events; these brief lines only draw them.
internal sealed class OnlineCleaveVisual : MonoBehaviour
{
    const float Duration = .32f;
    readonly LineRenderer[] lines = new LineRenderer[3];
    Material material;
    float startedAt;
    float size;
    internal bool IsHit { get; private set; }

    internal static void ShowCast(Transform caster)
    {
        if (caster == null)
            return;
        Create(caster, caster.position + caster.forward * 1.2f + Vector3.up * 1.1f,
               Quaternion.LookRotation(-caster.forward), .75f, false);
    }

    internal static void ShowHit(Transform target, Transform caster)
    {
        if (target == null || caster == null)
            return;
        Vector3 towardCaster = Vector3.ProjectOnPlane(caster.position - target.position, Vector3.up);
        if (towardCaster.sqrMagnitude < .0001f)
            towardCaster = -target.forward;
        towardCaster.Normalize();
        Create(target, target.position + Vector3.up + towardCaster * .52f,
               Quaternion.LookRotation(towardCaster), 1.15f, true);
    }

    // Blue is a brief snapshot-triggered cue, independent of local Ao orb/pull components.
    internal static void ShowAoCast(Transform caster)
    {
        if (caster == null)
            return;
        Create(caster, caster.position + caster.forward * 2.5f + Vector3.up,
               Quaternion.LookRotation(-caster.forward), 1.5f, false, true);
    }

    internal static void ShowAoHit(Transform target)
    {
        if (target == null)
            return;
        Create(target, target.position + Vector3.up, Quaternion.identity, 1.3f, true, true);
    }

    static void Create(Transform parent, Vector3 position, Quaternion rotation, float size, bool isHit, bool blue = false)
    {
        Shader shader = Shader.Find("Universal Render Pipeline/Unlit");
        if (shader == null)
            shader = Shader.Find("Sprites/Default");
        if (shader == null)
            return;
        var effect = new GameObject("Online Cleave visual").AddComponent<OnlineCleaveVisual>();
        effect.transform.SetPositionAndRotation(position, rotation);
        effect.transform.SetParent(parent, true);
        effect.startedAt = Time.time;
        effect.size = size;
        effect.IsHit = isHit;
        effect.material = new Material(shader) { name = blue ? "Online Ao blue" : "Online Cleave red",
                                                color = blue ? new Color(.12f, .55f, 1f) : new Color(1f, .12f, .08f) };
        if (effect.material.HasProperty("_BaseColor"))
            effect.material.SetColor("_BaseColor", effect.material.color);
        if (effect.material.HasProperty("_Cull"))
            effect.material.SetInt("_Cull", (int)CullMode.Off);
        for (int i = 0; i < effect.lines.Length; ++i)
        {
            var line = new GameObject("Slash " + (i + 1)).AddComponent<LineRenderer>();
            line.transform.SetParent(effect.transform, false);
            line.useWorldSpace = false;
            line.positionCount = 2;
            line.sharedMaterial = effect.material;
            line.startColor = Color.white;
            line.endColor = Color.white;
            line.startWidth = .09f * size;
            line.endWidth = .025f * size;
            line.numCapVertices = 2;
            line.shadowCastingMode = ShadowCastingMode.Off;
            line.receiveShadows = false;
            line.alignment = LineAlignment.View;
            float offset = (i - 1) * .24f * size;
            line.SetPosition(0, new Vector3(-.55f * size, offset - .2f * size));
            line.SetPosition(1, new Vector3(.55f * size, offset + .2f * size));
            effect.lines[i] = line;
        }
    }

    void Update()
    {
        float remaining = 1f - (Time.time - startedAt) / Duration;
        if (remaining <= 0)
        {
            Destroy(gameObject);
            return;
        }
        foreach (LineRenderer line in lines)
        {
            if (line == null)
                continue;
            line.startWidth = .09f * size * remaining;
            line.endWidth = .025f * size * remaining;
        }
    }

    void OnDestroy()
    {
        if (material != null)
            Destroy(material);
    }
}
}
