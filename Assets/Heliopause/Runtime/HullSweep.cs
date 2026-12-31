using UnityEngine;

namespace Heliopause
{
    // Sweep from the previous physics pose, including the arc described by each
    // end of the ship during a turn. The site moves only after this query.
    public sealed class HullSweep
    {
        // Stations in hull metres. The outboard sections are also the walking
        // colliders so the same gap stays open beside the boarding stair.
        static Bounds Section(float left,float right,float keel,float crown,float aft,float fore)
        {
            var b=new Bounds();
            b.SetMinMax(new(left,keel,aft),new(right,crown,fore));
            return b;
        }

        static readonly Bounds[] hull={
            // Recess the starboard observation bay to the glass surface. Its
            // surrounding ribs, upper rail and lower sill still intercept rocks.
            Section(-2.24f,2.24f,-.63f,2.95f,-5.46f,-2.0f),
            Section(-2.24f,2.24f,-.63f,2.95f,.35f,3.94f),
            Section(-2.24f,2.05f,-.63f,.86f,-2.0f,.35f),
            Section(-2.24f,2.05f,1.99f,2.95f,-2.0f,.35f),
            Section(-1.60f,1.60f,2.70f,3.12f,-4.80f,3.34f),
            Section(-2.16f,2.16f,-.48f,2.96f,-6.65f,-5.4f),
            Section(-1.38f,1.38f,-.15f,2.71f,-7.50f,-6.5f),
            Section(-2.03f,2.03f,-.49f,2.76f,3.83f,4.37f),
            Section(-1.98f,1.98f,-.36f,1.08f,4.36f,5.18f),
            Section(-1.98f,1.98f,-.27f,1.04f,5.17f,5.79f),
            Section(-1.77f,1.77f,.06f,1.08f,5.78f,6.47f),
            Section(-1.31f,1.31f,.26f,.99f,6.41f,7.15f)
        };

        static readonly Bounds observation=Section(-2.24f,1.949f,.86f,1.99f,-2f,.35f);

        static Bounds[] Mirrored(params Bounds[] half)
        {
            int count=half.Length;
            System.Array.Resize(ref half,count*2);
            for(int i=0;i<count;i++)
            {
                var b=half[i];
                b.center=Vector3.Reflect(b.center,Vector3.right);
                half[count+i]=b;
            }
            return half;
        }

        static readonly Bounds[] fairings=Mirrored(
            // Taper the chines into the canopy. Leave the opening between
            // these and the rear shoulders clear for the hatch and its rails.
            Section(1.97f,3.36f,-.20f,.71f,-2.44f,.40f),
            Section(1.93f,3.19f,-.20f,1.07f,.39f,1.84f),
            Section(1.88f,2.99f,-.17f,1.15f,1.83f,3.06f),
            Section(1.78f,2.65f,.02f,1.13f,3.05f,3.97f),
            Section(1.66f,2.34f,.14f,1.10f,3.96f,4.95f),
            Section(1.97f,2.24f,.42f,2.16f,1.59f,2.76f),
            Section(1.88f,3.14f,-.02f,2.59f,-4.76f,-4.33f),
            Section(1.90f,3.49f,-.27f,2.60f,-5.62f,-4.75f),
            Section(1.30f,3.77f,-.24f,2.70f,-6.97f,-5.61f),
            Section(.75f,3.80f,.38f,2.53f,-7.92f,-6.95f),
            Section(1.18f,3.62f,1.61f,2.08f,-8.07f,-7.91f),
            Section(1.52f,2.27f,2.06f,3.01f,-5.62f,-4.24f),
            Section(1.64f,2.61f,2.12f,3.25f,-7.57f,-5.49f),
            // The four fixed exhaust bells project past the swept shoulders.
            Section(DriveLayout.Inner-.49f,DriveLayout.Inner+.49f,.65f,1.62f,-8.30f,-6.99f),
            Section(DriveLayout.Outer-.49f,DriveLayout.Outer+.49f,.65f,1.62f,-8.30f,-6.99f)
        );
        public static System.ReadOnlySpan<Bounds> Fairings => Kestrel.Active ? KestrelHull.Fairings : fairings;
        internal static System.ReadOnlySpan<Bounds> Hull => Kestrel.Active ? KestrelHull.Hull : hull;

        // A sharp crest can sit wholly between the landing stations. Sweep
        // the underside at its actual depths, leaving the stair opening clear.
        static readonly Bounds[] underside={
            Section(-1.43f,1.43f,-.49f,-.45f,-5.40f,3.94f),
            Section(-1.98f,1.98f,-.26f,-.22f,-6.31f,4.37f),
            Section(-3.21f,-1.97f,-.10f,-.06f,-2.44f,1.84f),
            Section(1.97f,3.21f,-.10f,-.06f,-2.44f,1.84f),
            Section(1.97f,2.31f,-.18f,-.14f,-3.94f,-2.7f),
            // The lift bells hang lower than the outer drive shoulders.
            // A single box here props up a ship with a sheared aft strut.
            Section(-2.81f,-1.97f,-.24f,-.20f,-6.17f,-5.19f),
            Section(1.97f,2.81f,-.24f,-.20f,-6.17f,-5.19f),
            Section(-3.40f,-1.97f,-.12f,-.08f,-5.94f,-4.76f),
            Section(1.97f,3.40f,-.12f,-.08f,-5.94f,-4.76f)
        };

        readonly LandingSupport support=new();
        internal readonly HullTimber Timber=new();
        int sampledMask=-1;
        bool fitted,keelRest;
        // What each shoe met at the start of the step, a boulder included. The
        // published ground that is read after the move has no stones in it.
        readonly float[] tread=new float[4];
        float timberLevel=float.NegativeInfinity;
        Vector3 timberPoint;
        Quaternion sampledPose;
        Vector3 sampledPosition;

