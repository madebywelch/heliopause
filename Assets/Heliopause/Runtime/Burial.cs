using System;
using System.Collections.Generic;
using UnityEngine;

namespace Heliopause
{
    // Where the local ship lies in the ground. The streamed soil keeps out of
    // its cabin, for the eye and for the boots.
    [Unity.Scripting.LifecycleManagement.NoAutoStaticsCleanup]
    static class Wreck
    {
        static double east, height, north;
        static Quaternion inverse;
        static float reach;
        internal static bool Active { get; private set; }

        internal static void Lie(double e,double h,double n,Quaternion pose)
        {
            east=e; height=h; north=n;
            inverse=Quaternion.Inverse(pose);
            reach=HullForm.Current.reach;
            Active=true;
        }

        internal static void Clear() => Active=false;

        internal static bool Near(double x,double z,float side)
        {
            double dz=ImpactField.Wrap(north-z);
            return Active && east>x-reach && east<x+side+reach && dz>-reach && dz<side+reach;
        }

        static Vector3 Aboard(double x,float y,double z) => inverse*new Vector3((float)(x-east),(float)(y-height),(float)ImpactField.Wrap(z-north));
        internal static bool Inside(double x,float y,double z) => HullForm.Current.Inside(Aboard(x,y,z),.14f);
        // Where not even the ragged edge of the ground may stand.
        internal static bool Room(double x,float y,double z) => HullForm.Current.Room(Aboard(x,y,z));
    }

    // A hard crash goes into the ground, stays there, and can be broken loose.
    public sealed partial class ProximityFlight
    {
        // Closing speed at which the ground gives way. Slower arrivals keep the
        // gear, skid and tumble of a bad landing. A bow or a wing tip goes in
        // sooner than a level hull, whose belly spreads the load.
        internal const float PointSpeed=10, BellySpeed=16;
        // The one rule for dying in a crash. While the game is in testing the
        // pilot walks away from any of them. Hitting a star is a separate matter.
        internal static bool LethalCrashes { get; set; }
        internal const float SurvivableSpeed=35;
        static bool Kills(float speed) => LethalCrashes && speed>SurvivableSpeed;

        readonly GroundPlough soil=new();
        internal GroundPlough Soil => soil;
        internal bool Ploughing { get; private set; }
        // The hull is held by the ground around it, in whatever pose it stopped.
        internal bool Embedded { get; private set; }
        // Aboard another pilot's ship there is no solver and no hold, only a pose.
        // Its hull is in the ground where the ground stands above its skin.
        bool carried;
        internal bool Follows { get; private set; }
        internal bool InGround => Embedded || Ploughing && soil.Started || carried;
        // The hull moves through ground that has no hole for its cabin yet.
        internal bool Passing => Ploughing && soil.Started || Embedded && loosened || carried;
        // It is being pulled out, by this pilot or by the captain of the ship.
        internal bool Opening => Embedded ? loosened :
            carried && ImpactField.TryPress(OceanWorld.World,east,north,HullForm.Current.reach,out var press) && press.Opening;
        // The hull is tearing the ground open at this moment.
        internal bool Digging => Ploughing && soil.Touching || carried && Velocity.sqrMagnitude>100;
        internal float Buried { get; private set; }
        internal float BurialDepth { get; private set; }
        // Soil above the deck datum. Cameras outside have to start higher.
        internal float SurfaceRise { get; private set; }
        internal bool BrokeLoose { get; private set; }
        internal float Breakout { get; private set; }
        internal int Crashes { get; private set; }
        int blows;
        // Plating that has still to fold, one sheet after the other.
        int folds, folded;
        float foldDelay;
        // From the first hard contact until the wreck lies still, every touch
        // digs in again. Between two touches the ship flies as it always does.
        bool crashing;
        float hardest,foldSpeed;
        bool opened; // this crash has torn a hole in the hull
        // The hull comes to rest on the ground out of a shallow dent.
        bool toppling;
        float blowDelay;
        Quaternion impactPose;
        float energyLeft, leadingEnd, trailingEnd;
        bool endOn;

        // Per unit mass, twice the energy available to crush the hull. The
        // solver already brakes the ship, so this only limits repeated strikes.
        void ImpactLoad(Quaternion pose,Vector3 velocity)
        {
            impactPose=pose;
            energyLeft=velocity.sqrMagnitude;
            float axial=(Quaternion.Inverse(pose)*velocity.normalized).z;
            endOn=Mathf.Abs(axial)>.7f;
            if(!endOn) return;
            float fore=float.MinValue,aft=float.MaxValue;
            foreach(var face in HullForm.Current.skin)
            {
                fore=Mathf.Max(fore,face.point.z);
                aft=Mathf.Min(aft,face.point.z);
            }
            (leadingEnd,trailingEnd)=axial>0 ? (fore,aft) : (aft,fore);
        }

        // Outside the crush zone only a scrape remains, below glass crazing.
        float Crush(float z) => !endOn ? 1 :
            1-Mathf.SmoothStep(0,1,Mathf.InverseLerp(.16f,.33f,Mathf.InverseLerp(leadingEnd,trailingEnd,z)));

        // The pull has broken the soil loose, and the hole has slumped.
        bool loosened;
        Vector3 wayOut;
        (double x,double z,float reach) held;
        float drawn;
        // Dug out all round. Seconds since the soil in the hull's place was let go.
        float loose=-1;

