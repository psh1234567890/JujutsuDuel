using System.Collections.Generic;
using UnityEngine;
using UnityEngine.Rendering;
using UnityEngine.SceneManagement;

namespace JujutsuDuel.Prototype
{
    // The closed shell and the open field's shrine have independent collision.
    internal sealed class DomainField : MonoBehaviour
    {
        internal const int MaxVisibleSlashes = 16;
        internal const float NoShrineYaw = -1f;
        private const int Segments = 64;
        private const int LatitudeBands = 32;
        private const float ShrineClearance = 1.5f;
        private const float RoofThickness = .1f;
        private const float RoofLandingGap = .02f;
        private Material material;
        private Material surfaceMaterial;
        private Mesh surfaceMesh;
        private Mesh innerCollisionMesh;
        private Color color;
        private struct Slash
        {
            public LineRenderer Line;
            public float Until;
        }

        private Slash[] slashes;
        private int nextSlash;
        internal Vector3 ShrinePosition { get; private set; }
        internal float ShrineYaw { get; private set; } = NoShrineYaw;
        internal float ShrineLift { get; private set; }
        internal bool HasShrine { get; private set; }
        private Bounds shrineBounds;
        private float shrineRoofY;

        internal static DomainField Create(Scene scene, Vector3 center, float radius, bool closed,
            Material material, GameObject shrinePrefab, bool physical = true, bool preview = false,
            float shrineYaw = 0f, bool shrineUnderCaster = false, Vector3? shrinePosition = null,
            Health caster = null, IEnumerable<Health> fighters = null)
        {
            var root = new GameObject(closed ? "Unlimited Void barrier" : "Malevolent Shrine");
            SceneManager.MoveGameObjectToScene(root, scene);
            root.transform.position = center;
            var field = root.AddComponent<DomainField>();
            field.material = material;
            field.color = closed ? new Color(0.16f, 0.18f, 0.24f) : new Color(1f, 0.18f, 0.24f);
            field.AddRing(radius, 0.045f, radius * 0.012f);
            if (!closed)
            {
                float height = radius * .24f;
                field.AddRing(Mathf.Sqrt(radius * radius - height * height), height, radius * .004f);
                if (!preview)
                {
                    field.slashes = new Slash[MaxVisibleSlashes];
                    if (shrineYaw != NoShrineYaw)
                        field.AddShrine(shrinePrefab, shrineYaw, shrineUnderCaster, shrinePosition, caster, fighters);
                }
            }
            field.AddSphere(radius, closed, physical);
            return field;
        }

        internal void SetGrowth(float progress) => transform.localScale = Vector3.one * Mathf.Max(0.01f, progress);

        private void AddBarrierColliders(GameObject surface, int[] triangles)
        {
            surface.AddComponent<MeshCollider>().sharedMesh = surfaceMesh;

            // Mesh collision is one-sided, so the inner surface faces the enclosed fighters.
            innerCollisionMesh = Instantiate(surfaceMesh);
            innerCollisionMesh.name = "Domain sphere interior";
            for (int i = 0; i < triangles.Length; i += 3)
            {
                (triangles[i + 1], triangles[i + 2]) = (triangles[i + 2], triangles[i + 1]);
            }
            innerCollisionMesh.triangles = triangles;
            var interior = new GameObject("Barrier interior").AddComponent<MeshCollider>();
            interior.transform.SetParent(transform, false);
            interior.sharedMesh = innerCollisionMesh;
        }