        internal static int Supports(Expedition game)
        {
            // On their way in or out the legs carry as far as they reach.
            if(!game.GearDown && !game.Jacking) return 0;
            int mask=0;
            for(int i=0;i<4;i++)
                if(game.damage.LegIntact(i)) mask|=1<<i;
            return mask;
        }

        // A nearly vertical tail can touch before the deck datum crosses
        // the ordinary suspension sampling band.
        static float SweepRadius => Fleet.Active.Reach;
        static float SupportRange => Mathf.Max(12,SweepRadius);

        public bool SupportChanged(Expedition game)
        {
            if(!fitted || sampledMask!=Supports(game)) return true;
            var shift=sampledPosition-game.Local.Position;
            return shift.sqrMagnitude>.000025f || Quaternion.Angle(sampledPose,game.Rotation)>.15f;
        }

        // The colliders still represent the start of the step. Cast through
        // that frame even when testing the translated, rotated end pose.
        Quaternion terrainPose;
        double terrainEast,terrainNorth;
        float terrainHeight,terrainElevation;

        float Deck(double east,double north,out Vector3 normal)
        {
            normal=Vector3.zero;
            if(OceanWorld.TryFloor(east,north,out float ground))
                // Shoreline support is selected across the full footprint.
                // A submerged triangle still supports a rolled keel.
                return ground-LandingGear.Feet[0].y;
            return OceanWorld.TryLand(east,north,out float deck,out normal) ? deck : float.NegativeInfinity;
        }

        // How high the load has come to lie, in metres, and the pose it lies in.
        float lain=float.PositiveInfinity;
        Quaternion lainPose;
        // The hull itself bears on the ground, whatever its legs do.
        internal bool Prone => fitted && support.Height(Quaternion.Inverse(sampledPose)*Vector3.up,sampledMask,out _)<
            support.Belly(Quaternion.Inverse(sampledPose)*Vector3.up)+.01f;
        // Height of her weight as she lies, in metres. The springs count too.
        internal float Perch
        {
            get
            {
                support.Height(Quaternion.Inverse(sampledPose)*Vector3.up,sampledMask,out float energy);
                return energy/(4*support.load)+terrainElevation;
            }
        }
        internal void Stir() => lain=float.PositiveInfinity;

        // A ship that leans over on boulders finds the next one only when it gets
        // there. It may sink on and on but never climb, so there it stays. Without
        // this it rocked between two of them for ever, or was lifted by the next.
        internal bool Wedged(Quaternion pose,out Quaternion held)
        {
            held=lainPose;
            if(!support.onRock) return false;
            float height=Perch;
            if(height>=lain+.01f) return true;
            lain=Mathf.Min(lain,height);
            lainPose=pose;
            return false;
        }

        internal void Carry(in ShipMass mass)
        {
            if(Mathf.Abs(support.load-mass.StrutLoad)+Mathf.Abs(support.trim-mass.Trim)+Mathf.Abs(support.list-mass.List)>.003f) Stir();
            support.load=mass.StrutLoad;
            support.trim=mass.Trim;
            support.list=mass.List;
        }

        // The ground under four working struts, or null when something else
        // holds the hull up. A parked ship can also bear on a crest or a trunk.
        internal LandingSupport Struts(bool parked)
        {
            if(!fitted || sampledMask!=15 || parked && (keelRest || float.IsFinite(timberLevel))) return null;
            foreach(float level in support.pad) if(!float.IsFinite(level)) return null;
            return support;
        }

        // Lowest deck height, above the elevation, that keeps the rigid hull
        // clear of the ground and of a trunk that it has already met.
        internal float Belly(Vector3 up,float elevation) => Mathf.Max(support.Belly(up),
            timberLevel-elevation-Vector3.Dot(up,timberPoint));
        // The shoes hold her up now, not the belly.
        internal bool Borne(Expedition game)
        {
            if(!fitted) return false;
            var up=Quaternion.Inverse(game.Rotation)*Vector3.up;
            return support.Height(up,sampledMask,out _)>support.Belly(up)+.01f;
        }

        internal float Keel(Expedition game,float elevation) =>
            elevation+Belly(Quaternion.Inverse(game.Rotation)*Vector3.up,elevation);

        enum Matter : byte { Other, Ground, Rock, Plate }
        // Reading a name makes garbage, so ask every collider once.
        readonly System.Collections.Generic.Dictionary<Collider,Matter> matter=new();
        Matter Of(Collider c)
        {
            if(matter.TryGetValue(c,out var kind)) return kind;
            if(matter.Count>=256) matter.Clear();
            return matter[c]=c.name switch { "Ocean island" => Matter.Ground, "Fractured basalt" => Matter.Rock, RobotYard.PlateName => Matter.Plate, _ => Matter.Other };
        }

        // A trunk that lies on the ground bears a hull as a boulder does. Known only to
        // the sweep, it stopped her a metre up and she hung there with C held.
        bool Log(Collider c) => Of(c)==Matter.Other && c.TryGetComponent<FloraTrunk>(out var trunk) &&
            (terrainPose*trunk.transform.up).y<.7f;

        bool RockNear(Vector3 center,Vector3 half,Quaternion orientation)
        {
            int count;
            while((count=Physics.OverlapBoxNonAlloc(center,half,contacts,orientation,
                Physics.DefaultRaycastLayers,QueryTriggerInteraction.Ignore))==contacts.Length)
                System.Array.Resize(ref contacts,2*count);
            for(int i=0;i<count;i++)
                if(Of(contacts[i])==Matter.Rock || Log(contacts[i])) return true;
            return false;
        }

