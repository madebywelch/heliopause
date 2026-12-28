using UnityEngine;

namespace Heliopause
{
    // Store boot strikes on the surface, independent of the ship pose and
    // camera. Only short offsets are converted back to floats for rendering.
    sealed class FloraPress
    {
        const int Capacity=8;
        readonly (double east,double north,float level,float time,Vector3 axis)[] marks=
            new (double,double,float,float,Vector3)[Capacity];
        readonly Vector4[] prints=new Vector4[Capacity], axes=new Vector4[Capacity];
        Vector3 leftTrail,rightTrail;
        float lastPose=float.NegativeInfinity;
        int next,count;
        CharacterController motor;
        Transform ramp;
        BoxCollider guard;
        readonly Renderer[][] legs=new Renderer[4][];
        readonly Vector4[] supports=new Vector4[8];
        readonly Vector4[] flights=new Vector4[4];

        // Center and half size of a landing foot, empty once it is lost.
        internal (Vector4 center,Vector4 extent) Foot(int leg) => (supports[2*leg],supports[2*leg+1]);

        void Stairs(BoardingSteps steps)
        {
            var run=BoardingSteps.StairRun;
            var normal=Vector3.Cross(Vector3.forward,run);
            var upper=steps.UpperFlight;
            var lower=steps.LowerFlight;
            var start=BoardingSteps.StairOrigin;
            var axis=upper.TransformDirection(run);
            var hinge=upper.TransformPoint(start);
            // Both rails rotate inwards on the same cam. At full extension
            // the volume between them also protects a crew member on the steps.
            float rise=Mathf.Clamp01(Vector3.Dot(upper.TransformDirection(normal),steps.Handrail.TransformDirection(normal)));
            // The passenger stands vertically even on a steep incline.
            // Project the head toward the landing as well as above the tread.
            float clearance=1.86f*Mathf.SmoothStep(0,1,Mathf.InverseLerp(.4f,1,rise));
            float height=Mathf.Max(.12f+.72f*rise,clearance*axis.x);

            // Measured along the inclined stringers, including the hinge
            // cheeks, tread ends, grip returns and the broad nitrile toe.
            void Flight(int index,Transform frame,Vector3 origin,float first,float last)
            {
                var center=frame.TransformPoint(origin+run*((first+last)*.5f)+normal*((height-.46f)*.5f));
                var direction=frame.TransformDirection(run);
                flights[index]=new Vector4(center.x,center.y,center.z,.99f);
                flights[index+1]=new Vector4(direction.x,direction.y,(last-first)*.5f,(height+.46f)*.5f);
            }
            Flight(0,upper,start,Mathf.Min(-.11f,clearance*axis.y),2.18f);
            Flight(2,lower,start-lower.localPosition,2.07f,4.03f);
            Shader.SetGlobalVectorArray("_FloraFlights",flights);
            Shader.SetGlobalVector("_FloraHinge",new Vector4(hinge.x,hinge.y,hinge.z,height));
            Shader.SetGlobalVector("_FloraRampAxis",new Vector4(axis.x,axis.y,Vector3.Dot(axis,steps.RampTip-hinge),.99f));
        }

        // One short straight flight, with room for whoever climbs it.
        void Hoist(BoardingSteps steps)
        {
            const float head=1.1f;
            var (center,run,half)=steps.HoistFlight;
            var up=new Vector3(-run.y,run.x,0)*Mathf.Sign(run.x);
            var middle=center+up*(head*.5f);
            flights[0]=flights[2]=new Vector4(middle.x,middle.y,middle.z,.50f);
            flights[1]=flights[3]=new Vector4(run.x,run.y,half,head*.5f);
            var top=center-run*half;
            Shader.SetGlobalVectorArray("_FloraFlights",flights);
            Shader.SetGlobalVector("_FloraHinge",new Vector4(top.x,top.y,top.z,head));
            Shader.SetGlobalVector("_FloraRampAxis",new Vector4(run.x,run.y,2*half,.50f));
        }

        void Ramp(BoardingSteps steps)
        {
            // The stowed deck covers the hatch. Keep its exclusion attached
            // through folding, telescoping, and the inverted escape position.
            var tip=steps.RampTip;
            var hinge=ramp.position;
            var span=tip-hinge;
            const float sole=.083f;
            float run=Mathf.Sqrt(Mathf.Max(.01f,span.sqrMagnitude-sole*sole));
            var axis=(span*run+new Vector3(-span.y,span.x,0)*sole).normalized;
            var normal=new Vector3(-axis.y,axis.x,0);
            // Both guards move symmetrically. Project a guard's actual rotated
            // box onto the deck normal instead of assuming fully raised rails.
            var rail=guard.transform;
            float top=Vector3.Dot(rail.position-hinge,normal)+.5f*(
                guard.size.y*Mathf.Abs(Vector3.Dot(normal,rail.up))+
                guard.size.z*Mathf.Abs(Vector3.Dot(normal,rail.forward)));
            Shader.SetGlobalVector("_FloraHinge",new Vector4(hinge.x,hinge.y,hinge.z,Mathf.Max(.15f,top+.028f)));
            Shader.SetGlobalVector("_FloraRampAxis",new Vector4(axis.x,axis.y,run,.635f));
        }

