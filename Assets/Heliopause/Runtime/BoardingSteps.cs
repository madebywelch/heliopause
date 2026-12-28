using System;
using UnityEngine;

namespace Heliopause
{
    // The fixed sill is also the FBX bind reference for landing gear and debris.
    // The moving pieces use a common frame at the hinge, in ship metres.
    public sealed partial class BoardingSteps : MonoBehaviour
    {
        static readonly Vector3 Hinge = new(2.218f,-.064f,-3.32f);
        const float Stroke = .989f, BaseLength = 1.552f, Length = BaseLength+Stroke, Sole = .083f;
        const float Duration = 1.5f;
        [SerializeField] Expedition game;
        [SerializeField] BoxCollider deck, toe;
        [SerializeField] BoxCollider[] guards;
        readonly Collider[] contacts = new Collider[32];
        readonly RaycastHit[] hits = new RaycastHit[16];
        readonly Transform[] posts = new Transform[4], grips = new Transform[4];
        Transform ramp, tongue;
        Quaternion bind, lastRotation;
        Vector3 lastPosition;
        float pitch, extension=Stroke;
        bool sampled, manualStow, pathBlocked;
        float retry;

        public float Deployment { get; private set; } = 1;
        public bool Stowed => Deployment == 0;
        public bool Overturned => Grounded && (game.Rotation*Vector3.up).y < -.70f;
        // The ground holds the ship in a pose the stairs were not made for, or
        // leaves them no room. They stay folded clear of the opening.
        internal bool Parked => Overturned || parked;
        bool parked;
        public bool Requested => Grounded && (Parked || !manualStow) || game.SpaceSteps;
        public bool Fallback { get; private set; }
        public bool CanOpen => Deployment==1 && Requested && !pathBlocked;
        public bool Ready => CanOpen && !Parked;
        public float Incline => pitch;
        public Vector3 RampTip { get; private set; }
        internal bool IsTread(in RaycastHit hit) =>
            Hoisted ? hit.collider==deck && Mathf.Abs(hit.transform.InverseTransformDirection(hit.normal)[deckFace])>.995f :
            (hit.collider==deck || hit.collider==toe) && Vector3.Dot(hit.normal,hit.transform.up)>.995f;
        bool Grounded => !game.Hovering && !game.InOrbit && !game.WaterSite;
        public string HatchHint => !Grounded ? game.Local.Sprung ? "Hold C at the helm to set down" : "Land before deploying ramp" :
            Overturned ? CanOpen ? "Hatch clear above the lintel" : "Clearing the hatch" :
            game.SideHatchOpen ? "Seal hatch before moving ramp" : pathBlocked ? "Ramp path obstructed" :
            Moves && game.Outside && !CanOpen && InStairSweep ? "Stand clear of stairs" :
            Occupied && Ready ? "Stand clear of ramp" :
            !Requested ? Stowed ? "E   Deploy ramp" : "Retracting ramp" :
            !Ready ? "Deploying ramp" : Fallback ? "Check drop at ramp" : "Ramp deployed";

        public void Initialize(Expedition owner)
        {
            game = owner;
            BoxCollider Part(string name, Vector3 size)
            {
                var part = new GameObject(name).AddComponent<BoxCollider>();
                part.transform.SetParent(transform.parent,false);
                part.size = size;
                return part;
            }
            deck = Part("Steps",new(1.312f,.10f,1.026f));
            toe = Part("Toe board",new(1.392f,.058f,.944f));
            guards = new[] { Part("Rail",Vector3.one), Part("Rail",Vector3.one) };
            Bind();
            Pose();
#if UNITY_EDITOR
            foreach(Transform child in transform)
                if(child.name.StartsWith("Boarding ",StringComparison.Ordinal))
                    UnityEditor.PrefabUtility.RecordPrefabInstancePropertyModifications(child);
#endif
        }

        void Awake()
        {
            if(!Kestrel) Bind();
        }

        void Bind()
        {
            Transform Part(string name) => transform.Find("Boarding "+name)
                ?? throw new InvalidOperationException("Missing boarding mesh "+name+". Rebuild Hull.fbx.");
            bind = transform.Find("Gear").rotation;
            ramp = Part("ramp");
            tongue = Part("tongue");
            for(int i=0;i<4;i++)
            {
                string key = (i<2 ? "Aft " : "Fore ") + (i%2==0 ? "In" : "Out");
                posts[i] = Part(key+" post");
                grips[i] = Part(key+" grip");
            }
            pitch = AngleFor(-1.096f);
        }

        static float AngleFor(float floor) =>
            (Mathf.Atan2(Sole,Length)-Mathf.Asin((Hinge.y-floor) /
                Mathf.Sqrt(Length*Length+Sole*Sole)))*Mathf.Rad2Deg;

