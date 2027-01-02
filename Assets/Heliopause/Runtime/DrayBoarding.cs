using UnityEngine;

namespace Heliopause
{
    // The door of a hull with a plan and the ladder under it. The door is a plug: it
    // comes out of its seal and then runs along the hull. The ladder follows the door
    // and the ground, so nobody has to think of it: down while the door is open and
    // there is room for it, shorter while the ship sinks, away when the door shuts.
    public sealed partial class BoardingSteps
    {
        const float PlugOut=.135f, PlugAft=1.24f;
        // Seconds for the rails, the ladder, and for a ladder that something has hit.
        const float RailTime=.45f, LeafTime=1.5f, DropTime=1.1f, Spring=.35f, Shy=1.5f;
        ShipRig hoist;
        BoardingLadder ladder;
        BoxCollider plugLeaf;
        TouchPlate panel;
        internal TouchPlate DoorPanel => panel;
        SillLamp sillLamp;
        TreadLamps treadLamps;
        float depth, struck;
        int sensed=-1;
        string Door => game.Hull.Air.Leaf(ShipAir.Control.Hatch);

        internal bool Hoisted => hoist!=null;
        bool Folding => Hoisted && !Laddered;
        internal bool Laddered => ladder!=null;
        internal bool WalkedThrough => Folding;
        internal BoardingLadder Ladder => ladder;
        // The one thing that everybody else asks: whether the way through the open door is
        // free. A stair has to be down for it. A ladder is never in it.
        internal bool Clear => Laddered || Deployment==1;

        void InitializeHoist(ShipRig rig)
        {
            hoist=rig;
            var door=rig.Leaf(Door);
            game.hatch=rig.Body(Door);
            game.seal=door;
            // Once it has slid away the plug is a plate beside the opening. The
            // seal is off then, as on every ship.
            plugLeaf=new GameObject("Crew door leaf").AddComponent<BoxCollider>();
            plugLeaf.transform.SetParent(game.hatch,false);
            plugLeaf.transform.localPosition=door.transform.localPosition;
            plugLeaf.size=door.size;
            // The Dray's inner wall collider stands 45 mm ahead of the glass. Clear
            // it at an angle without reaching across to the adjacent lamp plate.
            panel=game.Hull==ShipType.Dray ?
                new TouchPlate(rig.Root,rig.Plan.Door(Door).panels,Sign.Door,reach:.05f,width:.17f) : rig.Control(Door);
            if(rig.Plan.FoldingSteps)
            {
                deck=rig.Solid(rig.Plan.stair.body,"Steps");
                sillLamp=new SillLamp(rig.Root);
                treadLamps=new TreadLamps(rig.Works);
                (stairFoot,stairTop)=(rig.Plan.stair.foot,rig.Plan.stair.top);
                pitch=0;
                extension=-FoldLow/FoldSpan;
                Slide(0);
                PoseFold();
                return;
            }
            InitializeLadder(rig.Root);
        }

        void InitializeLadder(Transform root)
        {
            ladder=new BoardingLadder(root,game.Hull);
            pitch=extension=0;
            Deployment=0;
            RampTip=ladder.Tip;
            Slide(0);
        }

        void OnDestroy()
        {
            ladder?.Dispose();
            sillLamp?.Dispose();
            treadLamps?.Dispose();
            flight.Dispose();
        }

        // The ladder cannot bring anyone in or out. The line from the door does, as from
        // a wreck.
        internal bool Stranded => (Hoisted || Laddered) && Grounded && sampled && (Parked || Fallback);

        // Swift stays put with the door open, but digging can remove the
        // ground the steps were fitted to. Count any extra treads still out.
        internal bool BelowSteps(Vector3 feet,Vector3 up)
        {
            if(!Folding || !Grounded || Deployment!=1 || up.y<=0) return false;
            var bottom=extension>.9f ? game.ObservedHull.Side.Sill :
                flight.Count>0 ? Shoe(flight.Surface) : RampTip;
            return Vector3.Dot(bottom-feet,up)>SillStep;
        }

        internal bool StepGrip(Collider hit) => hit==deck || hit==flight.Surface;