        // Loose ground makes a bed for a hull that lies on it, in metres.
        static float Bedding(double east,double north)
        {
            int world=OceanWorld.World;
            if(!OceanWorld.TryLand(east,north,out float deck,out var normal)) return 0;
            float soft=world==3 ? .10f : GroundMatter.Sandy(world,east,north) ? .08f : .03f;
            return soft*Mathf.Clamp01(1-GroundMatter.Bedrock(world,east,north,deck,normal));
        }

        void FindCrest(double east,double north,float elevation,float sunk)
        {
            // Translate the trial footprint into the still-live collider frame.
            // Use the terrain datum, independent of how far the ship descended.
            const float lift=16;
            var inverse=Quaternion.Inverse(terrainPose);
            var start=inverse*new Vector3((float)(east-terrainEast),elevation+lift-terrainHeight,(float)(north-terrainNorth));
            var down=inverse*Vector3.down;
            var turn=inverse*sampledPose;
            float deck=sampledPosition.y-elevation;
            // The nearest thing of one kind that this much of the hull meets on its way down.
            void Cast(in Bounds part,float above,float reach,bool rocks,ref float nearest,ref LandingSupport.Crest crest)
            {
                int count;
                while((count=Physics.BoxCastNonAlloc(start+turn*part.center+down*(lift-above),part.extents,down,hits,turn,reach,
                    Physics.DefaultRaycastLayers,QueryTriggerInteraction.Ignore))==hits.Length)
                    System.Array.Resize(ref hits,2*count);
                for(int i=0;i<count;i++)
                {
                    var hit=hits[i];
                    float fall=lift-above+hit.distance;
                    if(hit.distance<=0 || fall>=nearest || hit.collider is not MeshCollider mesh) continue;
                    // Standing timber already has its own impulse response.
                    bool log=rocks && Log(mesh);
                    if(!log && (rocks ? Of(mesh)!=Matter.Rock : Of(mesh) is not (Matter.Ground or Matter.Plate))) continue;
                    nearest=fall;
                    crest.Point=Quaternion.Inverse(turn)*(hit.point-start-down*fall);
                    crest.Level=lift-fall+(sampledPose*crest.Point).y;
                    crest.Normal=log ? Vector3.up : terrainPose*hit.normal;
                }
            }
            float ground=float.PositiveInfinity;
            var keel=default(LandingSupport.Crest);
            var strips=Kestrel.Active ? KestrelHull.Underside : underside;
            foreach(var strip in strips)
                Cast(strip,lift,lift+2+Mathf.Max(0,elevation-sampledPosition.y),false,ref ground,ref keel);
            keel.Level-=sunk;
            if(float.IsFinite(ground)) support.crests.Add(keel);
            // The published ground has no boulders in it, so the stations do not know
            // them. Each part of the hull keeps the one below it, or the ship would
            // rock from one to the next for ever. What stands higher than a step
            // against the hull is a wall.
            const float step=.5f;
            if(!RockNear(start+down*(lift-deck+1),new(SweepRadius,3.5f,SweepRadius),turn)) return;
            void Bear(System.ReadOnlySpan<Bounds> parts)
            {
                foreach(var part in parts)
                {
                    float nearest=float.PositiveInfinity;
                    var stone=default(LandingSupport.Crest);
                    Cast(part,deck+step,step+3,true,ref nearest,ref stone);
                    if(!float.IsFinite(nearest)) continue;
                    support.crests.Add(stone);
                    support.onRock=true;
                }
            }
            Bear(strips);
            Bear(Hull);
            Bear(Fairings);
        }

        // A rock or a raised deck can carry a shoe high above the soil.
        bool HighSupport(Expedition game,Vector3 foot)
        {
            const float above=1.5f;
            int count;
            while((count=Physics.BoxCastNonAlloc(foot+Vector3.up*above,new Vector3(.44f,.02f,.7f),Vector3.down,hits,Quaternion.identity,above+.6f,
                Physics.DefaultRaycastLayers,QueryTriggerInteraction.Ignore))==hits.Length)
                System.Array.Resize(ref hits,2*count);
            RaycastHit first=default;
            float nearest=float.PositiveInfinity;
            for(int i=0;i<count;i++)
                if(hits[i].distance<nearest && Firm(hits[i].collider)) (nearest,first)=(hits[i].distance,hits[i]);
            return first.collider && (Of(first.collider)==Matter.Rock || game.Home?.DeckFace(first.collider,first.point)==true);
        }

        void Sample(Expedition game,Quaternion pose,float elevation,bool shoes)
        {
            var flight=game.Local;
            if(sampledMask!=Supports(game)) Stir();
            sampledMask=Supports(game);
            sampledPosition=flight.Position;
            sampledPose=pose;
            fitted=sampledPosition.y-elevation<SupportRange;
            if(!fitted) return;
            double east=flight.Latitude*OceanWorld.Radius,north=flight.Longitude*OceanWorld.Radius;
            float Level(Vector3 point)
            {
                var offset=pose*point;
                return Deck(east+offset.x,north+offset.z,out _)-elevation;
            }
            var vertical=Quaternion.Inverse(pose)*Vector3.up;
            support.onRock=false;
            for(int i=0;i<4;i++)
            {
                if((sampledMask&(1<<i))==0) continue;
                var foot=LandingGear.Feet[i];
                // A shoe that is not down yet meets the ground so much later.
                float short_=game.Jacking ? LandingGear.Raised(i)*Mathf.Max(0,vertical.y) : 0;
                float bare=support.pad[i]=Level(foot)-short_;
                if(shoes) tread[i]=float.NegativeInfinity;
                else support.pad[i]=Mathf.Max(bare,tread[i]-elevation);
                support.onRock|=support.pad[i]>bare+.1f;
                if(!shoes || vertical.y<.74f) continue;
                // Tree tops cannot carry a shoe.
                if(sampledPosition.y-elevation>3 && !HighSupport(game,foot)) continue;
                // Keep the swept shoe limits in the original collider frame.
                float travel=LandingGear.GroundLimit(foot+Vector3.up*LandingGear.AnkleHeight,ref hits,out _);
                float contact=sampledPosition.y-elevation+Vector3.Dot(vertical,foot)-foot.y-travel*vertical.y-short_;
                support.pad[i]=Mathf.Max(support.pad[i],contact);
                tread[i]=contact+elevation;
                support.onRock|=contact>bare+.1f;
            }
            float sunk=Bedding(east,north);
            for(int i=0;i<LandingSupport.Stations.Length;i++)
                support.grade[i]=Level(LandingSupport.Stations[i])-sunk;
            if(!float.IsFinite(support.grade[0])) support.grade[0]=0;
            support.crests.Clear();
            if(vertical.y>.74f) FindCrest(east,north,elevation,sunk);
        }

