using System;
using UnityEngine;
using UnityEngine.SceneManagement;

namespace Heliopause
{
    public static class FloraViewShip
    {
#if UNITY_EDITOR
        public static GameObject Capture(Scene source)
        {
            if (!source.IsValid() || !source.isLoaded)
                throw new ArgumentException("Load the Heliopause scene before capturing the vessel.", nameof(source));
            var vessel = Array.Find(source.GetRootGameObjects(), item => item.name == "Survey vessel");
            if (!vessel) throw new InvalidOperationException($"No Survey vessel in {source.path}.");

            // Only copy model branches. The vessel's other children include plasma
            // volumes, particle emitters, the pilot, lamps and collision proxies.
            var ship = new GameObject("Ship");
            try
            {
                var hull = Copy(Part(vessel.transform, "Hull"), ship.transform);
                var cabin = Copy(Part(vessel.transform, "Cabin"), ship.transform);
                StowSteps(hull);
                foreach (string part in new[] { "Hatch", "WindowFront", "WindowSide", "Nozzles",
                    "GearFLFoot", "GearFRFoot", "GearRLFoot", "GearRRFoot" }) Part(hull, part);
                Part(cabin, "PilotSeat");
                Part(cabin, "FlightDeck");

                var renderers = ship.GetComponentsInChildren<MeshRenderer>();
                var bounds = Part(hull, "Hull").GetComponent<MeshRenderer>().bounds;
                foreach (var renderer in renderers) bounds.Encapsulate(renderer.bounds);
                Debug.Log($"Ship capture: {renderers.Length} meshes, centre {bounds.center:F3}, size {bounds.size:F3} m");
                return ship;
            }
            catch
            {
                UnityEngine.Object.DestroyImmediate(ship);
                throw;
            }
        }

        static Transform Part(Transform parent, string name)
        {
            var part = parent.Find(name);
            if (!part) throw new InvalidOperationException($"Missing ship part {parent.name}/{name}.");
            return part;
        }

        // Keep the imported pivots, FBX axes and serialized suspension pose.
        // References to persistent meshes and paints survive unloading the source.
        static Transform Copy(Transform source, Transform parent)
        {
            var copy = new GameObject(source.name).transform;
            copy.SetParent(parent, false);
            copy.SetLocalPositionAndRotation(source.localPosition, source.localRotation);
            copy.localScale = source.localScale;
            if (source.TryGetComponent<MeshRenderer>(out var paint) && paint.enabled)
            {
                var mesh = source.GetComponent<MeshFilter>()?.sharedMesh;
                var slots = paint.sharedMaterials;
                if (!mesh || !UnityEditor.EditorUtility.IsPersistent(mesh) || slots.Length < mesh.subMeshCount ||
                    Array.Exists(slots, m => !m || !UnityEditor.EditorUtility.IsPersistent(m)))
                    throw new InvalidOperationException($"Incomplete mesh or material assets on {source.name}.");
                copy.gameObject.AddComponent<MeshFilter>().sharedMesh = mesh;
                var renderer = copy.gameObject.AddComponent<MeshRenderer>();
                renderer.sharedMaterials = slots;
                renderer.shadowCastingMode = paint.shadowCastingMode;
                renderer.receiveShadows = paint.receiveShadows;
                renderer.renderingLayerMask = paint.renderingLayerMask;
            }
            foreach (Transform child in source)
                if (child.gameObject.activeSelf) Copy(child, copy);
            return copy;
        }

        // BoardingSteps.Pose at zero travel. The authored scene has the ramp
        // deployed for landing, with the hinge already at its correct position.
        static void StowSteps(Transform hull)
        {
            var ramp = Part(hull, "Boarding ramp");
            var hinge = ramp.position;
            var bind = Part(hull, "Gear").rotation;
            var tilt = Quaternion.AngleAxis(90, Vector3.forward);
            ramp.SetPositionAndRotation(hinge, tilt * bind);
            Part(hull, "Boarding tongue").SetPositionAndRotation(hinge, tilt * bind);
            foreach (int side in new[] { -1, 1 })
            {
                string end = side < 0 ? "Aft" : "Fore";
                var fold = Quaternion.AngleAxis(-side * 90, Vector3.right);
                // The inboard and outboard risers fold about one longitudinal axis.
                var axis = new Vector3(0, .084f, side * .565f);
                var origin = hinge + tilt * (axis - fold * axis);
                foreach (string member in new[] { "In post", "In grip", "Out post", "Out grip" })
                    Part(hull, $"Boarding {end} {member}").SetPositionAndRotation(origin, tilt * fold * bind);
            }
        }
#endif
    }
}