        // The stair of a complete hull travels on its own and leaves the ground
        // free to walk on until it is down.
        bool Moves => Kestrel || Hoisted;

        bool Occupied => Hoisted ? game.Outside || game.transform.position.x*Out>1.95f && Mathf.Abs(game.transform.position.z-stairFoot.z)<1.1f :
            game.Outside || game.transform.position.x>(Kestrel ? 2.14f : 1.47f) &&
            Mathf.Abs(game.transform.position.z-RampStart.z)<(Kestrel ? 1.12f : .84f);

        internal void Settle(float deployment,bool stowed,float incline,float reach)
        {
            (Deployment,manualStow,pitch,extension)=(deployment,stowed,incline,reach);
            Pose();
        }

        public bool Toggle()
        {
            if(!Grounded || Overturned || game.Lost || game.SideHatchOpen || game.Outside || pathBlocked ||
                !manualStow && Occupied) return false;
            manualStow=!manualStow;
            return true;
        }

        public void Deploy()
        {
            if(!Grounded || game.Lost || game.SideHatchOpen || game.Outside && (!Moves || InStairSweep)) return;
            manualStow=false;
        }

        // Query the whole panel and handrail envelope. A sparse line of rays
        // can miss a boulder between the hinge and the toe. Keep ship colliders
        // out of this query, including the isolated rain catchment layer.
        bool Obstructed(float angle,float length)
        {
            var turn=Quaternion.AngleAxis(angle,Vector3.forward);
            const float halfHeight=(.935f+Sole)*.5f;
            var center=Hinge+turn*new Vector3(length*.5f,halfHeight-Sole,0);
            int count=Physics.OverlapBoxNonAlloc(center,new Vector3(length*.5f,halfHeight,.603f),
                contacts,turn,Physics.DefaultRaycastLayers,QueryTriggerInteraction.Ignore);
            for(int i=0;i<count;i++)
                if(HullSweep.Firm(contacts[i])) return true;
            return count==contacts.Length;
        }

        // Test the boot path just beyond the last tread. A high corner may
        // carry the toe even on cross slopes, provided the centre is walkable.
        float Drop(Vector3 tip)
        {
            float ground=float.NegativeInfinity;
            int count=Physics.RaycastNonAlloc(tip+new Vector3(.08f,.26f,0),Vector3.down,hits,3,
                Physics.DefaultRaycastLayers,QueryTriggerInteraction.Ignore);
            for(int i=0;i<count;i++)
                if(HullSweep.Firm(hits[i].collider))
                    ground=Mathf.Max(ground,hits[i].point.y);
            return Mathf.Abs(tip.y-ground);
        }

        void FitToGround()
        {
            Physics.SyncTransforms();
            // Try full reach first. Sweep the actual walking surface down to
            // first contact, then shorten the extension if it bridges a ledge.
            // If there is no reachable ground, leave the hatch accessible from
            // a cantilevered landing and warn the occupant before they step off.
            Fallback=true;
            float best=float.PositiveInfinity;
            for(int i=0;i<=7;i++)
            {
                float stroke=Stroke*(1-i/7f);
                float length=BaseLength+stroke;
                float low=-39, high=14;
                if(Obstructed(high,length)) continue;
                bool supported=Obstructed(low,length);
                if(supported)
                {
                    for(int j=0;j<12;j++)
                    {
                        float middle=(low+high)*.5f;
                        if(Obstructed(middle,length)) low=middle;
                        else high=middle;
                    }
                }
                else high=low;
                var end=Hinge+Quaternion.AngleAxis(high,Vector3.forward)*new Vector3(length,-Sole,0);
                float drop=Drop(end);
                bool walkable=supported && drop<.2f;
                float score=Mathf.Min(4,drop) + (walkable ? 0 : 1);
                if(score>=best) continue;
                best=score;
                pitch=high;
                extension=stroke;
                Fallback=!walkable;
                if(walkable) break;
            }
            // No length clears even in the raised position. This is a solid
            // obstruction across the hinge path, distinct from a steep drop.
            pathBlocked=float.IsPositiveInfinity(best);
        }