        public void FitLandingPlane(Expedition game,Quaternion prior,float elevation,ref Vector3 normal,bool level=true)
        {
            terrainPose=prior;
            terrainEast=game.Local.Latitude*OceanWorld.Radius;
            terrainNorth=game.Local.Longitude*OceanWorld.Radius;
            terrainHeight=game.Local.Position.y;
            terrainElevation=elevation;
            Sample(game,prior,elevation,true);
            if(!fitted || !level || (prior*Vector3.up).y<.74f) return;
            var up=support.Rest(sampledMask);
            keelRest=support.Height(up,sampledMask,out _)<support.Belly(up)+.01f;
            normal=Quaternion.Euler(0,game.Attitude.x,0)*new Vector3(-up.x,up.y,-up.z);
        }

        public float Floor(Expedition game,float elevation,Vector3 normal)
        {
            var inverse=Quaternion.Inverse(game.Rotation);
            var up=inverse*Vector3.up;
            int mask=Supports(game);
            if(!fitted) return elevation+GroundOffset(inverse*normal,mask);
            float ground=elevation+support.Height(up,mask,out _);
            // Fallen trunks are hard stops within the travel of the suspension.
            float stop=timberLevel-Vector3.Dot(up,timberPoint);
            return stop-ground<=LandingGear.UnloadedTravel ? Mathf.Max(ground,stop) : ground;
        }

        internal bool Loads(Expedition game,float height,System.Span<float> share,out Vector3 belly)
        {
            belly=default;
            return fitted && support.Loads(Quaternion.Inverse(game.Rotation)*Vector3.up,sampledMask,height,share,out belly);
        }

        // The streamed bed supports the keel on both sides of the waterline.
        static bool FloorNormal(double x,double z,out Vector3 normal)
        {
            const float span=.10f;
            normal=default;
            if(!OceanWorld.TryFloor(x-span,z,out float left) || !OceanWorld.TryFloor(x+span,z,out float right) ||
               !OceanWorld.TryFloor(x,z-span,out float back) || !OceanWorld.TryFloor(x,z+span,out float front)) return false;
            normal=new Vector3(left-right,2*span,back-front).normalized;
            return true;
        }

        // A fresh berm carries the hull over a broad footprint. Keep the
        // exact floor for clearance, but never treat a one-metre cut face as
        // a rigid launch ramp. Use the same published mesh as the sweep.
        static Vector3 BearingNormal(double x,double z,Vector3 normal)
        {
            const float span=4;
            if(ImpactField.Count==0 || !ImpactField.Intersects(x-1,z-1,x+1,z+1)) return normal;
            return OceanWorld.TryFloor(x-span,z,out float left) && OceanWorld.TryFloor(x+span,z,out float right) &&
                OceanWorld.TryFloor(x,z-span,out float back) && OceanWorld.TryFloor(x,z+span,out float front)
                ? new Vector3(left-right,2*span,back-front).normalized : normal;
        }

        // The torque centre of tied stations can sit in empty space between
        // engines. Keep the actual ship-local bearing for dents and soil.
        internal Vector3? GroundBearing { get; private set; }

        public float GroundContact(Expedition game,Vector3 normal,float elevation,
            out Vector3 localPoint,out Vector3 contactNormal,out int section)
        {
            var pose=game.Rotation;
            var flight=game.Local;
            // Vertical motion alone leaves the footprint and tread limits
            // unchanged. Keep horizontal motion precise far from the origin.
            if(flight.Position.y-elevation<SupportRange && (!fitted || sampledMask!=Supports(game) ||
                System.Math.Abs(flight.Latitude*OceanWorld.Radius-terrainEast)>.003 ||
                System.Math.Abs(flight.Longitude*OceanWorld.Radius-terrainNorth)>.003 ||
                Quaternion.Angle(sampledPose,pose)>.05f))
                Sample(game,pose,elevation,false);
            float floor=Floor(game,elevation,normal);
            GroundBearing=null;
            contactNormal=normal;
            localPoint=default;
            section=0;
            if(!fitted) return floor;

            var up=Quaternion.Inverse(pose)*Vector3.up;
            // Adding the site elevation rounds the floor. Match the timber contact tolerance.
            if(support.crests.Count>0 && Mathf.Abs(elevation+support.CrestFloor(up,out var crest)-floor)<.001f)
            {
                localPoint=crest.Point;
                var offset=pose*localPoint;
                GroundBearing=localPoint;
                contactNormal=BearingNormal(flight.Latitude*OceanWorld.Radius+offset.x,
                    flight.Longitude*OceanWorld.Radius+offset.z,crest.Normal);
                return floor;
            }
            localPoint=support.Contact(up,sampledMask,floor-elevation,out section,out var bearing);
            if(float.IsFinite(timberLevel) && Mathf.Abs(timberLevel-Vector3.Dot(up,timberPoint)-floor)<.001f)
            {
                localPoint=timberPoint;
                contactNormal=terrainPose*timberNormal;
                section=0;
                return floor;
            }
            var arm=pose*bearing;
            GroundBearing=bearing;
            double x=flight.Latitude*OceanWorld.Radius+arm.x,z=flight.Longitude*OceanWorld.Radius+arm.z;
            // The landing target includes suspension compression. Only the
            // actual surface normal belongs in the impulse and friction solve.
            Deck(x,z,out var hitNormal);
            if(hitNormal.sqrMagnitude>.5f || FloorNormal(x,z,out hitNormal)) contactNormal=hitNormal;
            contactNormal=BearingNormal(x,z,contactNormal);
            return floor;
        }