        // The control beside the door, on either face of the wall, or its open leaf.
        internal bool IsSwitch(Collider hit) => panel?.Owns(hit)==true || hoist!=null && hit==plugLeaf;

        // Out of the seal first, then aft, in one stroke of the visible aperture.
        internal static Vector3 Plug(float stroke)
        {
            float aft=Mathf.Clamp01((stroke-.18f)/.82f);
            return new(-PlugOut*Mathf.Min(1,stroke/.18f),0,-PlugAft*aft*aft*(3-2*aft));
        }

        internal const float PlugClear=.98f;
        void SlidePlug(float t)
        {
            if(hoist.Works!=null) hoist.Open(Door,Mathf.SmoothStep(0,1,t));
            else game.hatch.localPosition=Plug(Mathf.SmoothStep(0,1,t));
            game.seal.enabled=t<PlugClear;
            plugLeaf.enabled=!game.seal.enabled;
            panel.Show(t,Folding && Deployment is >0 and <1);
        }

        // Rungs that somebody can take hold of now.
        internal bool LadderReady => Laddered && !Parked && !game.Lost && ladder.Rails==1 && game.HatchAperture>.9f;
        internal Rungway Rungs()
        {
            Feel();
            return ladder.Refresh(depth);
        }

        // Somebody stands in the open door or on the ladder.
        internal bool OnSill(Vector3 feet) => Laddered && game.HatchAperture>.9f && ladder.Holds(feet) && feet.y>ladder.Sill-.3f;
        internal bool OnLadder(Vector3 feet) => Laddered && ladder.Holds(feet);

        // A vehicle that runs into it pushes it up. It comes down when the way is free.
        internal bool Gives(Collider hit)
        {
            if(hit.name!=BoardingLadder.Name) return false;
            if(ladder?.Owns(hit)==true) struck=Shy;
            return true;
        }

        void Feel()
        {
            if(sensed==Time.frameCount) return;
            sensed=Time.frameCount;
            depth=game.InOrbit ? float.PositiveInfinity : ladder.Depth(8);
        }

        bool VehicleNear()
        {
            foreach(var vehicle in game.Vehicles)
                if(vehicle.Root && (vehicle.Root.position-ladder.Hinge+Vector3.up).sqrMagnitude<2.1f*2.1f) return true;
            return false;
        }

        void TickLadder(float dt)
        {
            if(dt<=0 || game.Lost) return;
            parked=Grounded && !Overturned && game.Local.Embedded && ((game.Rotation*Vector3.up).y<.8f || game.HatchCover>.25f);
            struck=Mathf.Max(0,struck-dt);
            if(struck>0 && VehicleNear()) struck=Mathf.Max(struck,.2f);
            bool open=game.HatchRequested && game.HatchAperture>.35f && !game.InOrbit && !Overturned && !Parked && game.Airspeed<Expedition.Brisk;
            // Nothing below it can have changed while it is away and the door is shut.
            if(open || ladder.Out>0 || !sampled || Time.time>=retry) { Feel(); retry=Time.time+.5f; }
            sampled=true;
            Fallback=Grounded && !ladder.CanLand(depth);
            bool room=struck<=0 && ladder.Room(depth);
            // Slide the grips home during the last part of the lift, before the plug seals.
            // Kestrel's leaf shares this stroke and closes after them.
            float stroke=Kestrel ? LeafTime : RailTime;
            bool grips=open || ladder.Out*DropTime>(Kestrel ? (1-BoardingLadder.Leaf)*LeafTime : RailTime);
            float rails=Mathf.MoveTowards(ladder.Rails,grips ? 1 : 0,dt/stroke);
            // Heron's plug travels across the forward grip. Only draw it out once the leaf clears the jamb.
            if(game.Hull==ShipType.Heron) rails=Mathf.Min(rails,Mathf.InverseLerp(.98f,1,game.HatchAperture));
            float way=Mathf.MoveTowards(ladder.Out,open && room && ladder.Rails>(Kestrel ? .99f : .6f) ? 1 : 0,dt/(open && !room ? Spring : DropTime));
            // It gives way to the ground at once and follows it down at its own pace.
            float most=Mathf.Clamp(depth-BoardingLadder.Length,0,ladder.Full);
            float reach=way<1 || most<ladder.Reach ? most : Mathf.MoveTowards(ladder.Reach,most,1.3f*dt);
            if(way<1 && ladder.Out==1) reach=ladder.Reach;
            else if(way<ladder.Out) reach=Mathf.Min(ladder.Reach,most);
            Set(rails,way,reach);
        }