        static Vector3 Heart => new(0,Fleet.Active.Heart,(LandingGear.Feet[0].z+LandingGear.Feet[2].z)*.5f);

        // Take over from the rigid contact when the ground would fail under the
        // hull within this step. Returns false to leave the step to normal flight.
        bool Plough(Expedition game,ref Vector3 v,Vector3 thrust,ShipMass mass,Quaternion prior,float dt)
        {
            if(Ploughing && soil.Started && Offshore)
            {
                // The skid has run out into the sea, and the water takes over.
                soil.Furrow(east,north,default,true);
                Ploughing=crashing=false;
            }
            // A pilot who has caught the ship again lands her. That is no part of the crash.
            if(crashing && (Offshore || game.Powered && (Clearance>30 && v.y>0 || Clearance>2 && v.sqrMagnitude<64))) crashing=false;
            if(!Ploughing || !soil.Started)
            {
                Ploughing=false;
                // A wreck that has touched down again is never left to slide on
                // the rigid contact, which finds no rest on a slope.
                if(Offshore || !(crashing && Clearance<.3f) && !Yields(prior,v,dt)) return false;
                soil.Begin();
                Ploughing=true;
                toppling=false;
                blows=0;
                blowDelay=0;
                if(!crashing) { hardest=foldSpeed=0; opened=false; }
            }
            var body=new GroundPlough.Body { east=east,height=altitudeMetres,north=north,
                pose=prior,velocity=v,spin=AngularVelocity };
            bool wasStarted=soil.Started;
            if(!wasStarted) body.pose=game.Rotation;
            bool stopped=soil.Advance(ref body,Heart,Fleet.Active.Inertia,thrust,mass.Kilograms,dt);
            // Still in the air. Let ordinary flight move the ship, which keeps
            // the controls live until the moment of contact.
            if(!soil.Started) return false;
            if(!wasStarted)
            {
                ImpactLoad(game.Rotation,v);
                Struck(game,body);
            }
            east=body.east;
            altitudeMetres=body.height;
            north=body.north;
            v=body.velocity;
            AngularVelocity=body.spin;
            Tumbling=true;
            HullRest=lifting=settling=false;
            quietTime=0;
            game.StopTurn(body.pose);
            Fell(game,body);
            Batter(game,body,dt);
            soil.Furrow(east,north,Around,false);
            Clearance=0;
            Impact=1;
            if(stopped || soil.Touching && soil.Clock>45) Bury(game,stopped);
            else if(soil.Idle>.6f)
            {
                // Off the far side of a crest. The crash goes on where it lands.
                soil.Furrow(east,north,default,true);
                Ploughing=false;
            }
            return true;
        }

        // Whether the ground below, or the ground that this step can reach, gives
        // way to the hull. A steep face ahead counts as much as the floor.
        bool Yields(Quaternion pose,Vector3 v,float dt)
        {
            float reach=HullForm.Current.reach;
            if(v.magnitude<(crashing?.3f:PointSpeed) || altitudeMetres-elevation>reach+160+Mathf.Max(0,-v.y*dt)) return false;
            var course=v.normalized;
            var up=pose*Vector3.up;
            for(int i=0;i<4;i++)
            {
                var p=v*(dt*i/3f)+course*(i>0?reach:0);
                double y=altitudeMetres+(i>0?v.y*dt*i/3f:Mathf.Min(0,v.y*dt));
                if(!OceanWorld.TryLand(east+p.x,north+p.z,out float deck,out var normal) || y>deck+reach+2) continue;
                float level=Mathf.Clamp01((Mathf.Abs(Vector3.Dot(up,normal))-.85f)/.12f);
                if(-Vector3.Dot(v,normal)>(crashing ? .3f : Mathf.Lerp(PointSpeed,BellySpeed,level))) return true;
            }
            return false;
        }

        void Struck(Expedition game,in GroundPlough.Body body)
        {
            if(!crashing)
            {
                Crashes++;
                game.Hands.Crash();
            }
            crashing=true;
            hardest=Mathf.Max(hardest,soil.EntrySpeed);
            HardLanding=true;
            ContactSpeed=soil.EntrySpeed;
            ImpactCount++;
            Contacts.Add(game,"Ground",Vector3.zero,soil.EntrySpeed);
            game.Manifest.Shock(soil.EntrySpeed,Time.time);
            game.weather.Crash.Strike(game,soil.EntrySpeed);
            if(Kills(soil.EntrySpeed)) game.CrashKilled();
        }

