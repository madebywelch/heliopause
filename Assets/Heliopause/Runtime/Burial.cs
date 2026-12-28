using System;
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

        internal static bool Inside(double x,float y,double z) => HullForm.Current.Inside(
            inverse*new Vector3((float)(x-east),(float)(y-height),(float)ImpactField.Wrap(z-north)),.14f);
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
        float hardest;
        // The hull comes to rest on the ground out of a shallow dent.
        bool toppling;
        float blowDelay;
        // The pull has broken the soil loose, and the hole has slumped.
        bool loosened;
        Vector3 wayOut;
        (double x,double z,float reach) held;
        float drawn;

        // Principal moments per kilogram, the same ones that contact uses.
        static Vector3 Inertia => Fleet.Active==ShipType.Sounder ? new(95,102,14) : Fleet.Active.Inertia;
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
            if(crashing && (Offshore || Clearance>30 && v.y>0 && game.Powered)) crashing=false;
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
                if(!crashing) hardest=0;
            }
            var body=new GroundPlough.Body { east=east,height=altitudeMetres,north=north,
                pose=prior,velocity=v,spin=AngularVelocity };
            bool wasStarted=soil.Started;
            if(!wasStarted) body.pose=game.Rotation;
            bool stopped=soil.Advance(ref body,Heart,Inertia,thrust,mass.Kilograms,dt);
            // Still in the air. Let ordinary flight move the ship, which keeps
            // the controls live until the moment of contact.
            if(!soil.Started) return false;
            if(!wasStarted) Struck(game,body);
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
            if(!crashing) Crashes++;
            crashing=true;
            if(soil.EntrySpeed>hardest)
            {
                hardest=soil.EntrySpeed;
                folded=0;
                folds=(int)Mathf.Clamp((hardest-18)/9,0,8);
                foldDelay=.05f;
            }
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
                        game.damage.Contact(LandingGear.Feet[i],Quaternion.Inverse(body.pose)*Vector3.up,speed,i+2);
                }
            var hit=soil.Worst;
            float severity=hit.speed*soil.Matter.blow;
            if(blowDelay>0 || blows>=14 || severity<=2.5f || blows>0 && (hit.point-struck).sqrMagnitude<6) return;
            game.damage.Contact(hit.point,hit.inward,severity,0);
            struck=hit.point;
            blowDelay=.05f;
            blows++;
            ImpactCount++;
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
            float speed=Mathf.Clamp(.34f*hardest,6,29)*Mathf.Lerp(.4f,1,Rubble.Chance(OceanWorld.World,site,1000+folded));
            for(int k=0;k<24;k++)
            {
                var s=skin[(int)(Rubble.Chance(OceanWorld.World,site,24*folded+k)*skin.Length)%skin.Length];
                var p=game.Rotation*s.point;
                if((game.Rotation*s.normal).y<-.2f || altitudeMetres+p.y<soil.Top(east+p.x,north+p.z)+.3f) continue;
                game.damage.Contact(s.point,-s.normal,speed,0);
                break;
            }
            folded++;
            folds--;
        }

        void Bury(Expedition game,bool still)
        {
            Ploughing=crashing=false;
            game.damage.Soil(Line(game.Rotation,OldSurface(0,0),HullWound.Ground.Under(game)));
            var rest=Measure(game.Rotation,OldSurface);
            float level=(game.Rotation*Vector3.up).y;
            bool upright=level>.82f;
            if(hardest>25) game.damage.RackHatch();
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
                        game.damage.Contact(LandingGear.Feet[i],Quaternion.Inverse(game.Rotation)*Vector3.up,HullDamage.ShearSpeed+1,i+2);
                }
        }

        void Sink(Expedition game,in HullForm.Rest rest)
        {
            var matter=soil.Matter;
            float reach=2.5f+1.15f*Mathf.Pow(rest.volume,1/3f);
            float length=Mathf.Max(0,2*(rest.half-rest.width));
            var centre=rest.centre+rest.axis*(.5f*length);
            // Everything the hull pushed out stands round it, less the part that
            // was pressed into the pores of the soil.
            float swell=GroundStroke.Heap(rest.volume*matter.spoil,rest.width,length,reach,true);
            Wreck.Lie(east,altitudeMetres,north,game.Rotation);
            ImpactField.Lay(OceanWorld.World,new GroundStroke(GroundStroke.Op.Press,OceanWorld.World,
                east+centre.x,ImpactField.Wrap(north+centre.y),rest.depth,rest.width,rest.axis,length,1,swell,reach));
            if(rest.peak<2) Funnel(rest,matter);
            Hold(game.Rotation,rest);
            game.weather.Crash.Settle(game,rest.volume);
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
            ResetTrim();
            Buried=rest.share;
            BurialDepth=rest.depth;
            Embedded=HullRest=true;
            Active=lifting=settling=Ploughing=BrokeLoose=loosened=false;
            Velocity=Vector3.zero;
            Clearance=CourseChange=liftStroke=Breakout=drawn=0;
            HoldNormal=groundNormal=Vector3.up;
            wayOut=Escape(pose);
            held=(east+rest.centre.x,ImpactField.Wrap(north+rest.centre.y),rest.half+8);
            SurfaceRise=OceanWorld.TryGround(east,north,out float top) ? Mathf.Max(0,top-(float)altitudeMetres) : 0;
        }

        // A saved wreck, or one that another pilot left, in its own hole.
        internal void Restore(Quaternion pose)
        {
            // The ground now stands higher by what this hull pushed up. How deep it
            // lies was counted from the surface before that.
            bool own=ImpactField.TryPress(OceanWorld.World,east,north,HullForm.Current.reach,out var press);
            var rest=Measure(pose,(x,z)=>
            {
                float swell=0,ignored=0;
                if(own) press.Sample(east+x,north+z,ref swell,ref ignored);
                return CurrentSurface(x,z)-swell;
            });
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

        // The drives pull the hull back along the hole it made. Soil gives way
        // slowly at first and then runs off as more of the ship comes clear.
        void Extract(Expedition game,Vector3 input,float dt,ShipMass mass)
        {
            Clearance=0;
            if(!game.Powered || input.y<0 || input.y==0 && input.z<=0 && !game.Holding)
            {
                // Eased off. The loose soil settles against the hull again.
                Breakout=Mathf.MoveTowards(Breakout,0,dt*4);
                liftStroke=0;
                Velocity=Vector3.zero;
                if(Breakout>0) return;
                Active=lifting=false;
                if(loosened) Pack(game.Rotation);
                return;
            }
            liftStroke=Mathf.Min(1,liftStroke+dt*Mathf.Lerp(.45f,1,game.EngineSpool)/(.9f+2.4f*Buried));
            if(liftStroke<1) return;
            if(!loosened) Loosen();
            float pull=(game.Boosting ? 7 : 4.5f)*mass.AccelerationScale/(1+3*Buried);
            Breakout=Mathf.MoveTowards(Breakout,2+7*(1-Buried),pull*dt);
            var move=wayOut*(Breakout*dt);
            east+=move.x;
            north+=move.z;
            altitudeMetres+=move.y;
            Velocity=wayOut*Breakout;
            var rest=Measure(game.Rotation,CurrentSurface);
            Buried=rest.share;
            BurialDepth=rest.depth;
            SurfaceRise=Mathf.Max(0,CurrentSurface(0,0));
            game.weather.Crash.Shed(game,Breakout,dt);
            // Keep pulling until the hull can swing level over the hole.
            drawn=rest.share>.002f ? 0 : drawn+Breakout*dt;
            if(drawn<4) return;
            Embedded=HullRest=loosened=false;
            BrokeLoose=true;
            lifting=true;
        }

        // The hull starts to move. The soil slumps into a hole with a floor, and
        // the shader keeps it out of the moving cabin.
        void Loosen()
        {
            loosened=true;
            Wreck.Clear();
            if(ImpactField.TryPress(OceanWorld.World,held.x,held.z,held.reach,out var press))
            {
                float around=ImpactField.Sample(press.east,press.north),own=0,ignored=0;
                press.Sample(press.east,press.north,ref own,ref ignored);
                ImpactField.Lay(OceanWorld.World,press.Vacate(OceanWorld.World,Mathf.Max(0,own-around)));
            }
            ImpactField.Refresh(OceanWorld.World,east,north,HullForm.Current.reach);
        }

        // The pull was broken off, and the ship lies in its hole as it is now.
        void Pack(Quaternion pose)
        {
            loosened=false;
            Wreck.Lie(east,altitudeMetres,north,pose);
            ImpactField.Refresh(OceanWorld.World,east,north,HullForm.Current.reach);
        }

        internal bool TakeRelease()
        {
            bool loose=BrokeLoose;
            BrokeLoose=false;
            return loose;
        }

        // How far the soil stands above a point of the hull, in metres. Negative
        // when the point is in the open air.
        internal float SoilOver(Quaternion pose,Vector3 point)
        {
            var p=pose*point;
            return CurrentSurface(p.x,p.z)-p.y;
        }

        // A crew that cannot open a hatch digs. The slope starts at the sill and
        // comes up to the surface, away from the hull. How the ship lies decides
        // whether the sill or the head of the hatch is the deeper of the two.
        internal bool DigOut(Quaternion pose,Vector3 sill,Vector3 outward)
        {
            var head=sill+Vector3.up*1.9f;
            float deep=Mathf.Max(SoilOver(pose,sill),SoilOver(pose,head));
            if(deep<=0) return false;
            var p=pose*(.5f*(sill+head));
            var way=pose*outward;
            var flat=new Vector2(way.x,way.z);
            flat=flat.sqrMagnitude>.01f ? flat.normalized : Vector2.right;
            float run=2+1.5f*deep;
            var far=new Vector2(p.x,p.z)+flat*.8f;
            // The stroke ends at the sill, its deepest point, and starts outside.
            return ImpactField.Lay(OceanWorld.World,new GroundStroke(GroundStroke.Op.Pit,OceanWorld.World,
                east+far.x,ImpactField.Wrap(north+far.y),deep+.5f,2.4f+.38f*deep,-flat,run,.10f,
                .10f*deep,2+.6f*deep))!=ImpactField.Laid.Refused;
        }

        void Unearth()
        {
            if(Embedded) Wreck.Clear();
            Embedded=Ploughing=BrokeLoose=toppling=crashing=loosened=carried=false;
            folds=0;
            Buried=BurialDepth=SurfaceRise=Breakout=0;
        }
    }
}