        // Three numbers that friends get as well: the rails, the ladder and its length.
        void Set(float rails,float way,float reach)
        {
            (pitch,Deployment,extension)=(rails,way,reach);
            ladder.Pose(rails,way,reach);
            RampTip=ladder.Tip;
        }

        // Swift has two treads that fold into the belly, then lower until they touch
        // ground. An extension beyond .9 means there is no room to unfold.
        const float FoldLow=-.10f, FoldHigh=.24f, FoldSpan=.5f, FoldAway=.97f;
        // The door is free to open, but the treads stay in the belly.
        internal static bool Treadless(float deployment,float extension) => deployment==1 && extension>.9f;
        internal static bool TreadsDown(float deployment,float extension) => deployment==1 && extension<=.9f;
        Vector3 stairFoot,stairTop;
        float posed=float.PositiveInfinity;
        int Out => game.Hull.Entry.Out;

        // The treads stand too steep for the walking capsule. Whoever sets foot
        // on them climbs by the same sweep as on a banked hull.
        bool OwnFlight(Vector3 feet) => Folding && Deployment==1 && OnFlight(game.ObservedHull,feet) &&
            extension<=.9f && feet.y<.2f && feet.y>stairFoot.y-.8f;

        // A visitor can reach another Swift on foot without swapping decks.
        // Only nearby, solid flights participate in the steep stair sweep.
        internal readonly System.Collections.Generic.Dictionary<Collider,(Transform root,ShipType ship)> visiting=new();

        bool VisitingFlight(Vector3 feet,bool sill)
        {
            foreach(var (shape,at) in visiting)
            {
                if(!shape || !shape.enabled || !shape.gameObject.activeInHierarchy) continue;
                var local=at.root.InverseTransformPoint(feet);
                if(local.y>=.2f || !OnFlight(at.ship,local)) continue;
                var stair=ShipPlan.Load(at.ship.Plan).stair;
                if(local.y>stair.foot.y-.8f && (!sill || local.x*at.ship.Entry.Out<Mathf.Abs(stair.top.x)+.35f)) return true;
            }
            return false;
        }

        // With both treads folded against a bank, use the same swept capsule
        // at the exposed sill. The walking surface itself stays disabled.
        internal bool BareSill(Vector3 feet) => Folding && extension>.9f && game.Hull==ShipType.Swift &&
            Grounded && game.Crew?.Visiting!=true && game.HatchAperture>.98f &&
            (game.Rotation*Vector3.up).y>.93f && feet.y<.2f && OnFlight(game.Hull,feet);

        internal bool Steep(Vector3 feet) => OwnFlight(feet) || BareSill(feet) || VisitingFlight(feet,false);

        // Beside the hull, over the treads or just before them.
        internal static bool OnFlight(ShipType ship,Vector3 feet)
        {
            if(ship.Plan==null || Mathf.Abs(feet.z-ship.Entry.Z)>=.62f) return false;
            var plan=ShipPlan.Load(ship.Plan);
            if(!plan.FoldingSteps) return false;
            float x=feet.x*ship.Entry.Out;
            // Keep the same sweep until the heel clears the upper edge. Switching
            // controller on the rounded edge brakes the pilot against the sill.
            float end=Mathf.Abs(plan.stair.foot.x);
            return x>ship.Entry.Inside && x<end+.75f;
        }

        // Where the ground falls away the stair hangs lower than its parked place,
        // and its top tread up to 0.37 m under the sill. That is one long step.
        internal const float SillStep=.45f;
        internal bool AtSill(Vector3 feet) => OwnFlight(feet) && feet.x*Out<Mathf.Abs(stairTop.x)+.35f || VisitingFlight(feet,true);