        // Turn the hardest contact of each step into a dent, a tear or a broken
        // pane. The blow moves on along the hull as it goes in.
        void Batter(Expedition game,in GroundPlough.Body body,float dt)
        {
            blowDelay-=dt;
            float speed=body.velocity.magnitude;
            // Each strut that shears has taken its share of the blow, so the next
            // one needs a harder one.
            if(game.GearDown)
                for(int i=0;i<4 && speed>HullDamage.ShearSpeed*(5-game.damage.LegsIntact);i++)
                {
                    if(!game.damage.LegIntact(i)) continue;
                    var foot=body.pose*LandingGear.Feet[i];
                    if(body.height+foot.y<soil.Top(body.east+foot.x,body.north+foot.z)-.1f)
                        game.damage.Contact(LandingGear.Feet[i],Quaternion.Inverse(body.pose)*Vector3.up,speed,i+2,cause:"plough impact");
                }
            var hit=soil.Worst;
            // Rolling onto another face loads it with the motion still left.
            if(Quaternion.Angle(impactPose,body.pose)>55) ImpactLoad(body.pose,body.velocity);
            float raw=hit.speed*soil.Matter.blow;
            float available=Mathf.Min(raw,Mathf.Sqrt(energyLeft));
            float severity=Mathf.Lerp(Mathf.Min(available,4),available,Crush(hit.point.z));
            if(blowDelay>0 || blows>=14 || severity<=2.5f || blows>0 && (hit.point-struck).sqrMagnitude<6) return;
            // A crash that is hard enough opens the hull once, where it touched. What follows
            // in the same crash has to be hard enough by itself.
            int holes=game.damage.LeakCount;
            bool tears=!opened && hit.speed>22.5f && severity>4;
            var inward=hit.inward;
            var at=Touched(game,body,hit.point,ref inward,tears);
            if(severity<=4) game.damage.Scrape(at,inward,severity);
            else
            {
                // Delayed folds come from the closing blow, never from the
                // speed along the wall of the furrow.
                if(hit.speed>foldSpeed)
                {
                    foldSpeed=hit.speed;
                    folded=0;
                    folds=(int)Mathf.Clamp((foldSpeed-18)/9,0,8);
                    foldDelay=.05f;
                }
                game.damage.Contact(at,inward,severity,0,tears ? true : null);
                energyLeft=Mathf.Max(0,energyLeft-severity*severity);
            }
            opened|=game.damage.LeakCount>holes;
            struck=hit.point;
            blowDelay=.05f;
            blows++;
            ImpactCount++;
        }

        // The hull that meets the ground is a grid of half metres, and its sides have one point
        // each, half way up. The place of the crash decides where in that cell the skin was
        // struck, nearer to the ground than to the sky. A tear looks further round for a place
        // with a room behind it. An engine or a wheel has none, but it is driven into the flank
        // beside it and opens that.
        Vector3 Touched(Expedition game,in GroundPlough.Body body,Vector3 point,ref Vector3 inward,bool tears)
        {
            const int Tries=16, Straight=5;
            int site=unchecked((int)Math.Floor(soil.Entry.east)*7+(int)Math.Floor(soil.Entry.north));
            var down=Quaternion.Inverse(body.pose)*Vector3.down;
            var struck=point;
            for(int i=0;i<(tears ? Tries : 1);i++)
            {
                float Luck(int k) => Rubble.Chance(OceanWorld.World,site,2000+2*Tries*blows+2*i+k)-.5f;
                var way=inward;
                if(i>=Straight && Fleet.Active.Walls is HullWalls walls) way=(walls.Inside(point)-point).normalized;
                if(way==Vector3.zero) break;
                bool side=Mathf.Abs(way.y)<.5f;
                var up=Vector3.ProjectOnPlane(side ? Vector3.up : Vector3.forward,way).normalized;
                float wide=HullForm.Cell*(1+.3f*i);
                var p=point+Vector3.Cross(up,way)*(wide*Luck(0))+up*((side ? Mathf.Max(1.3f,wide) : wide)*Luck(1));
                if(side) p+=.4f*Vector3.ProjectOnPlane(down,way);
                if(game.damage.Tears(p,way,out var skin)) { inward=way; return skin.Value; }
                if(i==0) struck=skin ?? point;
            }
            return struck;
        }

        // Trees in the way snap or go over. Rocks and soil were counted as ground.
        static void Fell(Expedition game,in GroundPlough.Body body)
        {
            float speed=body.velocity.magnitude;
            if(speed<1) return;
            var motion=Quaternion.Inverse(body.pose)*body.velocity;
            float reach=HullForm.Current.reach;
            int count=Physics.OverlapBoxNonAlloc(new(0,1,-1),new(6,3,reach),trees,Quaternion.identity,
                Physics.DefaultRaycastLayers,QueryTriggerInteraction.Ignore);
            for(int i=0;i<count;i++)
                if(trees[i].TryGetComponent<FloraTrunk>(out var trunk))
                    trunk.Strike(-motion/speed,speed,trees[i].bounds.center,motion);
        }
        [Unity.Scripting.LifecycleManagement.NoAutoStaticsCleanup] static readonly Collider[] trees=new Collider[64];

        // The bow stops and the rest of the hull runs up behind it. Sheets fold
        // where they can be seen, each with its own crack, for a moment after
        // the ship has come to rest. The place of the crash decides which.
        void Fold(Expedition game,float dt)
        {
            foldDelay-=dt;
            if(foldDelay>0) return;
            foldDelay=.07f;
            var skin=HullForm.Current.skin;
            int site=unchecked((int)Math.Floor(soil.Entry.east)*7+(int)Math.Floor(soil.Entry.north));
            // Some only dent and some tear off their ribs.
            float speed=Mathf.Clamp(.34f*foldSpeed,6,29)*Mathf.Lerp(.4f,1,Rubble.Chance(OceanWorld.World,site,1000+folded));
            for(int k=0;k<24;k++)
            {
                var s=skin[(int)(Rubble.Chance(OceanWorld.World,site,24*folded+k)*skin.Length)%skin.Length];
                float load=Crush(s.point.z);
                if(load*speed<=2) continue;
                var p=game.Rotation*s.point;
                if((game.Rotation*s.normal).y<-.2f || altitudeMetres+p.y<soil.Top(east+p.x,north+p.z)+.3f) continue;
                game.damage.Contact(s.point,-s.normal,speed*load,0,false);
                break;
            }
            folded++;
            folds--;
        }

