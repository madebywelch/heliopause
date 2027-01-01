using System;
using System.Collections.Generic;
using UnityEngine;

namespace Heliopause
{
    // Gear kinematics run in the cabin frame. The terrain moves under the ship.
    public sealed class LandingGear : MonoBehaviour
    {
        internal static float AnkleHeight => Fleet.Active.Gear is Undercarriage set ? set.Ankle : .235f;
        // Vertical shoe travel from the parked position, metres. The torque
        // links limit extension. The guide glands meet the fork boots just
        // beyond full compression, leaving a stroke of 386 mm.
        internal static float LoadedStop => Fleet.Active.Gear is Undercarriage set ? set.LoadedStop : -.18f;
        internal static float UnloadedTravel => Fleet.Active.Gear is Undercarriage set ? set.UnloadedTravel : .21f;
        // Contact samples lie on the replaceable tread ring of the pressure ball.
        const float TreadX = .095f, TreadZ = .055f;
        [SerializeField] Transform landscape;

        // Ship coordinates, also used by the flight sweep and damage system.
        public static Vector3[] Feet => Fleet.Active.Gear is Undercarriage set ? set.Feet : legacyFeet;
        internal Vector3 Socket(int i) => struts!=null ? type.Gear.Socket(i) : transform.TransformPoint(legs[i].mount);
        static readonly Vector3[] legacyFeet = {
            new(-1.28f,-1.096f,1.58f), new(1.28f,-1.096f,1.58f),
            new(-1.28f,-1.096f,-4.5f), new(1.28f,-1.096f,-4.5f)
        };

        Expedition game;
        RaycastHit[] hits=new RaycastHit[24];
        Quaternion bindRotation;
        Leg[] legs;
        GearLeg[] struts;
        ShipType type;
        readonly Footprints.Bearing[] shoes={ new(),new(),new(),new() };
        bool sinking;
        internal float Sunk(int i) => shoes[i].Depth;
        float folded;
        // Metres that each shoe is still above its lowered place while the legs run
        // out against the ground or take the ship down. Ship axes, along the struts.
        static readonly float[] raised=new float[4];
        // The same for every sixteenth of the way in, as the linkage of this class has it.
        const int Notches=16;
        readonly float[] reach=new float[4*(Notches+1)];
        internal static float Raised(int i) => raised[i];
        internal bool Moving => folded != (game.GearDown ? 0 : 1);
        internal float Extension => 1 - Mathf.SmoothStep(0, 1, folded);
        bool settled, wasProbing, wasHovering;
        int floorRevision;
        Vector3 lastPosition;
        Quaternion lastRotation;

        public Transform[] Parts(int i)
        {
            if(struts!=null) return struts[i].Parts;
            var leg = legs[i];
            return new[] { leg.upper, leg.piston, leg.brace, leg.rod, leg.foot };
        }

        // Where a leg that is down and whole meets the ground, in the cabin frame.
        internal bool Sole(int i,out Vector3 sole)
        {
            sole=default;
            if(parked || legs==null || folded>.5f || !game || !game.damage.LegIntact(i)) return false;
            sole=Feet[i]-Vector3.up*legs[i].travel;
            return true;
        }

        // A shared cutter deck still uses these struts. On a different deck
        // the parked ship must not catch the walker or follow the host's gear.
        bool parked;
        readonly List<GameObject> hidden=new();

        // GroupDetail owns the renderer flags. Preserve each active link instead,
        // including the fixed collar left on the hull after a leg shears.
        void HideLink(Transform link)
        {
            if(!link.gameObject.activeSelf) return;
            hidden.Add(link.gameObject);
            link.gameObject.SetActive(false);
        }