        private void AddSphere(float radius, bool closed, bool physical)
        {
            var surface = new GameObject("Domain surface", typeof(MeshFilter), typeof(MeshRenderer));
            surface.transform.SetParent(transform, false);

            surfaceMesh = new Mesh { name = "Domain sphere" };
            var vertices = new Vector3[Segments * (LatitudeBands - 1) + 2];
            var triangles = new int[Segments * (LatitudeBands - 1) * 6];
            int index = 0;
            int top = vertices.Length - 1;
            int bottom = top - 1;
            vertices[top] = Vector3.up * radius;
            vertices[bottom] = Vector3.down * radius;
            for (int band = 1; band < LatitudeBands; band++)
            {
                float elevation = Mathf.PI * (band / (float)LatitudeBands - 0.5f);
                float ringRadius = Mathf.Cos(elevation) * radius;
                float height = Mathf.Sin(elevation) * radius;
                int ring = (band - 1) * Segments;
                for (int segment = 0; segment < Segments; segment++)
                {
                    float azimuth = segment * 2f * Mathf.PI / Segments;
                    int vertex = ring + segment;
                    int next = ring + (segment + 1) % Segments;
                    vertices[vertex] = new Vector3(Mathf.Cos(azimuth) * ringRadius, height, Mathf.Sin(azimuth) * ringRadius);

                    if (band == 1)
                    {
                        triangles[index++] = bottom;
                        triangles[index++] = vertex;
                        triangles[index++] = next;
                    }
                    triangles[index++] = vertex;
                    triangles[index++] = band == LatitudeBands - 1 ? top : vertex + Segments;
                    triangles[index++] = next;
                    if (band == LatitudeBands - 1) continue;
                    triangles[index++] = next;
                    triangles[index++] = vertex + Segments;
                    triangles[index++] = next + Segments;
                }
            }

            surfaceMesh.vertices = vertices;
            surfaceMesh.triangles = triangles;
            surfaceMesh.RecalculateNormals();
            surface.GetComponent<MeshFilter>().sharedMesh = surfaceMesh;
            if (closed && physical) AddBarrierColliders(surface, triangles);

            surfaceMaterial = new Material(material) { name = "Domain surface", renderQueue = (int)RenderQueue.Transparent - 10 };
            surfaceMaterial.SetTexture("_BaseMap", Texture2D.whiteTexture);
            surfaceMaterial.SetColor("_BaseColor", closed ? new Color(0.012f, 0.014f, 0.021f) : new Color(0.92f, 0.04f, 0.08f, 0.23f));
            // Cut away the camera-facing half of the black shell so the fighters stay visible.
            // The open membrane remains visible from inside in first person.
            surfaceMaterial.SetInt("_Cull", (int)(closed ? CullMode.Front : CullMode.Off));
            var renderer = surface.GetComponent<MeshRenderer>();
            renderer.sharedMaterial = surfaceMaterial;
            renderer.shadowCastingMode = ShadowCastingMode.Off;
            renderer.receiveShadows = false;
        }

        private void AddShrine(GameObject shrinePrefab, float yaw, bool underCaster, Vector3? position,
            Health caster, IEnumerable<Health> fighters)
        {
            var shrine = Instantiate(shrinePrefab, transform, false);
            var renderers = shrine.GetComponentsInChildren<MeshRenderer>();
            Bounds bounds = renderers[0].bounds;
            foreach (var renderer in renderers) bounds.Encapsulate(renderer.bounds);
            bounds.center -= shrine.transform.position;

            var colliders = shrine.GetComponentsInChildren<MeshCollider>();
            float roofHeight = FindRoofHeight(colliders, shrine.transform.position, bounds);
            var facing = Quaternion.Euler(0f, yaw, 0f);
            Vector3 preferred = position ?? PlaceShrine(bounds, roofHeight, facing, underCaster);
            if (position != null)
            {
                ShrinePosition = preferred;
            }
            else if (!TryFindShrinePosition(preferred, ref facing, bounds, underCaster, caster, fighters))
            {
                shrine.SetActive(false);
                Destroy(shrine);
                return;
            }

            shrine.transform.SetPositionAndRotation(ShrinePosition, facing);
            HasShrine = true;
            ShrineYaw = facing.eulerAngles.y;
            shrineRoofY = ShrinePosition.y + roofHeight;
            shrineBounds = renderers[0].bounds;
            foreach (var renderer in renderers) shrineBounds.Encapsulate(renderer.bounds);

            int geometryLayer = LayerMask.NameToLayer(CityArena.GeometryLayer);
            foreach (var collider in colliders)
                collider.gameObject.layer = geometryLayer;

            // A flat area on the central roof supports a fighter after an aerial cast.
            var roof = new GameObject("Shrine roof support", typeof(BoxCollider));
            roof.layer = geometryLayer;
            roof.transform.SetParent(shrine.transform, false);
            var support = roof.GetComponent<BoxCollider>();
            support.center = new Vector3(bounds.center.x, roofHeight - RoofThickness / 2f, bounds.center.z);
            support.size = new Vector3(1.4f, RoofThickness, 1.4f);
        }