        void Bury(Expedition game,bool still)
        {
            Ploughing=crashing=false;
            if(hardest>PointSpeed) game.sounds.Rested();
            game.damage.Soil(Line(game.Rotation,OldSurface(0,0),HullWound.Ground.Under(game)));
            var rest=Measure(game.Rotation,OldSurface);
            float level=(game.Rotation*Vector3.up).y;
            bool upright=level>.82f;
            soil.Furrow(east,north,rest,true);
            // The ground bears the hull, see GroundPlough. It also grips it, unless
            // the ship only lies on level ground in a dent and can lift straight off.
            bool gripped=!soil.Level || rest.share>=.10f || rest.depth>=2.2f || (upright ? level<.93f : rest.share>=.03f);
            if(still && gripped) Sink(game,rest);
            else Lie(game,rest);
        }

        // The ordinary contact takes over from here, over a dent of the same size.
        void Lie(Expedition game,in HullForm.Rest rest)
        {
            toppling=true;
            if(rest.depth>.3f)
            {
                float length=2*(rest.half-rest.width),radius=1.5f*rest.width,reach=1+rest.depth;
                var end=rest.centre+rest.axis*(.5f*length);
                ImpactField.Lay(OceanWorld.World,new GroundStroke(GroundStroke.Op.Pit,OceanWorld.World,east+end.x,ImpactField.Wrap(north+end.y),
                    rest.depth,radius,rest.axis,length,1,GroundStroke.Heap(rest.volume*soil.Matter.spoil,radius,length,reach),reach));
            }
            // A strut that the keel has already passed holds nothing up.
            if(game.GearDown)
                for(int i=0;i<4;i++)
                {
                    var foot=game.Rotation*LandingGear.Feet[i];
                    if(game.damage.LegIntact(i) && altitudeMetres+foot.y<soil.Top(east+foot.x,north+foot.z)-.6f)
                        game.damage.Contact(LandingGear.Feet[i],Quaternion.Inverse(game.Rotation)*Vector3.up,HullDamage.ShearSpeed+1,i+2,cause:"burial");
                }
        }

        void Sink(Expedition game,in HullForm.Rest rest)
        {
            var matter=soil.Matter;
            float reach=2.5f+1.15f*Mathf.Pow(rest.volume,1/3f);
            float length=Mathf.Max(0,2*(rest.half-rest.width));
            // The stroke ends where the hull lies deepest, so the hole keeps the slope of the way in.
            var axis=Vector2.Dot(rest.axis,Deepest(game.Rotation)-rest.centre)<0 ? -rest.axis : rest.axis;
            var centre=rest.centre+axis*(.5f*length);
            // Everything the hull pushed out stands round it, less the part that
            // was pressed into the pores of the soil.
            float swell=GroundStroke.Heap(rest.volume*matter.spoil,rest.width,length,reach,true);
            Wreck.Lie(east,altitudeMetres,north,game.Rotation);
            // A fully buried hull and its entry pit share the crown. A pit at
            // the same point replaces a press, so lay it first and keep both.
            if(rest.peak<2) Funnel(rest,matter);
            ImpactField.Lay(OceanWorld.World,new GroundStroke(GroundStroke.Op.Press,OceanWorld.World,
                east+centre.x,ImpactField.Wrap(north+centre.y),rest.depth,rest.width,axis,length,1,swell,reach));
            Hold(game.Rotation,rest);
            game.weather.Crash.Settle(game,rest.volume);
        }

        static Vector2 Deepest(Quaternion pose)
        {
            var low=Vector3.positiveInfinity;
            foreach(var s in HullForm.Current.skin) if(pose*s.point is var p && p.y<low.y) low=p;
            return new(low.x,low.z);
        }

        // A hull that has gone right under leaves the way it took half open, down
        // to the part of it that lies nearest to the sky.
        void Funnel(in HullForm.Rest rest,in GroundMatter matter)
        {
            double tipEast=east+rest.crown.x,tipNorth=north+rest.crown.y;
            var way=new Vector2((float)(tipEast-soil.Entry.east),(float)ImpactField.Wrap(tipNorth-soil.Entry.north));
            float run=Mathf.Min(way.magnitude,40),deep=Mathf.Max(1.2f,1.4f-rest.peak),radius=2.6f+.55f*deep,reach=2+.7f*deep;
            float volume=(1.1f*radius*radius+.6f*radius*run)*deep*matter.spoil;
            ImpactField.Lay(OceanWorld.World,new GroundStroke(GroundStroke.Op.Pit,OceanWorld.World,tipEast,ImpactField.Wrap(tipNorth),deep,radius,
                run>.1f?way.normalized:Vector2.right,run,.35f,GroundStroke.Heap(volume,radius,run,reach),reach));
        }

        // A moving hull could still turn over anything within its own reach.
        static HullForm.Rest Around => new() { axis=Vector2.right,half=HullForm.Current.reach,width=HullForm.Current.reach };