        public static float Depth(Vector3 normal,Expedition game) =>
            GroundOffset(normal,Supports(game))-LandingGear.Feet[0].y;
        public static float GroundOffset(Vector3 normal,bool onGear) => GroundOffset(normal,onGear?15:0);
        static float GroundOffset(Vector3 normal,int mask) => LandingSupport.FlatHeight(normal,mask);

        RaycastHit[] hits=new RaycastHit[64];
        Collider[] contacts=new Collider[64];
        BoxCollider probe;
        readonly Renderer[][] suspension=new Renderer[4][];
        Vector3 timberNormal;

        // One forecast box per leg, following the same moving parts as the
        // contact sweep. Keep the open space between the legs clear.
        internal Bounds LegBounds(int i)
        {
            Bounds bounds=default;
            if(suspension[i]==null) return bounds;
            foreach(var member in suspension[i])
            {
                if(!member.enabled || !member.gameObject.activeInHierarchy) continue;
                var b=member.bounds;
                if(b.min.y>=-.63f) continue;
                if(bounds.size==Vector3.zero) bounds=b;
                else bounds.Encapsulate(b);
            }
            return bounds;
        }

        // Unity answers no for a collider that is switched off, even about its own
        // shape. Switch the box on for the question only, so nothing else meets it.
        internal static bool Inside(BoxCollider box,Vector3 at,Quaternion pose,Collider other,out Vector3 way,out float depth)
        {
            bool solid=box.enabled;
            box.enabled=true;
            bool inside=Physics.ComputePenetration(box,at,pose,other,other.transform.position,other.transform.rotation,out way,out depth);
            box.enabled=solid;
            return inside;
        }

        // The central windscreen rakes 45 degrees. Its lateral sheets
        // narrow toward the prow. Each strip spans a measured section of
        // the glazing, expressed at z-y=3.2 as (half beam, y+z).
        readonly struct PaneSweep
        {
            public readonly Vector3 center,size;
            public readonly Quaternion orientation;

            public PaneSweep(int side,float x0,float sum0,float x1,float sum1)
            {
                var along=new Vector3(-side*.115f,-.5f,.5f);
                var across=new Vector3(side*(x1-x0),.5f*(sum1-sum0),.5f*(sum1-sum0));
                var outward=Vector3.Cross(along,across).normalized*side;
                orientation=Quaternion.LookRotation(along,outward);
                float mid=.25f*(sum0+sum1);
                center=new Vector3(side*.5f*(x0+x1),mid-1.6f,mid+1.6f)-outward*.23f;
                size=new Vector3(Mathf.Abs(Vector3.Dot(orientation*Vector3.right,across))+.006f,.46f,
                    3.05f*along.magnitude+Mathf.Abs(Vector3.Dot(along.normalized,across)));
            }
        }

        PaneSweep[] cheeks;

        // What stops or carries a ship is the skin of the world. Hard foam is a skin as well,
        // but it sticks to her or gets crushed. Aboard it lay in her own way: she hit it again
        // in every frame of a flight, 80 m up, until nothing of her was left.
        internal static bool Firm(Collider c) => c is MeshCollider && c.gameObject.layer!=Sightlines.Sea && !FoamClump.Shells.Contains(c.GetEntityId());

        bool NearMesh(Vector3 center,Vector3 half,Quaternion orientation)
        {
            int count;
            while((count=Physics.OverlapBoxNonAlloc(center,half,contacts,orientation,
                Physics.DefaultRaycastLayers,QueryTriggerInteraction.Ignore))==contacts.Length)
                System.Array.Resize(ref contacts,2*count);
            for(int i=0;i<count;i++)
                if(Firm(contacts[i])) return true;
            return false;
        }

        static void StrikeWall(HomeField home,Collider obstacle,Vector3 point,Vector3 normal)
        {
            if(home==null) return;
            foreach(var view in home.Near)
            {
                if(view.Shell!=obstacle) continue;
                // A box sweep gives a contact plane. Struck needs a triangle
                // on this shell, in the same frame as the original sweep.
                const float reach=.02f;
                var ray=new Ray(point+normal*reach,-normal);
                if(obstacle.Raycast(ray,out var hit,2*reach) && hit.triangleIndex>=0 &&
                    home.Struck(hit,out _,out var key,out var fitting) && fitting==0 &&
                    view.Site.Parts.TryGetValue(key,out var panel) && panel.Kind is HomeKind.Wall or HomeKind.FieldWall)
                    home.Tear(view.Site.Id,key);
                return;
            }
        }

        // The last sweep met ground or rock that is too steep to carry the ship.
        internal bool Leaning { get; private set; }

        // A loose log takes one impulse as the bow passes over it. The other
        // hull sections sweep the same collider until the stern clears it.
        readonly System.Collections.Generic.List<Collider> crossedLogs=new();