        private bool TryFindShrinePosition(Vector3 preferred, ref Quaternion facing, Bounds bounds,
            bool underCaster, Health caster, IEnumerable<Health> fighters)
        {
            Vector3 right = facing * Vector3.right;
            Vector3 back = facing * Vector3.back;
            Vector3 centerOffset = Vector3.ProjectOnPlane(bounds.center, Vector3.up);
            Vector3 preferredCenter = preferred + facing * centerOffset;
            Vector3 casterPosition = caster != null ? caster.transform.position : transform.position;
            Quaternion look = ShrineFacing(preferredCenter, casterPosition, back);
            Vector3 origin = preferredCenter - look * centerOffset;
            if (FitsShrine(origin, look, bounds, underCaster ? null : caster, fighters))
            {
                facing = look;
                ShrinePosition = origin;
                return true;
            }

            ShrineLift = 0f;
            float step = Mathf.Max(bounds.size.x, bounds.size.z) + ShrineClearance;
            Vector3[] directions = { right, -right, back, back + right, back - right, -back };
            for (int ring = 1; ring <= 2; ring++)
            {
                foreach (Vector3 direction in directions)
                {
                    Vector3 center = preferredCenter + direction.normalized * (step * ring);
                    look = ShrineFacing(center, casterPosition, back);
                    origin = center - look * centerOffset;
                    if (FitsShrine(origin, look, bounds, caster, fighters))
                    {
                        facing = look;
                        ShrinePosition = origin;
                        return true;
                    }
                }
            }
            return false;
        }

        private static Quaternion ShrineFacing(Vector3 center, Vector3 caster, Vector3 roofFacing)
        {
            Vector3 towardCaster = Vector3.ProjectOnPlane(caster - center, Vector3.up);
            // The prefab's entrance points along local -Z after its import rotation.
            // Directly under the caster, use their cast heading for the entrance.
            return Quaternion.LookRotation(towardCaster.sqrMagnitude > .0001f ? -towardCaster : roofFacing);
        }

        private static bool FitsShrine(Vector3 origin, Quaternion facing, Bounds bounds, Health caster,
            IEnumerable<Health> fighters)
        {
            Vector3 center = origin + facing * bounds.center;
            float reach = new Vector2(bounds.extents.x, bounds.extents.z).magnitude;
            if (Mathf.Abs(center.x) + reach > CityArena.HalfSize || Mathf.Abs(center.z) + reach > CityArena.HalfSize
                || IntersectsFighter(caster, origin, facing, bounds)) return false;
            if (fighters != null)
                foreach (Health fighter in fighters)
                    if (IntersectsFighter(fighter, origin, facing, bounds)) return false;
            return true;
        }

        private static bool IntersectsFighter(Health fighter, Vector3 origin, Quaternion facing, Bounds bounds)
        {
            if (fighter == null || fighter.IsDefeated || !fighter.TryGetComponent(out CharacterController body)
                || !body.enabled) return false;
            Bounds capsuleBounds = body.bounds;
            Vector3 point = Quaternion.Inverse(facing) * (capsuleBounds.center - origin);
            float radius = Mathf.Max(capsuleBounds.extents.x, capsuleBounds.extents.z) + .08f;
            float dx = point.x - Mathf.Clamp(point.x, bounds.min.x, bounds.max.x);
            float dz = point.z - Mathf.Clamp(point.z, bounds.min.z, bounds.max.z);
            return capsuleBounds.min.y < origin.y + bounds.max.y && capsuleBounds.max.y > origin.y + bounds.min.y
                && dx * dx + dz * dz < radius * radius;
        }

        internal bool TryGetShrineExit(Vector3 from, Vector3 towards, out Vector3 waypoint)
        {
            waypoint = towards;
            if (!HasShrine) return false;
            Bounds footprint = shrineBounds;
            footprint.Expand(new Vector3(2.4f, 0f, 2.4f));
            if (from.y < shrineRoofY - .35f || from.y > footprint.max.y + 2f
                || from.x < footprint.min.x || from.x > footprint.max.x
                || from.z < footprint.min.z || from.z > footprint.max.z) return false;

            float height = Mathf.Min(CityArena.FlightCeiling, footprint.max.y + .9f);
            // Clear the roof ornaments before advancing horizontally.
            if (from.y < height - .25f)
            {
                waypoint = new Vector3(from.x, height, from.z);
                return true;
            }
            Vector3 direction = Vector3.ProjectOnPlane(towards - from, Vector3.up).normalized;
            if (direction.sqrMagnitude < .01f) direction = transform.forward;
            float x = direction.x > 0f ? footprint.max.x - from.x : footprint.min.x - from.x;
            float z = direction.z > 0f ? footprint.max.z - from.z : footprint.min.z - from.z;
            float edge = Mathf.Min(Mathf.Abs(direction.x) > .001f ? x / direction.x : float.PositiveInfinity,
                Mathf.Abs(direction.z) > .001f ? z / direction.z : float.PositiveInfinity);
            waypoint = from + direction * (edge + .8f);
            return true;
        }