        void Hold(Quaternion pose,in HullForm.Rest rest)
        {
            ClearContact();
            HoldJets=Vector3.zero;
            Buried=rest.share;
            BurialDepth=rest.depth;
            Embedded=HullRest=true;
            Active=lifting=settling=Ploughing=BrokeLoose=loosened=false;
            Velocity=Vector3.zero;
            Clearance=CourseChange=liftStroke=Breakout=drawn=give=pull=0;
            // What tools did here before counts too, and is measured once more when
            // the banks round the hull have come to rest. A loaded save does the same.
            dugSeen=0;
            groundNormal=Vector3.up;
            wayOut=Escape(pose);
            held=(east+rest.centre.x,ImpactField.Wrap(north+rest.centre.y),rest.half+8);
            SurfaceRise=OceanWorld.TryGround(east,north,out float top) ? Mathf.Max(0,top-(float)altitudeMetres) : 0;
        }

        // A saved wreck, or one that another pilot left, in its own hole.
        internal void Restore(Quaternion pose)
        {
            // The ground now stands higher by what this hull pushed up. How deep it
            // lies was counted from the surface before that.
            held=(east,north,HullForm.Current.reach);
            var rest=Measure(pose,OwnSurface());
            if(rest.share<.002f) return;
            Hold(pose,rest);
            Wreck.Lie(east,altitudeMetres,north,pose);
            ImpactField.Refresh(OceanWorld.World,east,north,HullForm.Current.reach);
        }

        // Whether a hull lies in the ground, this one or another one at an offset.
        // A few dozen places all over the skin tell enough.
        internal bool Sunk(Quaternion pose,HullForm form,Vector3 at,Quaternion turn)
        {
            var middle=pose*at;
            if(!OceanWorld.TryLand(east+middle.x,north+middle.z,out float deck,out _) || altitudeMetres+middle.y>deck+form.reach) return false;
            for(int i=0;i<form.skin.Length;i+=17) if(SoilOver(pose,at+turn*form.skin[i].point)>.25f) return true;
            return false;
        }

        // Back aboard after a visit to another wreck.
        internal void Reclaim(Quaternion pose)
        {
            Wreck.Clear();
            if(Embedded) Restore(pose);
        }

        static HullDamage.ScourRecord Line(Quaternion pose,float level,int ground) =>
            new() { Up=(Quaternion.Inverse(pose)*Vector3.up).normalized,Height=level,Ground=ground };

        HullForm.Rest Measure(Quaternion pose,Func<float,float,float> level) => HullForm.Current.Settle(pose,level);
        float OldSurface(float x,float z) => soil.Top(east+x,north+z)-(float)altitudeMetres;
        float CurrentSurface(float x,float z) => (OceanWorld.TryFloor(east+x,north+z,out float y) ? y :
            OceanWorld.Height(east+x,north+z))-(float)altitudeMetres;

        // What the record says stands here. The tiles and the volume follow it by
        // some frames, and a hull measured against the old ones would lie too high.
        float Recorded(double x,double z,out float land)
        {
            if(!GroundLedger.Open(x,z))
                return land=OceanWorld.TryLand(x,z,out float deck,out _) ? deck+LandingGear.Feet[0].y : OceanWorld.Height(x,z);
            land=GroundLedger.Land(OceanWorld.World,x,z);
            return GroundLedger.Top(x,z,land);
        }

        // The same without the soil that this hull pushed up. Where somebody has
        // dug, that soil is gone or was never part of the floor. A hull on its way
        // out lies in the ground as that is now.
        Func<float,float,float> OwnSurface()
        {
            bool own=ImpactField.TryPress(OceanWorld.World,held.x,held.z,held.reach,out var press) && !press.Opening;
            // Asked for every layer of every column of the hull, which in a level
            // hull all lie above each other. One answer per quarter metre will do.
            var known=new Dictionary<(int,int),float>();
            return (x,z)=>
            {
                var cell=(Mathf.RoundToInt(x*4),Mathf.RoundToInt(z*4));
                if(known.TryGetValue(cell,out float level)) return level;
                x=cell.Item1*.25f;
                z=cell.Item2*.25f;
                float swell=0,ignored=0;
                level=Recorded(east+x,north+z,out float land);
                if(own && level>land-.05f) press.Sample(east+x,north+z,ref swell,ref ignored);
                return known[cell]=level-(float)altitudeMetres-swell;
            };
        }

        // Somebody digs at a ship that lies in the ground. The deck below it
        // carries it, and only soil against its sides and its back holds it. Once
        // that is cleared away it is a wreck on open ground like any other, which
        // settles, slides or falls into the hole below.
        void Undermine(Expedition game,float dt)
        {
            if(loose>=0)
            {
                // A guest waits for the host, and the colliders of the new ground
                // follow the record by some frames.
                loose+=dt;
                if(loose<.25f || loose<4 && (!DugGround.Idle || ImpactField.TryPress(OceanWorld.World,held.x,held.z,held.reach,out _))) return;
                loose=-1;
                Embedded=HullRest=loosened=false;
                Buried=BurialDepth=0;
                Active=toppling=Tumbling=true;
                Velocity=AngularVelocity=Vector3.zero;
                Clearance=0;
                return;
            }
            if(!GroundLedger.Stirred(ref dugSeen,east,north,HullForm.Current.reach+4)) return;
            float grip=Grip(game.Rotation);
            if(grip<=.25f)
            {
                Loosen(game);
                if(rift.Valid) ImpactField.Lay(OceanWorld.World,rift.Vacate(OceanWorld.World));
                whole=0;
                loose=0;
                return;
            }
            // How deep the hull lies takes milliseconds to measure, so only once
            // the banks have come to rest.
            if(dugSeen<GroundLedger.Current.shown) return;
            var rest=Measure(game.Rotation,OwnSurface());
            Buried=rest.share*grip;
            BurialDepth=rest.depth;
            SurfaceRise=Mathf.Max(0,Recorded(east,north,out _)-(float)altitudeMetres);
        }