        internal void Visit(KestrelModel other)
        {
            if(struts==null) return;
            bool away=other && other.Type.Deck!=type.Deck;
            if(parked==away) return;
            parked=away;
            if(!parked)
            {
                foreach(var link in hidden) if(link) link.SetActive(true);
                hidden.Clear();
            }
            for(int i=0;i<struts.Length;i++)
            {
                var strut=struts[i];
                if(parked)
                {
                    strut.Hide(HideLink);
                    shoes[i].Release(game);
                }
                strut.Solid(!parked && folded<.1f && strut.Parts[0].gameObject.activeSelf);
            }
            Refresh();
        }

        internal void Restore(bool down)
        {
            folded=down ? 0 : 1;
            Refresh();
        }

        public void Refresh() => settled = false;

        sealed class Leg
        {
            public Transform upper, piston, brace, rod, foot;
            public BoxCollider solid;
            public Vector3 mount, hinge, ankle;
            public float travel;

            public void Deploy(bool active)
            {
                upper.gameObject.SetActive(active);
                piston.gameObject.SetActive(active);
                brace.gameObject.SetActive(active);
                rod.gameObject.SetActive(active);
                foot.gameObject.SetActive(active);
            }

            // The gas holds a light shoe against the ground until the strut
            // runs out of travel. The hull's motion supplies all the damping.
            public void Compress(float limit) => travel = Mathf.Clamp(limit, LoadedStop, UnloadedTravel);
        }

        void Awake()
        {
            if(struts!=null) return;
            game = FindAnyObjectByType<Expedition>();
            if (landscape) Initialize(landscape);
        }

        internal void Initialize(KestrelModel model, Transform site, Expedition owner)
        {
            game=owner;
            landscape=site;
            type=model.Type;
            struts=new GearLeg[4];
            legs=new Leg[4];
            for(int i=0;i<4;i++)
            {
                struts[i]=type.Gear.Build(model,i);
                legs[i]=new Leg { foot=struts[i].Parts[0] };
                for(int k=Notches;k>=0;k--)
                {
                    struts[i].Pose(0,k/(float)Notches,Vector3.up);
                    reach[i*(Notches+1)+k]=struts[i].Parts[0].position.y;
                }
                raised[i]=0;
            }
            settled=false;
        }

        // Metres that the shoe hangs higher than when it is down.
        float Rise(int i,float fold)
        {
            float at=Mathf.Clamp01(fold)*Notches;
            int k=Mathf.Min((int)at,Notches-1), first=i*(Notches+1);
            return Mathf.Max(0,Mathf.Lerp(reach[first+k],reach[first+k+1],at-k)-reach[first]);
        }