        public float Resolve(Expedition game,Quaternion prior,ref Vector3 velocity,ref Vector3 move,float dt)
        {
            timberLevel=float.NegativeInfinity;
            Leaning=false;
            if(!(dt>0) || !float.IsFinite(dt)) return 0;
            var inverse=Quaternion.Inverse(prior);
            var startPose=Quaternion.identity;
            var turn=inverse*game.Rotation;
            var offset=Vector3.zero;
            var translation=inverse*move;
            float angle=Quaternion.Angle(Quaternion.identity,turn);
            if(angle<.001f && translation.sqrMagnitude<1e-12f) return 0;
            for(int i=crossedLogs.Count-1;i>=0;i--)
            {
                var log=crossedLogs[i];
                if(!log || !log.enabled || !log.gameObject.activeInHierarchy ||
                    log.bounds.SqrDistance(Vector3.zero)>SweepRadius*SweepRadius) crossedLogs.RemoveAt(i);
            }
            // Enclose the outboard drive bells through any change of attitude.
            // A clear path needs just one overlap, even during a rapid tumble.
            var pathHalf=new Vector3(Mathf.Abs(translation.x),Mathf.Abs(translation.y),Mathf.Abs(translation.z))*.5f;
            if(!NearMesh(translation*.5f,pathHalf+Vector3.one*SweepRadius,Quaternion.identity)) return 0;
            int steps=Mathf.Max(1,Mathf.CeilToInt(angle/1.25f));
            float halfStep=angle*Mathf.Deg2Rad/(2*steps);
            float swing=2*Mathf.Sin(halfStep*.5f), sag=1-Mathf.Cos(halfStep);
            float limit=1,closing=0;
            int part=-1;
            Vector3 point=default,normal=default;
            Collider obstacle=null;
            bool glazing=false;
            // The top of a rock carries the ship like the ground does. As a rigid
            // wall it stopped every descent and left the hull hanging on it.
            bool bearing=fitted && (prior*Vector3.up).y>.74f;
            var rake=Quaternion.AngleAxis(45,Vector3.right);
            bool Grade(Collider c,Vector3 n,Vector3 point,int id)
            {
                // Soil and the stones in it give way to a hull that is about to
                // plough. GroundPlough resists it instead of a rigid face.
                if(game.Local.Ploughing && c.name is ("Ocean island" or "Fractured basalt")) return true;
                // Plates on the ground carry her like the ground, their low edges too.
                if(Of(c)==Matter.Plate) return true;
                float up=(prior*n).y;
                var kind=Of(c);
                // A hull that has sunk in meets the ground with its bow. The face it reports
                // is that of the bow. Unless the land itself is steep, Furrow holds her back.
                // That holds from the first touch and after every hop, before she counts as skidding.
                if(kind==Matter.Ground)
                {
                    var spot=prior*point;
                    double east=game.Local.Latitude*OceanWorld.Radius+spot.x, north=game.Local.Longitude*OceanWorld.Radius+spot.z;
                    // TryLand ends at the waterline, before the stern leaves the ground.
                    if((OceanWorld.TryLand(east,north,out _,out var land) || FloorNormal(east,north,out land)) && land.y>.74f) return true;
                }
                if(Log(c))
                {
                    if(up>.12f && bearing) return true;
                    if(crossedLogs.Contains(c)) return true;
                    // A skidding hull can sweep below the bed. Furrow already
                    // accounts for the resistance of the soil there.
                    var spot=prior*point;
                    return OceanWorld.TryGround(game.Local.Latitude*OceanWorld.Radius+spot.x,
                        game.Local.Longitude*OceanWorld.Radius+spot.z,out float ground) && game.Local.Position.y+spot.y<ground;
                }
                if(up<=.12f) return false;
                // A shoe also stands on the edge of one.
                if(kind==Matter.Rock) return bearing && up>(id>=2 ? .12f : .74f);
                // The suspension already carries a shoe on the top of a deck.
                // Treating it as a wall as well stops the spring before it loads.
                if(bearing && id>=2 && up>.74f && (sampledMask&(1<<(id-2)))!=0 &&
                    float.IsFinite(tread[id-2]) && game.Home?.DeckFace(c,point)==true) return true;
                if(kind!=Matter.Ground || up>.74f) return kind==Matter.Ground;
                // A steep cut in yielding soil remains part of the support
                // solve. Treating it as a second rigid wall launches skids.
                if(ImpactField.Count==0) return false;
                var at=prior*point;
                double x=game.Local.Latitude*OceanWorld.Radius+at.x;
                double z=game.Local.Longitude*OceanWorld.Radius+at.z;
                return ImpactField.Intersects(x-1,z-1,x+1,z+1);
            }
            if(!probe)
            {
                cheeks=new PaneSweep[10];
                for(int i=0;i<2;i++)
                {
                    int side=2*i-1;
                    cheeks[i*5]=new(side,.45f,6.925f,1.1f,6.82f);
                    cheeks[i*5+1]=new(side,1.1f,6.82f,1.45f,6.665f);
                    cheeks[i*5+2]=new(side,1.45f,6.665f,1.66f,6.48f);
                    cheeks[i*5+3]=new(side,1.66f,6.48f,1.805f,6.24f);
                    cheeks[i*5+4]=new(side,1.805f,6.24f,1.966f,5.395f);
                }
                var legs=game.damage.skin.GetComponent<LandingGear>();
                for(int i=0;i<suspension.Length;i++)
                    suspension[i]=System.Array.ConvertAll(legs.Parts(i),part=>part.GetComponent<Renderer>());
                probe=new GameObject("Hull clearance probe").AddComponent<BoxCollider>();
                probe.enabled=false;
                probe.transform.SetParent(game.damage.transform,false);
            }

            void Check(Vector3 center,Vector3 size,int id,bool glass=false,Quaternion alignment=default)
            {
                bool rotated=alignment.w!=0;
                Vector3 half=size*.5f;
                // A box cast only translates. The furthest corner turns by at
                // most half a step from the midpoint orientation. Pad that arc
                // and the deviation of the centre from its straight chord.
                var swept=half+Vector3.one*(swing*half.magnitude+sag*center.magnitude);
                for(int i=0;i<steps && i/(float)steps<=limit;i++)
                {
                    float t=i/(float)steps;
                    // Reject whole arcs in empty space. All intermediate
                    // corners stay inside the midpoint box expanded by their
                    // maximum angular displacement and linear travel.
                    const int batch=8;
                    if(steps>=4 && i%batch==0)
                    {
                        int length=Mathf.Min(batch,steps-i);
                        float halfTime=.5f*length/steps;
                        var middle=Quaternion.Slerp(startPose,turn,t+halfTime);
                        var orientation=rotated ? middle*alignment : middle;
                        var at=offset+translation*(t+halfTime)+middle*center;
                        var extent=Quaternion.Inverse(orientation)*(translation*halfTime);
                        extent=new Vector3(Mathf.Abs(extent.x),Mathf.Abs(extent.y),Mathf.Abs(extent.z));
                        float padding=length*swing*(half.magnitude+center.magnitude)+.02f;
                        if(!NearMesh(at,extent+swept+Vector3.one*padding,orientation))
                        {
                            i+=length-1;
                            continue;
                        }
                    }
                    var from=Quaternion.Slerp(startPose,turn,t);
                    var to=Quaternion.Slerp(startPose,turn,t+1f/steps);
                    var start=offset+translation*t+from*center;
                    var delta=translation/steps+to*center-from*center;
                    float travel=delta.magnitude;
                    void Hit(Collider c,float when,Vector3 p,Vector3 n,float speed)
                    {
                        if(when>limit || speed<=0 || Grade(c,n,p,id)) return;
                        limit=when;
                        part=id;
                        normal=n;
                        point=p;
                        closing=speed;
                        obstacle=c;
                        glazing=glass;
                    }
                    if(travel>.000001f)
                    {
                        var way=delta/travel;
                        var mid=angle<.001f?from:Quaternion.Slerp(from,to,.5f);
                        int n;
                        // A full buffer may omit the closest hit. Retry before
                        // filtering out cabin colliders inside the vessel.
                        while((n=Physics.BoxCastNonAlloc(start,swept,way,hits,rotated ? mid*alignment : mid,travel+.018f,
                            Physics.DefaultRaycastLayers,QueryTriggerInteraction.Ignore))==hits.Length)
                            System.Array.Resize(ref hits,2*n);
                        for(int j=0;j<n;j++)
                        {
                            var hit=hits[j];
                            if(!Firm(hit.collider) || hit.distance<=0) continue;
                            float fraction=Mathf.Clamp01((hit.distance-.018f)/travel);
                            float when=t+fraction/steps;
                            var arm=Quaternion.Inverse(mid)*(hit.point-offset-translation*when);
                            var motion=translation+(to*arm-from*arm)*steps;
                            Hit(hit.collider,when,hit.point,hit.normal,-Vector3.Dot(motion,hit.normal)/dt);
                        }
                    }
                    // Casts ignore initial overlaps and do not rotate the box.
                    // Test the end pose explicitly so even a pure roll is bounded.
                    // A ship that only moves is free to leave what it touches.
                    if(angle<.001f) continue;
                    var endPose=rotated ? to*alignment : to;
                    int count;
                    while((count=Physics.OverlapBoxNonAlloc(start+delta,half,contacts,endPose,
                        Physics.DefaultRaycastLayers,QueryTriggerInteraction.Ignore))==contacts.Length)
                        System.Array.Resize(ref contacts,2*count);
                    for(int j=0;j<count;j++)
                    {
                        if(contacts[j] is not MeshCollider mesh || !Firm(mesh)) continue;
                        probe.size=size;
                        if(!Inside(probe,start+delta,endPose,mesh,out var outwards,out float depth) || depth<.0001f || Grade(mesh,outwards,start+delta,id)) continue;
                        // The ground is a skin that is open below. A box that is deep in it
                        // is told to leave downwards, which is no blow from above.
                        if((prior*outwards).y<0 && Of(mesh)==Matter.Ground) continue;
                        // Only the turn counts. The cast has judged the way there.
                        bool wasTouching=Inside(probe,start+translation/steps,rotated ? from*alignment : from,mesh,out _,out float previous);
                        float extra=depth-(wasTouching?previous:0);
                        if(extra<=.00001f) continue;
                        // A minimum translation vector gives a support plane,
                        // not a hit point. Recast from the separated position
                        // to recover the actual rock contact instead of
                        // choosing an arbitrary corner of that plane.
                        var origin=start+delta+outwards*(depth+.025f);
                        int recovered;
                        while((recovered=Physics.BoxCastNonAlloc(origin,half,-outwards,hits,endPose,.05f,
                            Physics.DefaultRaycastLayers,QueryTriggerInteraction.Ignore))==hits.Length)
                            System.Array.Resize(ref hits,2*recovered);
                        var p=start+delta;
                        for(int k=0;k<recovered;k++)
                            if(hits[k].collider==mesh && hits[k].distance>0)
                            {
                                p=hits[k].point;
                                break;
                            }
                        if(part<0 || limit>t+1f/steps)
                        {
                            // Depth increments include changing closest faces.
                            // Measure motion of the actual material point.
                            var arm=Quaternion.Inverse(to)*(p-offset-translation*(t+1f/steps));
                            var motion=translation+(to*arm-from*arm)*steps;
                            Hit(mesh,t,p,outwards,-Vector3.Dot(motion,outwards)/dt);
                        }
                    }
                }
            }

            // Sweep again after a trunk yields to catch the next tree or
            // a rock behind it. A rigid impact can spend one more sweep
            // sliding along the face.
            float impact=0;
            bool sliding=false;
            while(true)
            {
                float raised=Fleet.Active==ShipType.Turnstone ? WellMotion.Tower(game.Drill.Own.Clock) : 0;
                if(raised>0)
                {
                    var mast=new TurnstonePlan.Mast(raised);
                    var boxes=Hull;
                    for(int i=0;i<boxes.Length;i++)
                    {
                        var b=boxes[i];
                        if(mast.Moves(i)) Check(mast.Center(b.center),b.size,0,false,mast.Turn);
                        else Check(b.center,b.size,0);
                    }
                }
                else foreach(var b in Hull) Check(b.center,b.size,0);
                if(Kestrel.Active)
                {
                    // The boxes of a hull with a plan enclose its glass.
                    if(Fleet.Active.Plan==null) foreach(var pane in KestrelHull.Glass)
                        Check(pane.center,pane.size,0,true,pane.rotation);
                }
                else
                {
                    Check(observation.center,observation.size,0,true);
                    Check(new(0,1.34f,4.66f),new(3.16f,.76f,.61f),0);
                    Check(new(0,1.16f,5.065f),new(3.08f,.52f,.38f),0);
                    Check(new(0,1.625f,4.975f),new(1.28f,.46f,2.085f),0,true,rake);
                    foreach(var cheek in cheeks)
                        Check(cheek.center,cheek.size,0,true,cheek.orientation);
                }
                foreach(var b in Fairings) Check(b.center,b.size,0);
                // The walking collider is disabled in transit. Its local dimensions
                // still follow the cover, independently of the cached hull form.
                if(game.steps && game.steps.OuterPlate is { } plate)
                    Check(plate.center+plate.transform.localPosition,plate.size,HullDamage.OuterDoor);
                // GearDown is the command, not the current suspension pose.
                for(int i=0;i<4;i++)
                {
                    if(!game.damage.LegIntact(i)) continue;
                    foreach(var member in suspension[i])
                    {
                        if(!member.enabled || !member.gameObject.activeInHierarchy) continue;
                        var b=member.bounds;
                        if(b.min.y<-.63f) Check(b.center,b.size,i+2);
                    }
                }
                offset+=translation*limit;
                if(part<0) break;

                var pose=Quaternion.Slerp(startPose,turn,limit);
                float stemMass=0;
                bool timber=obstacle.TryGetComponent<FloraTrunk>(out var trunk);
                if(timber)
                {
                    if(part<2 && (prior*normal).y>.55f && (prior*trunk.transform.up).y<.7f)
                    {
                        timberPoint=Quaternion.Inverse(pose)*(point-offset);
                        timberNormal=normal;
                        // The contact pose is single precision, the flight altitude is double.
                        timberLevel=game.Local.Position.y+(prior*point).y+.0001f;
                    }
                    else if(closing>6 && (prior*normal).y<=.55f && Log(obstacle))
                    {
                        crossedLogs.Add(obstacle);
                        stemMass=trunk.MassRatio;
                    }
                    // A crown that she comes down on goes over where it leaves her feet free.
                    else if(closing is >.3f and <=6 && (prior*normal).y>.55f) Timber.Lay(game,trunk,prior);
                    else trunk.Strike(normal,closing,point,inverse*velocity);
                    if(!obstacle.enabled) stemMass=trunk.MassRatio;
                }
                if(angle>.001f && stemMass==0) game.StopTurn(prior*pose);
                var material=Of(obstacle);
                bool rockFace=material==Matter.Rock;
                float hardness=timber ? .37f : rockFace ? 1.16f : 1;
                var toHull=Quaternion.Inverse(pose);
                var localPoint=toHull*(point-offset);
                if(glazing && closing>2 && game.damage.ProjectPane(localPoint,toHull*normal,out var panePoint) &&
                    (panePoint-localPoint).sqrMagnitude<.11f*.11f)
                    localPoint=panePoint;
                var before=velocity;
                game.Local.Contacts.Add(game,obstacle.name,prior*point,closing);
                Vector3? soil=rockFace || material==Matter.Ground ? prior*point : null;
                float force=game.Local.Hit(game,localPoint,prior*normal,part,hardness,ref velocity,dt,
                    closing,stemMass,prior*pose,soil,rockFace:rockFace);
                if(closing>HullDamage.GearLimit) StrikeWall(game.Home,obstacle,point,normal);
                impact=Mathf.Max(impact,force);
                Leaning|=soil.HasValue && (prior*normal).y>.12f;

                if(limit>=1) break;
                if(stemMass>0)
                {
                    // Apply the instantaneous velocity change only to the
                    // remaining time. The original flight arc continues.
                    translation+=inverse*(velocity-before)*dt;
                    angle*=1-limit;
                    steps=Mathf.Max(1,Mathf.CeilToInt(angle/1.25f));
                    halfStep=angle*Mathf.Deg2Rad/(2*steps);
                    swing=2*Mathf.Sin(halfStep*.5f);
                    sag=1-Mathf.Cos(halfStep);
                }
                else
                {
                    if(sliding) break;
                    sliding=true;
                    // On a steep bank, carry the loss of speed into the
                    // remaining sweep instead of travelling at entry speed.
                    if(soil.HasValue && (prior*normal).y>.45f)
                        translation+=inverse*(velocity-before)*dt;
                    translation-=normal*Mathf.Min(0,Vector3.Dot(translation,normal));
                    turn=pose;
                    steps=1;
                    angle=swing=sag=0;
                }
                translation*=1-limit;
                if(angle<.001f && translation.sqrMagnitude<1e-8f) break;
                dt*=1-limit;
                startPose=pose;
                limit=1;
                part=-1;
            }
            move=prior*offset;
            return impact;
        }
    }
}