        // How much of the soil that closed round the sides and the back of the
        // hull still lies against them. A hull on the floor of a pit was never in
        // the ground that somebody had taken away before.
        float Grip(Quaternion pose)
        {
            float all=0,touched=0;
            bool pit=ImpactField.TryPress(OceanWorld.World,held.x,held.z,held.reach,out var press,out float sunk) && Mathf.Abs(sunk)>.3f;
            var skin=HullForm.Current.skin;
            for(int i=0;i<skin.Length;i+=7)
            {
                var way=pose*skin[i].normal;
                var p=pose*skin[i].point+.25f*way;
                double x=east+p.x,z=north+p.z,y=altitudeMetres+p.y;
                float swell=0,ignored=0;
                if(pit) press.Sample(x,z,ref swell,ref ignored);
                // Close to the surface the clods decide whether soil touches.
                if(way.y<-.5f || GroundLedger.Land(OceanWorld.World,x,z)-(pit ? swell+sunk : 0)<y+.3f) continue;
                all+=skin[i].area;
                if(GroundLedger.Gap(x,y,z) is not float gap || gap<0) touched+=skin[i].area;
            }
            return all>0 ? touched/all : 1;
        }

        // Whichever end or side of the hull points most nearly at the sky.
        static Vector3 Escape(Quaternion pose)
        {
            var best=Vector3.up;
            float most=-1;
            ReadOnlySpan<Vector3> sides=stackalloc[]{Vector3.back,Vector3.forward,Vector3.up,Vector3.down};
            foreach(var axis in sides)
            {
                var way=pose*axis;
                if(way.y<=most) continue;
                most=way.y;
                best=way;
            }
            return best;
        }

        // The drives pull against the ground, and it holds. The strain grows until
        // something in the soil shears. She leaps a little and sinks back, each time
        // a little further out, and with the last heave the ground lets go of her.
        // Working the stick to and fro loosens it sooner. In the end she comes out in
        // one long pull along the hole that she made, and the soil follows.
        void Extract(Expedition game,Vector3 input,float dt,ShipMass mass)
        {
            Clearance=0;
            bool pulling=game.Powered && input.y>=0 && (input.y>0 || input.z>0 || game.Holding);
            pull=pulling ? (game.Boosting ? 1.7f : 1)*Mathf.Lerp(.3f,1,game.EngineSpool)*mass.AccelerationScale : 0;
            // The legs push as well, as long as they find ground.
            int bearing=game.Jacking ? Bearing(game) : 0;
            pull=Mathf.Max(pull,.2f*bearing);
            pulling|=bearing>0;
            if(pulling && !loosened) { loose=-1; Loosen(game); }
            Work(game,pulling,dt);
            if(pulling)
            {
                loose=-1;
                // A heavy ship works longer at it, but nobody waits for ever.
                float effort=game.EngineSpool>.55f || bearing>0 ? Mathf.Clamp(pull,.78f,1.7f) : pull;
                if(give<1)
                {
                    strain+=dt*effort*(1+.9f*worked)*heaves/Mathf.Lerp(.9f,5.6f,Stubborn);
                    if(strain>=1) Heave(game);
                    give=Mathf.Min(1,(heaved+Mathf.Clamp01(strain))/heaves);
                }
                else
                {
                    pulled+=dt;
                    float time=Mathf.Lerp(.9f,3.7f,Stubborn);
                    Breakout+=dt*Mathf.Sqrt(effort)*2*way/(time*time);
                    // Whatever the hull may still lean on, it does not hold her longer.
                    Breakout=Mathf.Min(Breakout,(2.4f+3*Mathf.Max(0,pulled-time))*way/time);
                }
            }
            // Eased off. She sinks back, and the soil settles against her again.
            else
            {
                strain=Mathf.MoveTowards(strain,0,dt*.8f);
                Breakout=Mathf.MoveTowards(Breakout,0,dt*(2+3*Breakout));
            }
            float before=slid;
            if(give<1)
            {
                // Hanging in the soil like on a stiff, wet spring.
                float goal=(pulling ? 1 : .45f)*rested+leap+.05f*strain*(pulling ? 1 : 0);
                leap*=Mathf.Exp(-dt*2.6f);
                for(float left=dt;left>0;left-=1f/120)
                {
                    float step=Mathf.Min(left,1f/120);
                    slide+=((goal-slid)*62-slide*8.5f)*step;
                    slid+=slide*step;
                }
                Breakout=0;
            }
            else slid+=Breakout*dt;
            var move=wayOut*(slid-before);
            east+=move.x;
            north+=move.z;
            altitudeMetres+=move.y;
            Velocity=move/dt;
            // Cameras outside ride on this, and the ground goes in steps.
            SurfaceRise=Mathf.Lerp(SurfaceRise,Mathf.Max(0,CurrentSurface(0,0)),1-Mathf.Exp(-3*dt));
            game.weather.Crash.Shed(game,Mathf.Abs(slid-before)/dt,dt);
            // Measured in one frame and laid in the next, so that no frame pays for both.
            Sag();
            slumped+=dt;
            bool rests=!pulling && Breakout<=0 && Mathf.Abs(slide)<.02f && leap<.01f && lean.sqrMagnitude<.0004f;
            if(slumped>=.2f || rests) Slump(game);
            if(rests)
            {
                // Clear of the ground there is nothing left to lie in.
                if(Buried<=.002f) { ComeFree(game,false); return; }
                Active=lifting=false;
                give=heaved/(float)heaves;
                strain=slide=0;
                Sag();
                Pack(game.Rotation);
                return;
            }
            // On her legs alone she comes no further than they reach. They carry her from here.
            // The soil runs in below her first, as when somebody has dug her out.
            if(give>=1 && game.EngineSpool<.3f)
            {
                next=null;
                if(whole>0) ImpactField.Lay(OceanWorld.World,rift.Vacate(OceanWorld.World));
                whole=give=pull=strain=Breakout=loose=0;
                Velocity=Vector3.zero;
                Active=lifting=false;
                return;
            }
            // Keep pulling until the hull clears the hole.
            drawn=Buried>.002f ? 0 : drawn+Breakout*dt;
            if(drawn>=3 || pulled>6) ComeFree(game,true);
        }