        void LateUpdate()
        {
            // What the steps stood on is behind them once she lifts. At the next touchdown
            // they find the ground again, open hatch or not, until the struts are at rest.
            if(!Grounded) sampled=false;
            if(Time.deltaTime<=0 || game.Lost || game.SideHatchOpen && (!Grounded || sampled && game.Local.Settled)) return;
            if(game.Outside && (!Moves || !Requested || Deployment==1 || InStairSweep)) return;
            bool landed=Grounded;
            if(!landed) manualStow=false;
            // Over nothing at all the treads lie level with the deck.
            if(game.SpaceSteps && Deployment<1) pitch=Grade;
            var site=game.weather.landscape;
            var position=site.gameObject.activeInHierarchy ? site.position : game.Local.Position;
            bool moved=landed && (!sampled || (lastPosition-position).sqrMagnitude>.000004f
                || Quaternion.Angle(lastRotation,game.Rotation)>.05f || Fallback && Time.time>=retry);
            if(moved)
            {
                lastPosition=position;
                lastRotation=game.Rotation;
                parked=game.Local.Embedded && !Overturned && ((game.Rotation*Vector3.up).y<.93f || !RoomForStairs());
                if(Parked)
                {
                    // The folded deck covers the door. Park it beyond the
                    // sill toward the keel, clear of the opening and terrain.
                    // Kestrel's lift cowl stops the shaft at -45 degrees.
                    // Reserve -44 for inverted egress, past the walking limit.
                    pitch=Kestrel ? -44 : -68;
                    // One that swings would hold the door shut there, so it hangs level.
                    extension=!Hoisted ? 0 : (swing!=null ? High-Low : Folded-Low)/Span;
                    Fallback=pathBlocked=false;
                }
                else if(Hoisted)
                {
                    FitHoist();
                    // On her belly the sill is one step above the ground, and the stair
                    // has no room below it. It stays up, and the hatch opens without it.
                    if(pathBlocked && game.Local.Prone)
                    {
                        parked=true;
                        extension=hoist.Plan.stair.stowed-HoistLow;
                        Fallback=pathBlocked=false;
                    }
                }
                else if(Kestrel) FitKestrel();
                else FitToGround();
                // Terrain colliders can still be streaming at touchdown.
                retry=Time.time+.5f;
            }
            sampled=landed;
            if(!landed) Fallback=pathBlocked=parked=false;
            float goal=Requested && !pathBlocked ? 1 : 0;
            if(goal==0 && Occupied) return;
            if(Deployment==goal && !moved) return;
            Deployment=Mathf.MoveTowards(Deployment,goal,Time.deltaTime/(Moves ? 3.2f : Duration));
            Pose();
        }

        bool RoomForStairs()
        {
            if(!Kestrel) { FitToGround(); return !pathBlocked; }
            FitKestrel();
            return !pathBlocked && !Fallback;
        }

        void Pose()
        {
            if(Hoisted) { PoseHoist(); return; }
            if(Kestrel) { PoseKestrel(); return; }
            // Unfold the nested deck, slide the tongue, swing the rails upright,
            // then extend the risers. Reverse the same path on departure.
            float Phase(float start,float span) => Mathf.SmoothStep(0,1,(Deployment-start)/span);
            var tilt=Quaternion.AngleAxis(Mathf.Lerp(90,pitch,Phase(0,.84f)),Vector3.forward);
            float reach=extension*Phase(.27f,.61f);
            float fold=Parked ? 90 : 90*(1-Phase(.48f,.27f));
            float rise=Parked ? 0 : .314f*Phase(.75f,.25f);
            var slide=Vector3.right*reach;
            var root=tilt*bind;
            ramp.SetPositionAndRotation(Hinge,root);
            tongue.SetPositionAndRotation(Hinge+tilt*slide,root);
            deck.transform.SetPositionAndRotation(Hinge+tilt*new Vector3(.672f,-.018f,0),tilt);
            toe.transform.SetPositionAndRotation(Hinge+tilt*new Vector3(.856f+reach,-.033f,0),tilt);
            RampTip=Hinge+tilt*new Vector3(BaseLength+reach,-Sole,0);
            for(int i=0;i<4;i++)
            {
                int side=i<2 ? -1 : 1;
                bool outer=i%2==1;
                var pivot=new Vector3(outer?1.465f:.17f,.084f,side*.565f);
                var swing=Quaternion.AngleAxis(-side*fold,Vector3.right);
                var basePoint=Hinge+tilt*(pivot-swing*pivot+(outer?slide:Vector3.zero));
                var turn=tilt*swing;
                posts[i].SetPositionAndRotation(basePoint,turn*bind);
                grips[i].SetPositionAndRotation(basePoint+turn*(Vector3.up*rise),turn*bind);
                if(outer) continue;
                var rail=guards[i/2];
                float span=1.295f+reach, height=.506f+rise;
                rail.size=new(span+.052f,height+.058f,.058f);
                rail.transform.SetPositionAndRotation(Hinge+tilt*pivot+turn*new Vector3(span*.5f,height*.5f,0),turn);
            }
        }
    }
}
