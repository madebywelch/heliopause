using System;
using UnityEngine;

namespace Heliopause
{
    // Gear kinematics run in the cabin frame. The terrain moves under the ship.
    public sealed class LandingGear : MonoBehaviour
    {
        const float AnkleHeight = .235f;
        internal const float LoadedStop = -.18f;
        const float PreloadTravel = .16f;
        internal const float UnloadedTravel = .21f;
        // Contact samples lie on the replaceable tread ring of the pressure ball.
        const float TreadX = .095f, TreadZ = .055f;
        [SerializeField] Transform landscape;

        // Ship coordinates, also used by the flight sweep and damage system.
        public static readonly Vector3[] Feet = {
            new(-1.28f,-1.096f,1.58f), new(1.28f,-1.096f,1.58f),
            new(-1.28f,-1.096f,-4.5f), new(1.28f,-1.096f,-4.5f)
        };

        Expedition game;
        readonly RaycastHit[] hits=new RaycastHit[24];
        Quaternion bindRotation;
        Leg[] legs;
        float folded;
        bool settled, wasProbing, wasHovering;
        Vector3 lastPosition;
        Quaternion lastRotation;

        public Transform[] Parts(int i)
        {
            var leg = legs[i];
            return new[] { leg.upper, leg.piston, leg.brace, leg.rod, leg.foot };
        }

        public void Refresh() => settled = false;

        sealed class Leg
        {
            public Transform upper, piston, brace, rod, foot;
            public BoxCollider solid;
            public Vector3 mount, hinge, ankle;
            public float travel, velocity;

            public void Deploy(bool active)
            {
                upper.gameObject.SetActive(active);
                piston.gameObject.SetActive(active);
                brace.gameObject.SetActive(active);
                rod.gameObject.SetActive(active);
                foot.gameObject.SetActive(active);
            }

            public void Compress(float limit, float dt)
            {
                // The shoe cannot move through the ground. Keep contact during the
                // hull's rebound, then let the unloaded strut extend under damping.
                limit = Mathf.Clamp(limit, LoadedStop, UnloadedTravel);
                if (dt == 0 || limit <= PreloadTravel || travel >= limit)
                {
                    travel = limit;
                    velocity = 0;
                    return;
                }

                // Exact critical spring step for a constant free length, in metres.
                const float rate = 31;
                float extension = UnloadedTravel - travel;
                float delta = (rate * extension - velocity) * dt;
                float decay = Mathf.Exp(-rate * dt);
                travel = UnloadedTravel - (extension + delta) * decay;
                velocity = (velocity + rate * delta) * decay;
                if (travel >= limit - .00001f)
                {
                    travel = limit;
                    velocity = 0;
                }
            }
        }

        void Awake()
        {
            game = FindAnyObjectByType<Expedition>();
            if (landscape) Initialize(landscape);
        }