        void OnDestroy()
        {
            if(struts!=null)
                foreach(var leg in struts) leg?.Dispose();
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
            foreach (var leg in legs) Pose(leg, 0, site.gameObject.activeInHierarchy);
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
            if (parked || legs == null || !game || Time.deltaTime <= 0) return;
            float goal = game.GearDown ? 0 : 1;
            if (goal > folded && struts != null && (!System.Array.TrueForAll(struts, leg => leg.Free) ||
                folded == 0 && !game.Jacking && !game.InOrbit && !game.WaterSite && game.Local.Clearance < type.Gear.Room)) goal = folded;
            bool moving = folded != goal;
            // Under the weight of the ship the rams take their time.
            folded = Mathf.MoveTowards(folded, goal, Time.deltaTime * (game.Jacking ? game.Local.JackPace : .72f));
            float fold = 1 - Extension;
            bool probe = fold < .5f && !game.WaterSite && !game.InOrbit && game.Local.Clearance < 3;
            // Weather moves the site after the physics step, including the rebound
            // after flight has stopped. Sample the current pose before drawing.
            // Off the home shelf the island streamer replaces the static terrain.
            // Sample one last time as flight hands over to the grounded pose.
            bool home = landscape && landscape.gameObject.activeInHierarchy;
            var position = home ? landscape.position : game.Local.Position;
            var rotation = home ? landscape.rotation : game.Rotation;
            bool moved = probe && (game.Hovering || wasHovering || floorRevision!=RobotYard.FloorRevision ||
                !lastPosition.Equals(position) || !lastRotation.Equals(rotation));
            wasHovering = game.Hovering;
            bool pose = !settled || moving || probe != wasProbing || moved || sinking;
            if (moved || (probe && !wasProbing))
            {
                Physics.SyncTransforms();
                floorRevision = RobotYard.FloorRevision;
                lastPosition = position;
                lastRotation = rotation;
            }
            wasProbing = probe;
            settled = folded == goal;
            sinking = false;
            if(struts!=null) for(int i=0;i<4;i++) raised[i]=Rise(i,fold);
            for (int i = 0; i < legs.Length; i++)
            {
                var leg = legs[i];
                bool intact = game.damage.LegIntact(i);
                bool changed = leg.foot.gameObject.activeSelf != intact;
                if (changed)
                {
                    if(struts==null) leg.Deploy(intact);
                    else struts[i].Deploy(intact);
                }
                if(struts!=null) struts[i].Solid(intact && (folded<.1f || struts[i] is HeronLeg));
                bool solid = intact && folded < .1f;
                if (leg.solid && leg.solid.enabled != solid) leg.solid.enabled = solid;
                // A strut that shears hides its own parts, so do not wait for a change.
                if (!intact) shoes[i].Release(game);
                if (!intact || (!changed && !pose)) continue;
                if(struts!=null)
                {
                    var normal=Vector3.up;
                    // Lying on her belly she has the ground above the place where the shoe will be.
                    float limit=game.Jacking ? raised[i]-game.Local.SoilOver(game.Rotation,Feet[i])/Mathf.Max(.2f,(game.Rotation*Vector3.up).y) :
                        probe ? type.Gear.GroundLimit(i,ref hits,out normal) : float.PositiveInfinity;
                    leg.Compress(limit);
                    if(probe) normal=Vector3.Slerp(normal,Vector3.up,Mathf.SmoothStep(0,1,(limit-leg.travel)/.10f));
                    float sunk=leg.travel<UnloadedTravel && fold==0
                        ? shoes[i].Press(game,struts[i].Underside(leg.travel,normal),type.Gear.Load(type,leg.travel),Time.deltaTime,soilOnly:type==ShipType.Swift)
                        : shoes[i].Lift(game,limit-leg.travel);
                    sinking|=shoes[i].Moving;
                    struts[i].Pose(leg.travel,fold,normal,sunk);
                }
                else Pose(leg, fold, probe);
            }
        }

        // Work in the stationary ship frame for both the suspension solver
        // and the render pose. The moving ground is the only mesh in contact.
        const float ProbeLift = 1.25f;
        static float Reach => ProbeLift + UnloadedTravel + .22f;

        internal static float Nearest(RaycastHit[] hits, int count, float steel=0)
        {
            float distance = float.PositiveInfinity;
            for (int i = 0; i < count; i++)
            {
                var hit = hits[i];
                float level=hit.distance;
                if(steel>0 && RobotYard.Floors.Contains(hit.collider)) level-=steel;
                if (level < distance && HullSweep.Firm(hit.collider)) distance = level;
            }
            return distance;
        }

        static float Height(Vector3 point, ref RaycastHit[] hits) => Height(point,ref hits,Vector3.up);

        internal static float Height(Vector3 point, ref RaycastHit[] hits, Vector3 up,float steel=0)
        {
            var ray = new Ray(point + up*ProbeLift, -up);
            int count;
            while ((count = Physics.RaycastNonAlloc(ray, hits, Reach + AnkleHeight,
                Physics.DefaultRaycastLayers, QueryTriggerInteraction.Ignore)) == hits.Length)
                Array.Resize(ref hits, count*2);
            return ProbeLift - Nearest(hits, count,steel);
        }