        // How hard the ground holds, from a scrape to a hull that went in to the wings.
        float Stubborn => Mathf.Clamp01(1.5f*grip+.045f*sunken-.06f);

        // Something in the ground has sheared.
        void Heave(Expedition game)
        {
            strain=0;
            heaved++;
            float share=heaved/(float)heaves,hard=Mathf.Lerp(.5f,1,Stubborn);
            rested+=hard*(.12f+.16f*share);
            leap=hard*(.30f+.50f*share)*(1+.35f*worked);
            slide+=1.8f*hard*share;
            // She does not come evenly on both sides.
            leanRate+=new Vector3(-3+2*Jolt(1),5*Jolt(2),9*Jolt(3))*(hard*(.6f+.6f*share));
            if(heaved<heaves) { game.weather.Crash.Heave(game,share*hard); return; }
            // It gives.
            pulled=0;
            Breakout=.6f*hard+.4f*Mathf.Max(0,slide);
            slide=leap=0;
            way=Mathf.Clamp(sunken/Mathf.Max(.35f,wayOut.y)-slid,2,30);
            game.weather.Crash.Burst(game,hard);
        }
        float Jolt(int k) => 2*Rubble.Chance(OceanWorld.World,Crashes*31+heaved,900+k)-1;

        // The hull leans with the stick as far as the soil lets it, and shivers
        // under the load of the engines.
        void Work(Expedition game,bool pulling,float dt)
        {
            float free=Mathf.Lerp(.55f,1.6f,give)*(pulling ? 1 : .3f);
            var stick=pulling && give<1 ? new Vector3(game.Torque.y,game.Torque.x,-game.RollTorque) : Vector3.zero;
            // Only moving it to and fro counts, not holding it over.
            worked=Mathf.Clamp01(worked*Mathf.Exp(-dt*1.3f)+5*dt*(stick-lastStick).magnitude);
            lastStick=Vector3.Lerp(lastStick,stick,1-Mathf.Exp(-dt*6));
            var goal=free*Vector3.Scale(new(2.6f,1.8f,3.2f),lastStick);
            for(float left=dt;left>0;left-=1f/120)
            {
                float step=Mathf.Min(left,1f/120);
                leanRate+=((goal-lean)*70-leanRate*7)*step;
                lean+=leanRate*step;
            }
            lean=Vector3.ClampMagnitude(lean,7);
            // The engines shake her, more the closer the ground is to giving way.
            float shiver=pulling ? (give<1 ? .035f+.10f*strain*strain : .05f)*Mathf.Clamp01(game.EngineSpool) : 0;
            tremble+=dt*11;
            var shake=shiver*new Vector3(Mathf.PerlinNoise(tremble,3)-.5f,Mathf.PerlinNoise(tremble,7)-.5f,1.6f*(Mathf.PerlinNoise(tremble,11)-.5f))*2;
            game.StopTurn(seat*Quaternion.Euler(lean+shake));
        }

        // Legs whose soles press on the ground from above.
        internal bool LegsBear(Expedition game) => Embedded && Bearing(game)>1;
        int Bearing(Expedition game)
        {
            if((game.Rotation*Vector3.up).y<.45f || Buried>.35f) return 0;
            int found=0;
            for(int i=0;i<4;i++)
                if(game.damage.LegIntact(i) && SoilOver(game.Rotation,LandingGear.Feet[i]+Vector3.up*LandingGear.Raised(i))>-.05f) found++;
            return found;
        }

        void Sag()
        {
            if(next is GroundStroke step && ImpactField.Lay(OceanWorld.World,step)!=ImpactField.Laid.Refused)
            {
                standing=step.op==GroundStroke.Op.Press ? step.enter : 0;
                if(step.op==GroundStroke.Op.Pit) whole=0;
            }
            next=null;
        }