        private static float FindRoofHeight(MeshCollider[] colliders, Vector3 origin, Bounds bounds)
        {
            // The horns are higher than the central roof where the caster stands.
            float rayHeight = bounds.max.y + .5f;
            var ray = new Ray(origin + new Vector3(bounds.center.x, rayHeight, bounds.center.z), Vector3.down);
            float maxDistance = rayHeight - bounds.min.y;
            float limit = maxDistance;
            Physics.SyncTransforms();
            foreach (var collider in colliders)
                if (collider.Raycast(ray, out RaycastHit hit, limit)) limit = hit.distance;
            return limit < maxDistance ? rayHeight - limit : bounds.max.y;
        }

        private Vector3 PlaceShrine(Bounds bounds, float roofHeight, Quaternion facing, bool underCaster)
        {
            Vector3 contact = transform.position;
            float contactHeight = roofHeight + RoofLandingGap;
            if (underCaster)
            {
                float roofToBase = contactHeight - bounds.min.y;
                float surfaceY = Physics.Raycast(contact, Vector3.down, out RaycastHit surface, roofToBase,
                    CityArena.GeometryMask, QueryTriggerInteraction.Ignore) ? surface.point.y : 0f;
                ShrineLift = Mathf.Max(0f, surfaceY + roofToBase - contact.y);
                contact.y += ShrineLift;
            }
            else
            {
                contact -= facing * Vector3.forward * (bounds.extents.z + ShrineClearance);
                if (Physics.Raycast(contact + Vector3.up * ShrineClearance, Vector3.down,
                    out RaycastHit ground, ShrineClearance * 2f, CityArena.GeometryMask, QueryTriggerInteraction.Ignore))
                    contact.y = ground.point.y;
                contactHeight = bounds.min.y;
            }
            var modelContact = new Vector3(bounds.center.x, contactHeight, bounds.center.z);
            return contact - facing * modelContact;
        }

        private void AddRing(float radius, float height, float width)
        {
            var ring = AddLine("Domain edge", Segments, width);
            ring.loop = true;
            for (int i = 0; i < Segments; i++)
            {
                float angle = i * 2f * Mathf.PI / Segments;
                ring.SetPosition(i, new Vector3(Mathf.Cos(angle) * radius, height, Mathf.Sin(angle) * radius));
            }
        }

        private LineRenderer AddLine(string label, int points, float width)
        {
            var line = new GameObject(label).AddComponent<LineRenderer>();
            line.transform.SetParent(transform, false);
            line.useWorldSpace = false;
            line.sharedMaterial = material;
            line.startColor = line.endColor = color;
            line.widthMultiplier = width;
            line.positionCount = points;
            line.shadowCastingMode = ShadowCastingMode.Off;
            line.receiveShadows = false;
            return line;
        }

        internal void FlashSlash(Vector3 target)
        {
            if (slashes == null) return;
            for (int i = 0; i < 3; i++) DrawSlash(target, i);
        }

        private void DrawSlash(Vector3 target, int index)
        {
            ref Slash effect = ref slashes[nextSlash];
            nextSlash = (nextSlash + 1) % slashes.Length;
            if (effect.Line == null) effect.Line = AddLine("Sure-hit slash", 2, 0.075f);
            Vector3 point = target - transform.position;
            float angle = (Time.time * 14f + index * 2.1f);
            Vector3 side = new Vector3(Mathf.Cos(angle), 0f, Mathf.Sin(angle)) * 1.15f;
            effect.Line.SetPosition(0, point - side + Vector3.up * (0.25f + index * 0.35f));
            effect.Line.SetPosition(1, point + side + Vector3.up * (1.75f - index * 0.35f));
            effect.Line.enabled = true;
            effect.Until = Time.time + 0.15f;
        }

        private void LateUpdate()
        {
            if (slashes == null) return;
            foreach (Slash effect in slashes)
                if (effect.Line != null && effect.Line.enabled && Time.time >= effect.Until)
                    effect.Line.enabled = false;
        }

        private void OnDestroy()
        {
            if (surfaceMaterial != null) Destroy(surfaceMaterial);
            if (surfaceMesh != null) Destroy(surfaceMesh);
            if (innerCollisionMesh != null) Destroy(innerCollisionMesh);
        }
    }
}