        static float Sweep(Vector3 center, Vector3 axis, float radius, ref RaycastHit[] hits)
        {
            int count;
            while ((count = Physics.CapsuleCastNonAlloc(center-axis, center+axis, radius,
                Vector3.down, hits, Reach, Physics.DefaultRaycastLayers, QueryTriggerInteraction.Ignore)) == hits.Length)
                Array.Resize(ref hits, count*2);
            return Nearest(hits, count) - ProbeLift;
        }

        internal static float GroundLimit(Vector3 ankle, ref RaycastHit[] hits, out Vector3 normal, float fold = 0)
        {
            if(Fleet.Active.Gear is Undercarriage set)
            {
                int index=(ankle.x>0?1:0)+(ankle.z<0?2:0);
                return set.GroundLimit(index,ref hits,out normal);
            }
            // Fit the ball joint to the tread lugs, within its mechanical stop.
            Vector3 x = Vector3.right*TreadX, z = Vector3.forward*TreadZ;
            float lb = Height(ankle-x-z,ref hits), rb = Height(ankle+x-z,ref hits);
            float lf = Height(ankle-x+z,ref hits), rf = Height(ankle+x+z,ref hits);
            var slope = Vector3.zero;
            if (float.IsFinite(lb) && float.IsFinite(rb) && float.IsFinite(lf) && float.IsFinite(rf))
            {
                slope.x = ((lb-rb)+(lf-rf))/(4*TreadX);
                slope.z = ((lb-lf)+(rb-rf))/(4*TreadZ);
                slope = Vector3.ClampMagnitude(slope, Mathf.Tan(10*Mathf.Deg2Rad));
            }
            // Let the joint align as the shoe clears the bay on deployment.
            normal = (Vector3.up+slope*(1-Mathf.SmoothStep(0,1,fold/.1f))).normalized;

            // A plane fit alone misses a ledge between lugs and buries the rim
            // above 10 degrees. Three concentric profiles enclose the tread,
            // heel and shoulder of the pressure ball defined in hull.py.
            var tilt = Quaternion.FromToRotation(Vector3.up,normal);
            var start = ankle + Vector3.up*ProbeLift;
            var tread = start - normal*(AnkleHeight-.029f);
            var heel = start - normal*.115f;
            var shoulder = start - normal*.09f;
            float limit = float.PositiveInfinity;
            for (int i = 0; i < 8; i++)
            {
                float angle = i*Mathf.PI/8;
                var axis = tilt*new Vector3(Mathf.Cos(angle),0,Mathf.Sin(angle));
                limit = Mathf.Min(limit, Sweep(tread, axis*.14f, .029f, ref hits));
                limit = Mathf.Min(limit, Sweep(heel, axis*.134f, .108f, ref hits));
                limit = Mathf.Min(limit, Sweep(shoulder, axis*.144f, .11f, ref hits));
            }
            // Reserve less than a millimetre for PhysX sweep tolerance
            // and the bevels around the replaceable tread blocks.
            return limit - .00075f;
        }

        void Pose(Leg leg, float fold, bool probe)
        {
            // Retract inboard first to clear the chine, then finish vertically.
            // Probe the moving shoe too, in case a fast descent reaches terrain
            // before deployment completes.
            float inward = .43f * fold * (2-fold);
            var ankle = leg.ankle + new Vector3(-Mathf.Sign(leg.ankle.x)*inward, .761f*fold, 0);
            var normal = Vector3.up;
            float limit = probe ? GroundLimit(transform.TransformPoint(ankle),ref hits,out normal,fold) : float.PositiveInfinity;
            if (probe) normal = transform.InverseTransformDirection(normal);
            leg.Compress(limit);
            ankle.y -= leg.travel;
            var strut = Quaternion.FromToRotation(leg.ankle-leg.mount, ankle-leg.mount);
            var brace = Quaternion.FromToRotation(leg.ankle-leg.hinge, ankle-leg.hinge);
            var shoe = !probe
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