        public void Initialize(Transform site)
        {
            if (!site) throw new ArgumentNullException(nameof(site));
            landscape = site;
            if (!site.GetComponentInChildren<MeshCollider>(true))
                throw new InvalidOperationException("Landing site is missing its ground meshes.");
            bindRotation = Part("Gear").localRotation;
            legs = new[] { Bind("GearFL",0), Bind("GearFR",1), Bind("GearRL",2), Bind("GearRR",3) };
            if (game && transform.parent)
            {
                foreach (var c in transform.parent.GetComponentsInChildren<BoxCollider>(true))
                {
                    if (c.name != "Landing leg") continue;
                    var center = transform.InverseTransformPoint(c.transform.TransformPoint(c.center));
                    foreach (var leg in legs)
                        if ((center - leg.ankle).sqrMagnitude < 1) leg.solid = c;
                }
            }
            settled = false;
            Physics.SyncTransforms();
            foreach (var leg in legs) Pose(leg, 0, 0, site.gameObject.activeInHierarchy);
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

        Leg Bind(string prefix, int i)
        {
            // Hull.fbx is turned 180 degrees around Y. All parts share its origin.
            var foot = Feet[i];
            var ankle = new Vector3(-foot.x, foot.y+AnkleHeight, -foot.z);
            float side = Mathf.Sign(ankle.x), end = Mathf.Sign(ankle.z);
            return new Leg
            {
                upper = Part(prefix+"Upper"), piston = Part(prefix+"Piston"),
                brace = Part(prefix+"Brace"), rod = Part(prefix+"Rod"), foot = Part(prefix+"Foot"),
                mount = new(.689f*side, -.236f, ankle.z-.755f*end),
                hinge = new(.689f*side, -.236f, ankle.z+.755f*end),
                ankle = ankle
            };
        }

        void LateUpdate()
        {
            if (legs == null || !game || Time.deltaTime <= 0) return;
            float goal = game.GearDown ? 0 : 1;
            bool moving = folded != goal;
            folded = Mathf.MoveTowards(folded, goal, Time.deltaTime * .72f);
            float fold = Mathf.SmoothStep(0, 1, folded);
            bool probe = folded == 0 && !game.WaterSite && !game.InOrbit && game.Local.Clearance < 3;
            // Weather moves the site after the physics step, including the rebound
            // after flight has stopped. Sample the current pose before drawing.
            // Off the home shelf the island streamer replaces the static terrain.
            // Sample one last time as flight hands over to the grounded pose.
            bool home = landscape.gameObject.activeInHierarchy;
            var position = home ? landscape.position : game.Local.Position;
            var rotation = home ? landscape.rotation : game.Rotation;
            bool moved = probe && (game.Hovering || wasHovering ||
                !lastPosition.Equals(position) || !lastRotation.Equals(rotation));
            wasHovering = game.Hovering;
            bool pose = !settled || moving || probe != wasProbing || moved;
            if (moved || (probe && !wasProbing))
            {
                Physics.SyncTransforms();
                lastPosition = position;
                lastRotation = rotation;
            }
            wasProbing = probe;
            settled = folded == goal;
            for (int i = 0; i < legs.Length; i++)
            {
                var leg = legs[i];
                bool intact = game.damage.LegIntact(i);
                bool changed = leg.foot.gameObject.activeSelf != intact;
                if (changed) leg.Deploy(intact);
                bool solid = intact && folded < .1f;
                if (leg.solid && leg.solid.enabled != solid) leg.solid.enabled = solid;
                if (!intact || (!changed && !pose)) continue;
                Pose(leg, Time.deltaTime, fold, probe);
                if (leg.velocity != 0) settled = false;
            }
        }

        float Height(Vector3 point)
        {
            var ray = new Ray(transform.TransformPoint(point) + Vector3.up * 1.25f, Vector3.down);
            float nearest = 3;
            float height = float.NegativeInfinity;
            int count=Physics.RaycastNonAlloc(ray,hits,nearest);
            for(int i=0;i<count;i++)
            {
                var hit=hits[i];
                if(hit.collider is not MeshCollider || hit.distance>=nearest) continue;
                nearest = hit.distance;
                height = transform.InverseTransformPoint(hit.point).y;
            }
            return height;
        }

        float GroundLimit(Vector3 ankle, out Vector3 normal)
        {
            // Fit a plane through the four corner lugs. Raise it to the highest
            // sampled point so the shoe clears the centre of a convex ledge.
            Vector3 x = Vector3.right*TreadX, z = Vector3.forward*TreadZ;
            float center = Height(ankle);
            float lb = Height(ankle-x-z), rb = Height(ankle+x-z);
            float lf = Height(ankle-x+z), rf = Height(ankle+x+z);
            var slope = Vector3.zero;
            if (float.IsFinite(lb) && float.IsFinite(rb) && float.IsFinite(lf) && float.IsFinite(rf))
            {
                slope.x = ((lb-rb)+(lf-rf))/(4*TreadX);
                slope.z = ((lb-lf)+(rb-rf))/(4*TreadZ);
                slope = Vector3.ClampMagnitude(slope, Mathf.Tan(10*Mathf.Deg2Rad));
            }
            normal = (Vector3.up+slope).normalized;
            float dx = slope.x*TreadX, dz = slope.z*TreadZ;
            float back = Mathf.Max(lb-dx,rb+dx)-dz;
            float front = Mathf.Max(lf-dx,rf+dx)+dz;
            float support = Mathf.Max(center, Mathf.Max(back, front));
            return ankle.y - support - AnkleHeight/normal.y;
        }

        void Pose(Leg leg, float dt, float fold, bool probe)
        {
            var normal = Vector3.up;
            float limit = probe ? GroundLimit(leg.ankle, out normal) : float.PositiveInfinity;
            // Start the swing from full extension, independent of the last ground
            // normal. This is the path exercised in hull.py --check-clearance.
            leg.Compress(limit, fold > 0 ? 0 : dt);
            // The pressure ball seats in the circular recess. Retract inboard first
            // to clear the chine, then finish the stroke vertically in the bay.
            float inward = .43f * fold * (2-fold);
            var ankle = leg.ankle + new Vector3(-Mathf.Sign(leg.ankle.x)*inward, .761f*fold-leg.travel, 0);
            var strut = Quaternion.FromToRotation(leg.ankle-leg.mount, ankle-leg.mount);
            var brace = Quaternion.FromToRotation(leg.ankle-leg.hinge, ankle-leg.hinge);
            var shoe = fold > 0
                ? Quaternion.identity
                : Quaternion.FromToRotation(Vector3.up,
                    Vector3.Slerp(normal, Vector3.up, Mathf.SmoothStep(0, 1, (limit-leg.travel)/.22f)));
            Pivot(leg.upper, leg.mount, leg.mount, strut);
            Pivot(leg.piston, leg.ankle, ankle, strut);
            Pivot(leg.brace, leg.hinge, leg.hinge, brace);
            Pivot(leg.rod, leg.ankle, ankle, brace);
            Pivot(leg.foot, leg.ankle, ankle, shoe);

            // The walking collider shares the fixed upper mount. Move its
            // lower face with the shoe instead of leaving an invisible stub.
            if (leg.solid && leg.solid.enabled && Application.isPlaying)
            {
                var box = leg.solid;
                var sole = transform.TransformPoint(ankle - Vector3.up*AnkleHeight);
                float bottom = box.transform.InverseTransformPoint(sole).y;
                var center = box.center;
                var size = box.size;
                float top = center.y + size.y*.5f;
                center.y = (top + bottom)*.5f;
                size.y = top - bottom;
                box.center = center;
                box.size = size;
            }
        }

        void Pivot(Transform mesh, Vector3 from, Vector3 to, Quaternion turn)
        {
            mesh.SetLocalPositionAndRotation(to - turn*from, turn * bindRotation);
        }
    }
}