        void Ship(BoardingSteps steps)
        {
            if(legs[0]==null)
            {
                if(!steps.Kestrel && !steps.Hoisted)
                {
                    ramp=steps.transform.Find("Boarding ramp");
                    guard=steps.transform.parent.Find("Rail").GetComponent<BoxCollider>();
                }
                var gear=steps.GetComponent<LandingGear>();
                for(int i=0;i<legs.Length;i++)
                    legs[i]=System.Array.ConvertAll(gear.Parts(i),p=>p.GetComponent<Renderer>());
            }
            var tip=steps.RampTip;
            Shader.SetGlobalVector("_FloraRamp",new Vector4(tip.x,tip.y,tip.z,1));
            if(steps.Hoisted) Hoist(steps);
            else if(steps.Kestrel) Stairs(steps);
            else Ramp(steps);
            // Feet compress independently. Do not clear an empty footprint
            // when a strut has sheared off or retracted.
            for(int i=0;i<legs.Length;i++)
            {
                var parts=legs[i];
                if(!parts[0].gameObject.activeInHierarchy)
                {
                    supports[2*i]=Vector4.zero;
                    continue;
                }
                // Only the shoe stands on the growth. A box around the raked
                // strut would cut a bare square out of the plants beside it.
                var bounds=parts[0].bounds;
                float top=bounds.max.y;
                for(int j=1;j<parts.Length;j++)
                {
                    var part=parts[j].bounds;
                    top=Mathf.Max(top,part.max.y);
                    if(part.min.y<bounds.min.y) bounds=part;
                }
                bounds.max=new Vector3(bounds.max.x,top,bounds.max.z);
                var center=bounds.center;
                supports[2*i]=new Vector4(center.x,center.y,center.z,1);
                supports[2*i+1]=bounds.extents+Vector3.one*.025f;
            }
            Shader.SetGlobalVectorArray("_FloraSupports",supports);
        }

        public void Step(Expedition game,Vector3 sole,Vector3 forward)
        {
            var offset=game.Rotation*sole;
            marks[next]=(game.Latitude*OceanWorld.Radius+offset.x,
                game.SurfaceAngle*OceanWorld.Radius+offset.z,game.Local.Position.y+offset.y,Time.time,
                game.Rotation*forward);
            next=(next+1)%Capacity;
            count=Mathf.Min(count+1,Capacity);
        }

        // Let a brushing leaf trail the advancing shin briefly. Reject camera
        // cuts and teleports so the trail never sweeps across unrelated plants.
        static Vector3 Sweep(ref Vector3 lag,Vector3 sole,Vector3 up,float dt)
        {
            if(dt<0 || dt>.20f || (sole-lag).sqrMagnitude>1) lag=sole;
            else lag=Vector3.Lerp(lag,sole,1-Mathf.Exp(-14*dt));
            return Vector3.ClampMagnitude(Vector3.ProjectOnPlane(sole-lag,up),.27f);
        }

        static Vector4 Joint(Vector3 p,float radius) => new(p.x,p.y,p.z,radius);

        bool Legs(Expedition game,bool walking,Vector3 up)
        {
            if(walking && game.Feet!=null &&
                game.Feet.TryLeg(true,out var lk,out var ls) && game.Feet.TryLeg(false,out var rk,out var rs))
            {
                float dt=Time.time-lastPose;
                lastPose=Time.time;
                Shader.SetGlobalVector("_FloraSoleL",Joint(ls,.080f));
                Shader.SetGlobalVector("_FloraSoleR",Joint(rs,.080f));
                Shader.SetGlobalVector("_FloraKneeL",Joint(lk,.096f));
                Shader.SetGlobalVector("_FloraKneeR",Joint(rk,.096f));
                Shader.SetGlobalVector("_FloraSweepL",Sweep(ref leftTrail,ls,up,dt));
                Shader.SetGlobalVector("_FloraSweepR",Sweep(ref rightTrail,rs,up,dt));
                Shader.SetGlobalVector("_FloraToeL",Vector3.ProjectOnPlane(game.Feet.Toe(true),up).normalized);
                Shader.SetGlobalVector("_FloraToeR",Vector3.ProjectOnPlane(game.Feet.Toe(false),up).normalized);
                return true;
            }
            if(!float.IsNegativeInfinity(lastPose)) ClearLegs();
            return false;
        }

        void ClearLegs()
        {
            lastPose=float.NegativeInfinity;
            Shader.SetGlobalVector("_FloraSoleL",Vector4.zero);
            Shader.SetGlobalVector("_FloraSoleR",Vector4.zero);
            Shader.SetGlobalVector("_FloraKneeL",Vector4.zero);
            Shader.SetGlobalVector("_FloraKneeR",Vector4.zero);
        }

