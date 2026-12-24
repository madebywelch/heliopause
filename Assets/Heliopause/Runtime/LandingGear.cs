using System;
using UnityEngine;

namespace Heliopause
{
    // Shipyard keeps the ship in a fixed frame. Weather translates the whole site
    // vertically, so a hit in site coordinates stays valid throughout the flight.
    public sealed class LandingGear : MonoBehaviour
    {
        const float AnkleHeight = .235f;
        const float PreloadTravel = .16f;
        const float UnloadedTravel = .21f;
        [SerializeField] Transform landscape;

        GameObject stairs;
        Leg[] legs;
        bool deployed;
        float lastAltitude;

        sealed class Leg
        {
            public Transform upper, piston, brace, rod, foot;
            public Vector3 mount, hinge, ankle, contact, normal;
            public float travel, velocity;

            public void Deploy(bool active)
            {
                upper.gameObject.SetActive(active);
                piston.gameObject.SetActive(active);
                brace.gameObject.SetActive(active);
                rod.gameObject.SetActive(active);
                foot.gameObject.SetActive(active);
            }
        }

        void Awake()
        {
            if (landscape) Initialize(landscape);
        }

        public void Initialize(Transform site)
        {
            if (!site) throw new ArgumentNullException(nameof(site));
            landscape = site;
            stairs = Part("Gear").gameObject;
            Physics.SyncTransforms();
            var terrain = site.GetComponentsInChildren<MeshCollider>();
            legs = new[]
            {
                Bind("GearFL", -1, 1, terrain), Bind("GearFR", 1, 1, terrain),
                Bind("GearRL", -1, -1, terrain), Bind("GearRR", 1, -1, terrain)
            };
            deployed = stairs.activeSelf;
            lastAltitude = landscape.position.y;
            foreach (var leg in legs)
            {
                leg.Deploy(deployed);
                Pose(leg, 0);
            }
#if UNITY_EDITOR
            if (!Application.isPlaying)
                foreach (var part in GetComponentsInChildren<Transform>(true))
                    if (part.name.StartsWith("Gear", StringComparison.Ordinal))
                        UnityEditor.PrefabUtility.RecordPrefabInstancePropertyModifications(part);
#endif
        }

        Transform Part(string name)
        {
            var part = transform.Find(name);
            if (!part) throw new InvalidOperationException($"Missing Hull mesh {name}. Reimport Hull.fbx.");
            return part;
        }

        Leg Bind(string prefix, int side, int end, MeshCollider[] terrain)
        {
            // Hull.fbx is turned 180 degrees around Y. Its pieces share the hull origin.
            float z = end > 0 ? -4.08f : 5.95f;
            var leg = new Leg
            {
                upper = Part(prefix+"Upper"), piston = Part(prefix+"Piston"),
                brace = Part(prefix+"Brace"), rod = Part(prefix+"Rod"), foot = Part(prefix+"Foot"),
                mount = new(-2.146f*side, -.124f, z+.94f*end),
                hinge = new(-1.677f*side, -.539f, z+1.57f*end),
                ankle = new(-2.26f*side, -.861f, z)
            };
            var ray = new Ray(transform.TransformPoint(leg.ankle)+Vector3.up, Vector3.down);
            float nearest = 3;
            foreach (var collider in terrain)
            {
                if (!collider.Raycast(ray, out var hit, nearest)) continue;
                nearest = hit.distance;
                leg.contact = landscape.InverseTransformPoint(hit.point);
                leg.normal = transform.InverseTransformDirection(hit.normal);
            }
            if (leg.normal.y <= 0)
                throw new InvalidOperationException($"No terrain below {prefix}. Check the landing site colliders.");
            return leg;
        }

        void LateUpdate()
        {
            if (legs == null || Time.deltaTime <= 0) return;
            if (deployed != stairs.activeSelf)
            {
                deployed = stairs.activeSelf;
                foreach (var leg in legs) leg.Deploy(deployed);
            }
            if (!deployed) return;
            float altitude = landscape.position.y;
            if (altitude == lastAltitude)
            {
                bool settled = true;
                foreach (var leg in legs) settled &= leg.velocity == 0;
                if (settled) return;
            }
            lastAltitude = altitude;
            foreach (var leg in legs) Pose(leg, Time.deltaTime);
        }

        void Pose(Leg leg, float dt)
        {
            var surface = transform.InverseTransformPoint(landscape.TransformPoint(leg.contact));
            var planted = surface + leg.normal*AnkleHeight;
            float limit = leg.ankle.y - planted.y;
            // A preloaded spring extends on liftoff. Ground contact is a hard
            // constraint, so the shoe stays planted through the hull's rebound.
            if (dt == 0 || limit <= PreloadTravel)
            {
                leg.travel = Mathf.Min(limit, UnloadedTravel);
                leg.velocity = 0;
            }
            else
            {
                leg.travel = Mathf.SmoothDamp(leg.travel, UnloadedTravel, ref leg.velocity, .065f, Mathf.Infinity, dt);
                if (leg.travel >= limit || UnloadedTravel - leg.travel < .00001f)
                {
                    leg.travel = Mathf.Min(limit, UnloadedTravel);
                    leg.velocity = 0;
                }
            }
            float gap = limit - leg.travel;
            var normal = Vector3.Slerp(leg.normal, Vector3.up, Mathf.SmoothStep(0, 1, gap/.22f));
            var ankle = leg.ankle - Vector3.up * leg.travel;
            ankle.x += normal.x * AnkleHeight;
            ankle.z += normal.z * AnkleHeight;

            var strut = Quaternion.FromToRotation(leg.ankle-leg.mount, ankle-leg.mount);
            var brace = Quaternion.FromToRotation(leg.ankle-leg.hinge, ankle-leg.hinge);
            Pivot(leg.upper, leg.mount, leg.mount, strut);
            Pivot(leg.piston, leg.ankle, ankle, strut);
            Pivot(leg.brace, leg.hinge, leg.hinge, brace);
            Pivot(leg.rod, leg.ankle, ankle, brace);
            Pivot(leg.foot, leg.ankle, ankle, Quaternion.FromToRotation(Vector3.up, normal));
        }

        void Pivot(Transform mesh, Vector3 from, Vector3 to, Quaternion turn)
        {
            // Retain the FBX axis conversion while rotating about the actual pin.
            mesh.SetLocalPositionAndRotation(to - turn*from, turn * stairs.transform.localRotation);
        }
    }
}
