using UnityEngine;
using UnityEngine.Animations;
using UnityEngine.Playables;
using UnityEngine.Rendering;
using UnityEngine.UI;

namespace JujutsuDuel.Prototype
{
    internal sealed class DuelMenuPortrait : MonoBehaviour
    {
        private GameObject studio;
        private RenderTexture portrait;
        private PlayableGraph idleGraph;

        internal void SetUp(GameObject prefab, AnimationClip idle, Material material, Color accent, bool gojo)
        {
            if (prefab == null || SystemInfo.graphicsDeviceType == GraphicsDeviceType.Null) return;

            const int layer = 30;
            studio = new GameObject("Character portrait studio");
            studio.transform.position = new Vector3(gojo ? 3000f : -3000f, 3000f, 0f);
            GameObject actor = Instantiate(prefab, studio.transform);
            foreach (Transform part in actor.GetComponentsInChildren<Transform>(true))
                part.gameObject.layer = layer;
            if (material != null)
                foreach (var mesh in actor.GetComponentsInChildren<SkinnedMeshRenderer>())
                    mesh.sharedMaterial = material;

            var animator = actor.GetComponentInChildren<Animator>();
            if (animator != null && animator.isHuman && idle != null)
            {
                animator.applyRootMotion = false;
                animator.cullingMode = AnimatorCullingMode.AlwaysAnimate;
                idleGraph = PlayableGraph.Create("Portrait idle");
                idleGraph.SetTimeUpdateMode(DirectorUpdateMode.Manual);
                var pose = AnimationClipPlayable.Create(idleGraph, idle);
                AnimationPlayableOutput.Create(idleGraph, "Portrait", animator).SetSourcePlayable(pose);
                idleGraph.Play();
                pose.SetTime(.6);
                idleGraph.Evaluate(0);
            }

            var head = animator != null && animator.isHuman ? animator.GetBoneTransform(HumanBodyBones.Head) : null;
            var skin = actor.GetComponentInChildren<SkinnedMeshRenderer>();
            if (head == null && skin == null) return;
            Vector3 face = head != null ? head.position : new Vector3(skin.bounds.center.x, skin.bounds.max.y - .22f, skin.bounds.center.z);
            Vector3 target = face + Vector3.down * .09f;
            var cameraObject = new GameObject("Portrait camera");
            cameraObject.transform.SetParent(studio.transform, false);
            cameraObject.transform.position = target + actor.transform.forward * 2.5f
                + actor.transform.right * (gojo ? .64f : -.64f) + Vector3.up * .06f;
            cameraObject.transform.LookAt(target);
            var view = cameraObject.AddComponent<Camera>();
            view.clearFlags = CameraClearFlags.SolidColor;
            view.backgroundColor = Color.clear;
            view.cullingMask = 1 << layer;
            view.orthographic = true;
            view.orthographicSize = .36f;
            view.nearClipPlane = .1f;
            view.farClipPlane = 6f;
            portrait = new RenderTexture(464, 180, 24, RenderTextureFormat.ARGB32) { name = "Fighter portrait" };
            view.targetTexture = portrait;
            AddLight("Key", target + new Vector3(.42f, .48f, 1.48f), target, Color.white, 2.4f, layer);
            AddLight("Rim", target + new Vector3(-.72f, .4f, -.64f), target, accent, 2.8f, layer);
            var image = GetComponent<RawImage>();
            image.texture = portrait;
            image.color = Color.white;
        }

        private void AddLight(string name, Vector3 position, Vector3 target, Color color, float intensity, int layer)
        {
            var obj = new GameObject(name);
            obj.transform.SetParent(studio.transform, false);
            obj.transform.position = position;
            obj.transform.LookAt(target);
            var light = obj.AddComponent<Light>();
            light.type = LightType.Spot;
            light.spotAngle = 100f;
            light.range = 4f;
            light.intensity = intensity;
            light.color = color;
            light.cullingMask = 1 << layer;
        }

        private void OnEnable() { if (studio != null) studio.SetActive(true); }
        private void OnDisable() { if (studio != null) studio.SetActive(false); }

        private void OnDestroy()
        {
            if (idleGraph.IsValid()) idleGraph.Destroy();
            if (studio != null) Destroy(studio);
            if (portrait != null) Destroy(portrait);
        }
    }
}
