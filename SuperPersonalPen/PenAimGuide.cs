using UnityEngine;
using UnityEngine.Rendering;

namespace Astro.SuperPersonalPen
{
    // All geometry is local to the drawing tip. The pen can move again during VR tracking updates
    // after OnUpdate; parenting keeps the guide on the nib through those updates too.
    internal static class PenAimGuide
    {
        private static readonly RaycastHit[] Hits = new RaycastHit[16];
        private static Transform _root, _axis, _beam, _target, _swatch;
        private static Material _dark, _light, _preview;
        private static Mesh _tube, _ring, _ball;

        internal static void Prepare(Material dark, Material light, Material preview)
        {
            _dark = dark;
            _light = light;
            _preview = preview;
        }

        internal static void SetVisible(bool visible)
        {
            if (_root != null && _root.gameObject.activeSelf != visible) _root.gameObject.SetActive(visible);
        }

        internal static void Align(Quaternion aim)
        {
            if (_axis != null) _axis.rotation = aim;
        }

        internal static void Show(Transform tip, Transform pen, Quaternion aim, float scale, float near, int mask,
            float far, bool hasPreview)
        {
            if (_root == null) Build(tip);
            if (_root.parent != tip) _root.SetParent(tip, false);

            // Use avatar-scaled metres regardless of the pen prefab's own scale.
            Vector3 size = tip.lossyScale;
            // Range is in world metres, so small avatars can still aim across the room.
            float length = Mathf.Min(Mathf.Clamp(Settings.EyedropperRange.Value, 1f, 500f), far);
            if (size.x == 0f || size.y == 0f || size.z == 0f || scale <= 0f || length <= near)
            {
                SetVisible(false);
                return;
            }
            _root.localScale = new Vector3(scale / size.x, scale / size.y, scale / size.z);
            Vector3 direction = aim * Vector3.forward;
            Vector3 start = tip.position + direction * near;
            Vector3 normal = -direction;
            // Only the marker depth comes from physics. The colour camera can also see non-solid surfaces and sky.
            int count = Physics.RaycastNonAlloc(start, direction, Hits, length - near,
                mask & Physics.DefaultRaycastLayers, QueryTriggerInteraction.Ignore);
            for (int i = 0; i < count; i++)
            {
                RaycastHit hit = Hits[i];
                if (hit.distance + near >= length || hit.collider.transform.IsChildOf(pen)) continue;
                length = hit.distance + near;
                normal = hit.normal;
            }

            float distance = length / scale;
            Align(aim);
            _beam.localScale = new Vector3(0.001f, 0.001f, distance);
            // Keep the ring visible at long range and lift it just clear of the surface.
            float radius = Mathf.Max(0.008f * distance, 0.005f);
            _target.position = tip.position + direction * length + normal * (radius * 0.2f * scale);
            _target.rotation = Quaternion.FromToRotation(Vector3.back, normal);
            _target.localScale = Vector3.one * radius;
            _swatch.gameObject.SetActive(hasPreview);
            SetVisible(true);
        }

        private static void Build(Transform tip)
        {
            // Meshes are shared across pen respawns. No colliders or camera-facing ribbons.
            if (_tube == null)
                _tube = Revolve("Beam", 12, 3, i => new Vector2(i == 0 || i == 3 ? 0f : 1f, i < 2 ? 0f : 1f));
            if (_ring == null)
                _ring = Revolve("Ring", 32, 8, i =>
                {
                    float a = i * Mathf.PI / 4f;
                    return new Vector2(1f + 0.1f * Mathf.Cos(a), 0.1f * Mathf.Sin(a));
                });
            if (_ball == null)
                _ball = Revolve("Colour bead", 24, 16, i =>
                {
                    float a = i * Mathf.PI / 16f;
                    return new Vector2(Mathf.Sin(a), -Mathf.Cos(a));
                });

            _root = new GameObject("SuperPersonalPen.EyedropperGuide").transform;
            _root.SetParent(tip, false);
            _axis = new GameObject("Eyedropper aim").transform;
            _axis.SetParent(_root, false);
            _beam = Part(_axis, _tube, _preview);
            _target = Part(_axis, _ring, _dark);
            Part(_target, _ring, _light).localScale = Vector3.one * 0.8f;
            _swatch = Part(_root, _ball, _preview);
            _swatch.localPosition = new Vector3(0f, 0.04f, -0.01f);
            _swatch.localScale = Vector3.one * 0.015f;
            Part(_swatch, _ring, _light).localScale = Vector3.one * 1.05f;
            Part(_swatch, _ring, _dark).localScale = Vector3.one * 1.25f;
        }

        private static Transform Part(Transform parent, Mesh mesh, Material material)
        {
            var go = new GameObject(mesh.name);
            go.transform.SetParent(parent, false);
            go.AddComponent<MeshFilter>().sharedMesh = mesh;
            var renderer = go.AddComponent<MeshRenderer>();
            renderer.sharedMaterial = material;
            renderer.shadowCastingMode = ShadowCastingMode.Off;
            renderer.receiveShadows = false;
            return go.transform;
        }

        // Sweep a (radius, z) profile around local +Z. Both eyes see the same solid cross-section.
        private static Mesh Revolve(string name, int sides, int steps, System.Func<int, Vector2> profile)
        {
            var vertices = new Vector3[sides * (steps + 1)];
            var triangles = new int[sides * steps * 6];
            for (int row = 0; row <= steps; row++)
            {
                Vector2 p = profile(row);
                for (int i = 0; i < sides; i++)
                {
                    float angle = i * 2f * Mathf.PI / sides;
                    int a = row * sides + i;
                    vertices[a] = new Vector3(p.x * Mathf.Cos(angle), p.x * Mathf.Sin(angle), p.y);
                    if (row == steps) continue;
                    int b = row * sides + (i + 1) % sides;
                    int k = a * 6;
                    triangles[k] = a; triangles[k + 1] = b; triangles[k + 2] = a + sides;
                    triangles[k + 3] = b; triangles[k + 4] = b + sides; triangles[k + 5] = a + sides;
                }
            }
            return new Mesh { name = name, vertices = vertices, triangles = triangles };
        }
    }
}
