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
            Section(-2.24f,2.24f,-.63f,2.95f,-5.46f,3.94f),
            Section(-1.60f,1.60f,2.70f,3.12f,-4.80f,3.34f),
            Section(-2.16f,2.16f,-.48f,2.96f,-6.65f,-5.4f),
            Section(-1.38f,1.38f,-.15f,2.71f,-7.50f,-6.5f),
            Section(-2.03f,2.03f,-.49f,2.76f,3.83f,4.49f),
            Section(-1.98f,1.98f,-.36f,2.46f,4.48f,5.18f),
            Section(-1.98f,1.98f,-.27f,1.96f,5.17f,5.79f),
            Section(-1.77f,1.77f,.06f,1.36f,5.78f,6.47f),
            Section(-1.31f,1.31f,.26f,1.24f,6.41f,7.15f)
        };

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
        public static System.ReadOnlySpan<Bounds> Fairings => fairings;

        readonly LandingSupport support=new();
        int sampledMask=-1;
        bool fitted;
        float timberLevel=float.NegativeInfinity;
        Vector3 timberPoint;
        Quaternion sampledPose;
        Vector3 sampledPosition;

        static int Supports(Expedition game)
        {
            if(!game.GearDown) return 0;
            int mask=0;
            for(int i=0;i<4;i++)
                if(game.damage.LegIntact(i)) mask|=1<<i;
            return mask;
        }

        public bool SupportChanged(Expedition game)
        {
            if(!fitted || sampledMask!=Supports(game)) return true;
            var shift=sampledPosition-game.Local.Position;
            return shift.sqrMagnitude>.000025f || Quaternion.Angle(sampledPose,game.Rotation)>.15f;
        }

        // The colliders still represent the start of the step. Cast through
        // that frame even when testing the translated, rotated end pose.
        MeshCollider terrain;
        Quaternion terrainPose;
        double terrainEast,terrainNorth;
        float terrainHeight;

        float Deck(double east,double north,out Vector3 normal)
        {
            if(terrain)
            {
                var offset=new Vector3((float)(east-terrainEast),16,(float)(north-terrainNorth));
                var inverse=Quaternion.Inverse(terrainPose);
                if(terrain.Raycast(new Ray(inverse*offset,inverse*Vector3.down),out var hit,64))
                {
                    normal=terrainPose*hit.normal;
                    return terrainHeight+16-hit.distance-LandingGear.Feet[0].y;
                }
            }
            normal=Vector3.zero;
            if(OceanWorld.TryFloor(east,north,out float ground))
                return ground>=-OpenOcean.Draft ? ground-LandingGear.Feet[0].y : float.NegativeInfinity;
            return OceanWorld.TryLand(east,north,out float deck,out normal) ? deck : float.NegativeInfinity;
        }

        void Sample(Expedition game,Quaternion pose,float elevation,bool shoes)
        {
            var flight=game.Local;
            sampledMask=Supports(game);
            sampledPosition=flight.Position;
            sampledPose=pose;
            fitted=sampledPosition.y-elevation<12;
            if(!fitted) return;
            double east=flight.Latitude*OceanWorld.Radius,north=flight.Longitude*OceanWorld.Radius;
            float Level(Vector3 point)
            {
                var offset=pose*point;
                return Deck(east+offset.x,north+offset.z,out _)-elevation;
            }
            var vertical=Quaternion.Inverse(pose)*Vector3.up;
            for(int i=0;i<4;i++)
            {
                if((sampledMask&(1<<i))==0) continue;
                var foot=LandingGear.Feet[i];
                support.pad[i]=Level(foot);
                if(!shoes || vertical.y<.74f || sampledPosition.y-elevation>3) continue;
                // Keep the swept shoe limits in the original collider frame.
                float travel=LandingGear.GroundLimit(foot+Vector3.up*LandingGear.AnkleHeight,ref hits,out _);
                float contact=sampledPosition.y-elevation+Vector3.Dot(vertical,foot)-foot.y-travel*vertical.y;
                support.pad[i]=Mathf.Max(support.pad[i],contact);
            }
            for(int i=0;i<LandingSupport.Stations.Length;i++)
                support.grade[i]=Level(LandingSupport.Stations[i]);
            if(!float.IsFinite(support.grade[0])) support.grade[0]=0;
        }

        public void FitLandingPlane(Expedition game,Quaternion prior,MeshCollider shelf,
            float elevation,ref Vector3 normal)
        {
            terrain=OceanWorld.World==0 && shelf && shelf.gameObject.activeInHierarchy ? shelf : null;
            terrainPose=prior;
            terrainEast=game.Local.Latitude*OceanWorld.Radius;
            terrainNorth=game.Local.Longitude*OceanWorld.Radius;
            terrainHeight=game.Local.Position.y;
            Sample(game,prior,elevation,true);
            if(!fitted || (prior*Vector3.up).y<.74f) return;
            var up=support.Rest(sampledMask);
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

        public float GroundContact(Expedition game,Vector3 normal,float elevation,
            out Vector3 localPoint,out Vector3 contactNormal,out int section)
        {
            var pose=game.Rotation;
            var flight=game.Local;
            // Vertical motion alone leaves the footprint and tread limits
            // unchanged. Keep horizontal motion precise far from the origin.
            if(flight.Position.y-elevation<12 && (!fitted || sampledMask!=Supports(game) ||
                System.Math.Abs(flight.Latitude*OceanWorld.Radius-terrainEast)>.003 ||
                System.Math.Abs(flight.Longitude*OceanWorld.Radius-terrainNorth)>.003 ||
                Quaternion.Angle(sampledPose,pose)>.05f))
                Sample(game,pose,elevation,false);
            float floor=Floor(game,elevation,normal);
            contactNormal=normal;
            localPoint=default;
            section=0;
            if(!fitted) return floor;

            var up=Quaternion.Inverse(pose)*Vector3.up;
            localPoint=support.Contact(up,sampledMask,floor-elevation,out section,out var bearing);
            if(float.IsFinite(timberLevel) && Mathf.Abs(timberLevel-Vector3.Dot(up,timberPoint)-floor)<.001f)
            {
                localPoint=timberPoint;
                contactNormal=terrainPose*timberNormal;
                section=0;
                return floor;
            }
            var arm=pose*bearing;
            double x=flight.Latitude*OceanWorld.Radius+arm.x,z=flight.Longitude*OceanWorld.Radius+arm.z;
            // The landing target includes suspension compression. Only the
            // actual surface normal belongs in the impulse and friction solve.
            Deck(x,z,out var hitNormal);
            if(hitNormal.sqrMagnitude>.5f) contactNormal=hitNormal;
            else
            {
                const float span=.10f;
                if(OceanWorld.TryFloor(x-span,z,out float left) && OceanWorld.TryFloor(x+span,z,out float right) &&
                    OceanWorld.TryFloor(x,z-span,out float back) && OceanWorld.TryFloor(x,z+span,out float front))
                    contactNormal=new Vector3(left-right,2*span,back-front).normalized;
            }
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

        public float Resolve(Expedition game,Quaternion prior,ref Vector3 velocity,ref Vector3 move,float dt)
        {
            timberLevel=float.NegativeInfinity;
            if(!(dt>0) || !float.IsFinite(dt)) return 0;
            var inverse=Quaternion.Inverse(prior);
            var startPose=Quaternion.identity;
            var turn=inverse*game.Rotation;
            var offset=Vector3.zero;
            var translation=inverse*move;
            float angle=Quaternion.Angle(Quaternion.identity,turn);
            if(angle<.001f && translation.sqrMagnitude<1e-12f) return 0;
            int steps=Mathf.Max(1,Mathf.CeilToInt(angle/1.25f));
            float halfStep=angle*Mathf.Deg2Rad/(2*steps);
            float swing=2*Mathf.Sin(halfStep*.5f), sag=1-Mathf.Cos(halfStep);
            float limit=1,closing=0;
            int part=-1;
            Vector3 point=default,normal=default;
            Collider obstacle=null;
            if(!probe)
            {
                var legs=game.damage.skin.GetComponent<LandingGear>();
                for(int i=0;i<suspension.Length;i++)
                    suspension[i]=System.Array.ConvertAll(legs.Parts(i),part=>part.GetComponent<Renderer>());
                probe=new GameObject("Hull clearance probe").AddComponent<BoxCollider>();
                probe.enabled=false;
                probe.transform.SetParent(game.damage.transform,false);
            }

            void Check(Vector3 center,Vector3 size,int id)
            {
                Vector3 half=size*.5f;
                // A box cast only translates. The furthest corner turns by at
                // most half a step from the midpoint orientation. Pad that arc
                // and the deviation of the centre from its straight chord.
                var swept=half+Vector3.one*(swing*half.magnitude+sag*center.magnitude);
                for(int i=0;i<steps && i/(float)steps<=limit;i++)
                {
                    float t=i/(float)steps;
                    var from=Quaternion.Slerp(startPose,turn,t);
                    var to=Quaternion.Slerp(startPose,turn,t+1f/steps);
                    var start=offset+translation*t+from*center;
                    var delta=translation/steps+to*center-from*center;
                    float travel=delta.magnitude;
                    bool Grade(Collider c,Vector3 n) => (c.name=="Tide pools" || c.name=="Ocean island")
                        && Vector3.Dot(prior*n,Vector3.up)>.74f;
                    void Hit(Collider c,float when,Vector3 p,Vector3 n,float speed)
                    {
                        if(when>limit || speed<=0 || Grade(c,n)) return;
                        limit=when;
                        part=id;
                        normal=n;
                        point=p;
                        closing=speed;
                        obstacle=c;
                    }
                    if(travel>.000001f)
                    {
                        var way=delta/travel;
                        var mid=angle<.001f?from:Quaternion.Slerp(from,to,.5f);
                        int n;
                        // A full buffer may omit the closest hit. Retry before
                        // filtering out cabin colliders inside the vessel.
                        while((n=Physics.BoxCastNonAlloc(start,swept,way,hits,mid,travel+.018f,
                            Physics.DefaultRaycastLayers,QueryTriggerInteraction.Ignore))==hits.Length)
                            System.Array.Resize(ref hits,2*n);
                        for(int j=0;j<n;j++)
                        {
                            var hit=hits[j];
                            if(hit.collider is not MeshCollider || hit.distance<=0) continue;
                            float fraction=Mathf.Clamp01((hit.distance-.018f)/travel);
                            float when=t+fraction/steps;
                            var arm=Quaternion.Inverse(mid)*(hit.point-offset-translation*when);
                            var motion=translation+(to*arm-from*arm)*steps;
                            Hit(hit.collider,when,hit.point,hit.normal,-Vector3.Dot(motion,hit.normal)/dt);
                        }
                    }
                    // Casts ignore initial overlaps and do not rotate the box.
                    // Test the end pose explicitly so even a pure roll is bounded.
                    int count;
                    while((count=Physics.OverlapBoxNonAlloc(start+delta,half,contacts,to,
                        Physics.DefaultRaycastLayers,QueryTriggerInteraction.Ignore))==contacts.Length)
                        System.Array.Resize(ref contacts,2*count);
                    for(int j=0;j<count;j++)
                    {
                        if(contacts[j] is not MeshCollider mesh) continue;
                        probe.size=size;
                        if(!Physics.ComputePenetration(probe,start+delta,to,mesh,mesh.transform.position,mesh.transform.rotation,
                            out var outwards,out float depth) || depth<.0001f || Grade(mesh,outwards)) continue;
                        bool wasTouching=Physics.ComputePenetration(probe,start,from,mesh,mesh.transform.position,mesh.transform.rotation,
                            out _,out float previous);
                        float extra=depth-(wasTouching?previous:0);
                        if(extra<=.00001f) continue;
                        var n=Quaternion.Inverse(to)*outwards;
                        var p=start+delta-to*Vector3.Scale(half,new Vector3(Mathf.Sign(n.x),Mathf.Sign(n.y),Mathf.Sign(n.z)));
                        if(part<0 || limit>t+1f/steps) Hit(mesh,t,p,outwards,extra*steps/dt);
                    }
                }
            }

            // Spend at most one extra sweep on a glancing impact. Project
            // only the unused translation onto the surface and retest every
            // section from contact, so a second obstacle can block the slide.
            float impact=0;
            for(int pass=0;pass<2;pass++)
            {
                foreach(var b in hull) Check(b.center,b.size,0);
                foreach(var b in fairings) Check(b.center,b.size,0);
                // GearDown is the command, not the current suspension pose.
                for(int i=0;i<4;i++)
                {
                    if(!game.damage.LegIntact(i)) continue;
                    foreach(var member in suspension[i])
                    {
                        var b=member.bounds;
                        if(b.min.y<-.63f) Check(b.center,b.size,i+2);
                    }
                }
                offset+=translation*limit;
                if(part<0)
                {
                    if(pass==0) return 0;
                    break;
                }

                var pose=Quaternion.Slerp(startPose,turn,limit);
                bool timber=obstacle.TryGetComponent<FloraTrunk>(out var trunk);
                if(timber)
                {
                    if(part==0 && (prior*normal).y>.55f && (prior*trunk.transform.up).y<.7f)
                    {
                        timberPoint=Quaternion.Inverse(pose)*(point-offset);
                        timberNormal=normal;
                        // The contact pose is single precision, the flight altitude is double.
                        timberLevel=game.Local.Position.y+(prior*point).y+.0001f;
                    }
                    else trunk.Strike(normal,closing);
                }
                if(angle>.001f) game.StopTurn(prior*pose);
                float hardness=timber ? .37f : obstacle.name=="Fractured basalt" ? 1.16f :
                    obstacle.name=="Tide pools" ? .74f : 1;
                var localPoint=Quaternion.Inverse(pose)*(point-offset);
                float force=game.Local.Hit(game,localPoint,prior*normal,part,hardness,ref velocity,dt,closing);
                impact=Mathf.Max(impact,force);

                if(pass==1 || limit>=1) break;
                translation-=normal*Mathf.Min(0,Vector3.Dot(translation,normal));
                translation*=1-limit;
                if(translation.sqrMagnitude<1e-8f) break;
                dt*=1-limit;
                startPose=turn=pose;
                steps=1;
                angle=swing=sag=0;
                limit=1;
                part=-1;
            }
            move=prior*offset;
            return impact;
        }
    }
}