        bool HoistSweep(Vector3 feet) => Mathf.Abs(feet.z-stairFoot.z)<.85f && feet.x*Out>game.Hull.Entry.Seal-.11f && feet.x*Out<Mathf.Abs(stairFoot.x)+.55f;

        internal bool ReachHoist(Ray ray,float clear) => Grounded && !game.SideHatchOpen && !CanOpen &&
            ray.direction.x*Out<-.25f && ray.origin.x*Out>game.Hull.Entry.Seal+.49f &&
            new Bounds(new((game.Hull.Entry.Seal+.44f)*Out,.7f,stairFoot.z),new(1.1f,2.7f,1.6f)).IntersectRay(ray,out float d) && d>0 && d<clear;

        internal static void Fold(ShipRig rig,float deployment,float extension,bool lowering,BoxCollider slope)
        {
            float shown=extension>.9f ? 0 : Mathf.SmoothStep(0,1,deployment);
            // They only fold from their own height, and find that of the ground last.
            rig.Works.Send("steps lift",0,(FoldLow+extension*FoldSpan)*Mathf.InverseLerp(.85f,1,shown));
            rig.Works.Send("steps",lowering ? 0 : 1,1-shown/.85f);
            // The smooth walking surface follows lift only. Folding away the
            // metal treads must also remove that surface from the air.
            if(slope) slope.enabled=deployment==1 && extension<=.9f;
        }

        bool FoldHits(float lift)
        {
            var frame=deck.transform;
            var toe=stairFoot+new Vector3(-.02f*Out,.07f,0);
            var rise=Vector3.up*lift;
            return HitsGround(hoist.Root.TransformPoint(frame.localPosition+rise),deck.size*.5f,hoist.Root.rotation*frame.localRotation) ||
                HitsGround(hoist.Root.TransformPoint(toe+rise),new(.16f,.06f,.42f),hoist.Root.rotation);
        }

        void FitFold()
        {
            Physics.SyncTransforms();
            Fallback=pathBlocked=false;
            if(FoldHits(FoldHigh))
            {
                // The bank is already at the sill. Allow the door to open.
                parked=true;
                extension=FoldAway;
                return;
            }
            float low=FoldLow, high=FoldHigh;
            bool supported=FoldHits(low);
            if(supported)
                for(int i=0;i<12;i++)
                {
                    float middle=(low+high)*.5f;
                    if(FoldHits(middle)) low=middle;
                    else high=middle;
                }
            else high=low;
            extension=(high-FoldLow)/FoldSpan;
            // Exhausting the lift does not imply a missing step. Measure the
            // remaining drop at the foot, even at full extension.
            Fallback=HoistDrop(stairFoot+Vector3.up*high)>.2f;
        }

        float HoistDrop(Vector3 foot) => Gap(foot,Quaternion.identity,hits,.12f*Out);

        void PoseFold()
        {
            Fold(hoist,Deployment,extension,Deployment==1 || Deployment>posed,deck);
            posed=Deployment;
            RampTip=stairFoot+Vector3.up*(FoldLow+extension*FoldSpan);
        }

        // Centre, direction and half length of the treads or rungs, for the plants below.
        internal (Vector3 center,Vector3 run,float half) HoistFlight
        {
            get
            {
                if(Folding)
                {
                    var axis=deck.transform.right;
                    var center=deck.transform.TransformPoint(deck.center);
                    // FloraPress clears upwards from this plane. The back of
                    // Swift's upper tread sits 248 mm below the walking slope.
                    if(game.ObservedHull==ShipType.Swift) center-=deck.transform.up*.27f;
                    return (center,axis.y>0 ? -axis : axis,deck.size.x*.5f);
                }
                float half=.5f*Mathf.Max(.2f,ladder.Hinge.y-ladder.Tip.y);
                var run=new Vector3(.02f*game.Hull.Entry.Out,-1,0).normalized;
                return (ladder.Hinge+run*half,run,half);
            }
        }
    }
}
