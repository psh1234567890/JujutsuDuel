using UnityEngine;
using UnityEngine.Rendering;

namespace JujutsuDuel.Prototype
{
    internal sealed class DuelDefenseVisual
    {
        private readonly Material material;
        private readonly Renderer[] surfaces;

        private DuelDefenseVisual(Material material, params Renderer[] surfaces)
        {
            this.material = material;
            this.surfaces = surfaces;
        }

        internal static DuelDefenseVisual CreateInfinity(Transform owner)
        {
            var material = CreateMaterial("Infinity membrane");
            if (material == null) return null;

            owner.TryGetComponent(out CharacterController body);
            var surface = CreateSurface("Infinity membrane", owner, material);
            surface.transform.localPosition = body != null ? body.center + Vector3.up * .07f : Vector3.up;
            float width = body != null ? body.radius * 4.35f : 1.95f;
            float height = body != null ? body.height + .35f : 2.35f;
            surface.transform.localScale = new Vector3(width, height, width);
            return new DuelDefenseVisual(material, surface);
        }

        internal static DuelDefenseVisual CreateAmplification(Transform owner)
        {
            var motion = owner.GetComponentInChildren<GojoTwoHitMotion>();
            var animator = motion != null ? motion.animator : owner.GetComponentInChildren<Animator>();
            if (animator == null || !animator.isHuman) return null;

            var material = CreateMaterial("Domain Amplification cursed energy");
            if (material == null) return null;
            material.SetFloat("_HandAura", 1f);
            var left = CreateHandAura(animator, HumanBodyBones.LeftHand, HumanBodyBones.LeftMiddleProximal,
                "Left hand cursed energy", material);
            var right = CreateHandAura(animator, HumanBodyBones.RightHand, HumanBodyBones.RightMiddleProximal,
                "Right hand cursed energy", material);
            return new DuelDefenseVisual(material, left, right);
        }

        internal void SetVisible(bool visible)
        {
            foreach (Renderer surface in surfaces)
                if (surface != null) surface.enabled = visible;
        }

        internal void Dispose()
        {
            foreach (Renderer surface in surfaces)
                if (surface != null) Object.Destroy(surface.gameObject);
            Object.Destroy(material);
        }

        private static Material CreateMaterial(string name)
        {
            var shader = Resources.Load<Shader>("DuelCombat/DefenseAura");
            return shader != null ? new Material(shader) { name = name } : null;
        }

        private static Renderer CreateHandAura(Animator animator, HumanBodyBones handBone, HumanBodyBones knuckleBone,
            string name, Material material)
        {
            Transform hand = animator.GetBoneTransform(handBone);
            Transform knuckle = animator.GetBoneTransform(knuckleBone);
            if (hand == null || knuckle == null) return null;

            Renderer surface = CreateSurface(name, hand, material);
            Vector3 palm = knuckle.position - hand.position;
            surface.transform.localPosition = hand.InverseTransformPoint(hand.position + palm * .8f);
            surface.transform.rotation = Quaternion.FromToRotation(hand.up, palm.normalized) * hand.rotation;
            Vector3 scale = hand.lossyScale;
            surface.transform.localScale = new Vector3(.23f / Mathf.Abs(scale.x), .34f / Mathf.Abs(scale.y),
                .23f / Mathf.Abs(scale.z));
            return surface;
        }

        private static Renderer CreateSurface(string name, Transform parent, Material material)
        {
            var sphere = GameObject.CreatePrimitive(PrimitiveType.Sphere);
            sphere.name = name;
            sphere.layer = parent.gameObject.layer;
            sphere.transform.SetParent(parent, false);
            var collider = sphere.GetComponent<Collider>();
            collider.enabled = false;
            Object.Destroy(collider);
            var renderer = sphere.GetComponent<MeshRenderer>();
            renderer.sharedMaterial = material;
            renderer.shadowCastingMode = ShadowCastingMode.Off;
            renderer.receiveShadows = false;
            return renderer;
        }
    }
}
