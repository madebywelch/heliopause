using System.Collections.Generic;
using UnityEngine;

namespace Heliopause
{
    // Select a mesh on the existing renderer. Its moving transform, shadows,
    // circuit property blocks and visibility remain owned by the ship.
    [DefaultExecutionOrder(-50)] // Select after UpdateView and before the LateUpdate heat pass.
    public sealed class ShipDetail : MonoBehaviour
    {
        readonly List<(MeshFilter filter, Renderer renderer, Mesh full, Mesh distant, float range)> parts = new();
        readonly Dictionary<Mesh, Mesh> originals = new();
        Camera eyes;

        public static void Install(Expedition game)
        {
            if (!game.damage || !game.eyes || game.damage.TryGetComponent<ShipDetail>(out _)) return;
            var detail = game.damage.gameObject.AddComponent<ShipDetail>();
            detail.eyes = game.eyes;
            if (game.damage.skin) detail.Bind(game.damage.skin.transform, "HullLOD", 5.8f);
            if (game.avionics) detail.Bind(game.avionics.transform, "CabinLOD", 3.5f);
        }

        void Bind(Transform model, string resource, float range)
        {
            var asset = Resources.Load<GameObject>(resource);
            if (!asset)
            {
                Debug.LogWarning($"Missing {resource}. Using full geometry for {model.name}.", this);
                return;
            }
            foreach (var proxy in asset.GetComponentsInChildren<MeshFilter>(true))
            {
                var part = model.Find(proxy.name);
                if (!part || !part.TryGetComponent<MeshFilter>(out var filter) ||
                    !part.TryGetComponent<Renderer>(out var renderer) || !Matches(filter, renderer, proxy))
                {
                    Debug.LogWarning($"Stale {resource}/{proxy.name}. Rebuild with Tools/Blender/lod.py.", this);
                    continue;
                }
                parts.Add((filter, renderer, filter.sharedMesh, proxy.sharedMesh, range));
                originals.Add(proxy.sharedMesh, filter.sharedMesh);
            }
        }

        static bool Matches(MeshFilter filter, Renderer renderer, MeshFilter proxy)
        {
            var a = filter.sharedMesh;
            var b = proxy.sharedMesh;
            if (!a || !b || b.vertexCount >= a.vertexCount || b.subMeshCount != a.subMeshCount ||
                !proxy.TryGetComponent<Renderer>(out var distant)) return false;
            var slots = renderer.sharedMaterials;
            var paint = distant.sharedMaterials;
            if (slots.Length != paint.Length || slots.Length != a.subMeshCount) return false;
            for (int i = 0; i < slots.Length; i++)
                if (!slots[i] || !paint[i] || slots[i].name != paint[i].name) return false;
            var pose = filter.transform;
            return pose.TransformVector(a.bounds.min - b.bounds.min).sqrMagnitude <= .025f * .025f &&
                   pose.TransformVector(a.bounds.max - b.bounds.max).sqrMagnitude <= .025f * .025f;
        }

        // Only our exact proxies resolve to an original. Dented panels and
        // fractured glazing keep their own live collision and salvage geometry.
        public static Mesh PhysicalMesh(MeshFilter source)
        {
            var mesh = source.sharedMesh;
            if (!mesh) return null;
            var detail = source.GetComponentInParent<ShipDetail>();
            return detail && detail.originals.TryGetValue(mesh, out var full) ? full : mesh;
        }

        void LateUpdate() => Refresh();

        public void Refresh()
        {
            if (!eyes) return;
            Vector3 eye = eyes.transform.position;
            // Measure to the nearest surface of the part's bounds. All FBX
            // pieces share one pivot, including the feet and the aft galley.
            float zoom = .625f / Mathf.Max(.01f, Mathf.Tan(.5f * Mathf.Deg2Rad * eyes.fieldOfView));
            foreach (var (filter, renderer, full, distant, range) in parts)
            {
                if (!filter || !renderer) continue;
                var mesh = filter.sharedMesh;
                if (mesh != full && mesh != distant) continue;
                float distance = (mesh == full ? range : range * .85f) * zoom;
                var next = renderer.bounds.SqrDistance(eye) > distance * distance ? distant : full;
                if (mesh != next) filter.sharedMesh = next;
            }
        }

        void OnDisable()
        {
            foreach (var part in parts)
                if (part.filter && part.filter.sharedMesh == part.distant)
                    part.filter.sharedMesh = part.full;
        }
    }
}