        // Follow the rendered load, including the small corrections between
        // network samples. A parked blade and a sleeping yard leave no contact.
        const int Loads=8;
        readonly Matrix4x4[] frames=new Matrix4x4[Loads];
        readonly Vector4[] sizes=new Vector4[Loads];

        void Spoil(Expedition game)
        {
            var yards=game.Home?.Near;
            var eye=game.eyes.transform.position;
            int live=0;
            var reach=new Bounds();
            for(int i=0;yards!=null && i<yards.Count;i++)
            {
                var yard=yards[i];
                if(!yard.Awake) break;
                if(yard.Yard==null) continue;
                foreach(var pair in yard.Yard.Models.Values)
                foreach(var robot in pair)
                {
                    var (at,box)=robot.Spoil;
                    if(!at) continue;
                    var center=at.TransformPoint(box.center);
                    float distance=(center-eye).sqrMagnitude;
                    // Nearest visible loads first, independent of pad order.
                    int j=live;
                    while(j>0 && sizes[j-1].w>distance)
                    {
                        if(j<Loads) { frames[j]=frames[j-1]; sizes[j]=sizes[j-1]; }
                        j--;
                    }
                    if(j==Loads) continue;
                    frames[j]=Matrix4x4.TRS(center,at.rotation,Vector3.one).inverse;
                    sizes[j]=Joint(Vector3.Scale(box.extents,at.lossyScale)+Vector3.one*.012f,distance);
                    if(live==0) reach=new Bounds(center,Vector3.zero);
                    else reach.Encapsulate(center);
                    if(live<Loads) live++;
                }
            }
            Shader.SetGlobalVector("_FloraSpoil",Joint(reach.center,live));
            if(live==0) return;
            Shader.SetGlobalVector("_SpoilSpan",reach.extents+Vector3.one*3);
            Shader.SetGlobalMatrixArray("_ToSpoil",frames);
            Shader.SetGlobalVectorArray("_SpoilHalf",sizes);
        }

        public void Apply(Expedition game,Quaternion inverse,double east,double north,float height)
        {
            int live=0;
            var up=inverse*Vector3.up;
            var trail=new Bounds();
            while(live<count)
            {
                var mark=marks[(next+Capacity-1-live)%Capacity];
                float age=Time.time-mark.time;
                if(age<0 || age>=2) break;
                var p=inverse*new Vector3((float)(mark.east-east),mark.level-height,(float)(mark.north-north));
                // Critically damped recovery, with a smooth zero at expiry.
                float t=4*age;
                float release=(1+t)*Mathf.Exp(-t)*Mathf.SmoothStep(0,1,(2-age)*2);
                if(live==0) trail.center=p;
                else trail.Encapsulate(p);
                axes[live]=Vector3.ProjectOnPlane(inverse*mark.axis,up).normalized;
                prints[live++]=new Vector4(p.x,p.y,p.z,release);
            }
            count=live;
            if(live>0)
            {
                Shader.SetGlobalVectorArray("_FloraPrints",prints);
                Shader.SetGlobalVectorArray("_FloraAxes",axes);
                Shader.SetGlobalVector("_FloraTrail",trail.center);
                Shader.SetGlobalVector("_FloraSpan",trail.extents+Vector3.one*.95f);
            }
            if(!motor) motor=game.GetComponent<CharacterController>();
            var feet=game.transform.position;
            bool walking=game.Seat==Expedition.Station.Walking && game.Outside &&
                motor && (motor.enabled || game.Feet?.GravityWalk==true);
            Shader.SetGlobalVector("_FloraWalker",new Vector4(feet.x,feet.y,feet.z,walking?motor.height:0));
            if(game.Afield is Vehicle trike)
            {
                var frame=trike.Root;
                Shader.SetGlobalMatrix("_FloraToTrike",frame.worldToLocalMatrix);
                Shader.SetGlobalVector("_FloraTrike",Joint(frame.position,trike.Riding?1.81f:1.14f));
            }
            else Shader.SetGlobalVector("_FloraTrike",Vector4.zero);
            bool legsActive=Legs(game,walking,up);
            Ship(game.steps);
            Spoil(game);
            game.Crew?.Get<CrewTracks>()?.Apply();
            Shader.SetGlobalVector("_FloraContact",new Vector4(1,live,walking?motor.radius:0,legsActive?1:0));
        }

        public void Reset()
        {
            CrewTracks.Clear();
            Shader.SetGlobalVector("_FloraSpoil",Vector4.zero);
            count=next=0;
            ClearLegs();
            Shader.SetGlobalVector("_FloraWalker",Vector4.zero);
            Shader.SetGlobalVector("_FloraTrike",Vector4.zero);
            Shader.SetGlobalVector("_FloraContact",Vector4.zero);
        }
    }
}