        void ComeFree(Expedition game,bool rising)
        {
            next=null;
            if(whole>0) ImpactField.Lay(OceanWorld.World,rift.Vacate(OceanWorld.World));
            Embedded=HullRest=loosened=false;
            whole=give=pull=0;
            BrokeLoose=true;
            lifting=rising;
            Velocity=wayOut*Mathf.Min(Breakout,6);
            Breakout=0;
            if(!rising) { Velocity=Vector3.ClampMagnitude(Velocity,.4f); Active=toppling=true; return; }
            // The last soil lets go on one side first. She swings, and the pilot has to catch her.
            float hard=Mathf.Lerp(.35f,1,Stubborn);
            AngularVelocity=game.Rotation*new Vector3(-.06f,.20f*Jolt(5),.34f*Mathf.Sign(Jolt(6)))*hard;
            Tumbling=true;
            game.weather.Crash.Loose(game,hard);
        }

        // How hard the frame is worked while the ground still holds.
        internal float Straining => Jacked && !Embedded ? .3f : Embedded && Active ? Mathf.Clamp01(1.2f*pull)*(give<1 ? .35f+.65f*strain : .3f) : 0;
        internal float Given => give;
        internal float Holds => Stubborn;
        internal float Leaping => Mathf.Max(0,leap);
        float give, pull, grip, slumped, whole, standing;
        // The fight with the ground: metres out along the hole and their rate, where
        // she rests between two heaves, the strain on the soil, and what the stick has done.
        float slid, slide, rested, leap, strain, worked, pulled, way, sunken, tremble;
        int heaves=1, heaved;
        Quaternion seat;
        Vector3 lean, leanRate, lastStick;
        // The outline of the hull in the ground, for what breaks off round it.
        internal bool Rupture(out GroundStroke hole) { hole=rift; return Embedded && loosened && whole>0; }
        GroundStroke rift;
        GroundStroke? next;

        // The hull starts to move. The shader keeps the soil out of its cabin from
        // here on. What the hull held open is measured now, and the pit that it will
        // leave is as large as that and no larger.
        void Loosen(Expedition game)
        {
            loosened=true;
            Wreck.Clear();
            grip=Buried;
            sunken=BurialDepth;
            slumped=0;
            whole=0;
            seat=game.Rotation;
            lean=leanRate=lastStick=Vector3.zero;
            slid=slide=rested=leap=strain=worked=pulled=Breakout=0;
            heaves=Stubborn>.42f ? 3 : Stubborn>.12f ? 2 : 1;
            heaved=Mathf.Min(heaves-1,Mathf.FloorToInt(give*heaves));
            if(ImpactField.TryPress(OceanWorld.World,held.x,held.z,held.reach,out rift))
            {
                standing=rift.enter;
                if(!rift.Opening) rift=rift.Loosen(OceanWorld.World,Measure(game.Rotation,CurrentSurface).volume);
                whole=rift.Loose;
            }
            ImpactField.Refresh(OceanWorld.World,east,north,HullForm.Current.reach,true);
        }

        // The ground follows the hull. As much of it as the hull has come out of the
        // hole goes back in, less what still rides on the deck. The ground that sinks
        // sets more of the hull free, so each step goes a little beyond the difference.
        void Slump(Expedition game)
        {
            slumped=0;
            var rest=Measure(game.Rotation,CurrentSurface);
            Buried=rest.share;
            BurialDepth=rest.depth;
            if(whole<=0) return;
            float left=standing-1.3f*(standing-(rest.volume-game.weather.Crash.Load)/whole)-(standing>.95f ? .02f*give : 0);
            // A guest whose wishes pile up asks again with the next step.
            if(Buried<=.002f && standing<=.02f) next=rift.Vacate(OceanWorld.World);
            else if(left<standing-.012f) next=rift.Slump(OceanWorld.World,Mathf.Max(0,left));
        }

        // The pull was broken off, and the ship lies in its hole as it is now.
        void Pack(Quaternion pose)
        {
            loosened=false;
            seat=pose;
            // She lies higher now, so what tools cleared away here counts anew.
            dugSeen=0;
            Wreck.Lie(east,altitudeMetres,north,pose);
            ImpactField.Refresh(OceanWorld.World,east,north,HullForm.Current.reach);
        }

        internal bool TakeRelease()
        {
            // Announce release once the swing is over.
            bool loose=BrokeLoose && !Tumbling;
            BrokeLoose&=!loose;
            return loose;
        }

        // How far the soil stands above a point of the hull, in metres. Negative
        // when the point is in the open air.
        internal float SoilOver(Quaternion pose,Vector3 point)
        {
            var p=pose*point;
            return CurrentSurface(p.x,p.z)-p.y;
        }

        // The same for the eye. Ground that has just given way is seen on its way down.
        internal float SoilSeen(Quaternion pose,Vector3 point)
        {
            var p=pose*point;
            return CurrentSurface(p.x,p.z)+Mathf.Max(0,IslandStream.Late(east+p.x,north+p.z))-p.y;
        }

        void Unearth()
        {
            if(Embedded) Wreck.Clear();
            Embedded=Ploughing=BrokeLoose=toppling=crashing=loosened=carried=false;
            loose=-1;
            folds=0;
            Buried=BurialDepth=SurfaceRise=Breakout=give=pull=strain=leap=0;
        }
    }
}
