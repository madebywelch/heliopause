using UnityEngine;

namespace Heliopause
{
    internal sealed class TrikeTether
    {
        public const float Capacity=1200, Reach=12, Couple=2;
        readonly TrikeHose line=new();
        readonly System.Func<Vector3[],bool> clear;
        internal Vector3 Coupling => line.Coupling;
        internal float Slack {get;private set;}
        readonly Expedition game;
        readonly CargoTrike trike;
        readonly RaycastHit[] hits=new RaycastHit[8];
        Transform spine,riderSpine;
        double air=Capacity;

        public float Seconds => (float)air;
        internal void Service(ShipAir hold,PowerSupply power,ref double fuel,float dt) =>
            CargoTrike.Transfer(hold,power,ref fuel,ref air,dt);
        public bool Connected {get;private set;}
        public bool ShowDisplay {get;private set;}
        public float Distance {get;private set;}

        public TrikeTether(Expedition game,CargoTrike trike)
        {
            this.game=game;
            this.trike=trike;
            clear=Clear;
        }

        public void Restore(float seconds)
        {
            air=float.IsFinite(seconds)?Mathf.Clamp(seconds,0,Capacity):0;
            Disconnect();
        }

        void Disconnect()
        {
            Connected=ShowDisplay=false;
            line.Hide();
        }

        // LifeSupport charges the suit for only the unserved part of a breath,
        // even if the trike bottle runs out midway through a long update.
        public double Tick(float dt,double demand)
        {
            if(!trike.Available || trike.Docked)
            {
                Disconnect();
                return demand;
            }
            if(demand<=0 || !trike.Riding && !game.Outside || !trike.Model.AirPort)
            {
                Disconnect();
                return demand;
            }
            var port=trike.Model.AirPort;
            var belt=Belt(port.position);
            Distance=Vector3.Distance(port.position,belt);
            // The breakaway fitting releases without applying force to the
            // walker. Reconnection requires returning to the coupler.
            if(air<=0 || Distance>Reach || !(Connected || trike.Riding || Distance<=Couple) ||
               !Route(port,belt,dt))
            {
                Disconnect();
                ShowDisplay=Distance<=4;
                return demand;
            }
            var used=System.Math.Min(air,demand);
            air-=used;
            if(air<=0)
            {
                Disconnect();
                ShowDisplay=true;
            }
            else
            {
                Connected=ShowDisplay=true;
                line.Render(port);
            }
            return demand-used;
        }

        // A sliding belt fitting faces the supply as the wearer turns. The
        // animated spine follows crouch and step height.
        Vector3 Belt(Vector3 source)
        {
            if(trike.Riding)
            {
                if(!riderSpine) riderSpine=trike.Root.Find("Trike rider/Suit/Spine");
                // Use the right hip to clear the seated pilot's life pack.
                return riderSpine?riderSpine.TransformPoint(new(.165f,.1f,-.07f)):
                    trike.Root.TransformPoint(new(.11f,.815f,-.213f));
            }
            if(!spine && game.suit) spine=game.suit.Find("Spine");
            var frame=spine?spine:game.transform;
            var center=frame.TransformPoint(new Vector3(0,spine ? .10f : .975f,-.013f));
            var delta=source-center;
            var offset=new Vector2(Vector3.Dot(delta,frame.right)/.19f,Vector3.Dot(delta,frame.forward)/.132f).normalized;
            return center+frame.right*(offset.x*.182f)+frame.forward*(offset.y*.126f);
        }

        bool Route(Transform port,Vector3 belt,float dt)
        {
            var up=Quaternion.Inverse(game.Rotation)*Vector3.up;
            // Pay out slowly on the far side of a rise. Reel in immediately
            // if the moving ramp or ground would cut through the hanging line.
            float target=Connected?Mathf.MoveTowards(Slack,1,Mathf.Max(0,dt)*1.4f):1;
            if(!line.Curve(port,belt,up,trike.Riding,target,dt)) return false;
            float safe=trike.Riding?target:line.Fit(target,Slack,clear);
            if(safe<0) return false;
            Slack=safe;
            return true;
        }

        bool Clear(Vector3[] path)
        {
            // Cover the rendered arc with short swept sections. The extra
            // radius contains the intermediate ring's deviation from its chord.
            for(int i=0;i<path.Length-1;i+=2)
            {
                Vector3 d=path[i+2]-path[i];
                float length=d.magnitude;
                if(length<.0001f) continue;
                float radius=.024f+Vector3.Cross(path[i+1]-path[i],d).magnitude/length;
                int n=Physics.SphereCastNonAlloc(path[i],radius,d/length,hits,length,
                    Physics.DefaultRaycastLayers,QueryTriggerInteraction.Ignore);
                if(n==hits.Length) return false;
                for(int j=0;j<n;j++)
                {
                    var item=hits[j].collider.transform;
                    if(!item.IsChildOf(game.transform)) return false;
                }
            }
            return true;
        }

        public void Dispose() => line.Dispose();
    }

    // A remote line only draws the owner's selected arc. It must never run
    // a second local obstruction test or draw from an observer's oxygen.
    internal sealed class TrikeHose
    {
        const int Segments=32, Sides=10;
        readonly Vector3[] guide=new Vector3[Segments+1], deflection=new Vector3[Segments+1];
        Vector3 previous;
        bool moving;
        float amplitude,phase;
        readonly Vector3[] path=new Vector3[Segments+1];
        readonly Vector3[] vertices=new Vector3[(Segments+1)*Sides], normals=new Vector3[(Segments+1)*Sides];
        readonly Vector2[] circle=new Vector2[Sides];
        Mesh mesh;
        MeshRenderer hose;
        internal Vector3[] Path => path;
        internal Vector3 Coupling => path[Segments];

        internal void Hide()
        {
            moving=false;
            amplitude=0;
            if(hose) hose.enabled=false;
        }

        internal bool Curve(Transform port,Vector3 belt,Vector3 up,bool riding,float slack,float dt) =>
            Curve(port.position,port.forward,belt,up,riding,slack,dt);

        // Separate a raised lead over the cargo and instruments from the
        // gravity-driven span. Motion excites a traveling ripple that dies out
        // after the wearer stops, including in the remote deck frame.
        internal bool Curve(Vector3 start,Vector3 outlet,Vector3 belt,Vector3 up,bool riding,float slack,float dt)
        {
            Vector3 chord=belt-start;
            float length=chord.magnitude;
            if(!(length>=.001f && length<=TrikeTether.Reach+.02f)) return false;
            dt=float.IsFinite(dt)?Mathf.Clamp(dt,0,.1f):0;
            var sample=riding?start:chord;
            float speed=moving && dt>.0001f?(sample-previous).magnitude/dt:0;
            previous=sample;
            moving=true;
            float excite=Mathf.Clamp01(speed/(riding?7:2.5f));
            amplitude=Mathf.Lerp(amplitude,excite,1-Mathf.Exp(-(excite>amplitude?9:3)*dt));
            phase=Mathf.Repeat(phase+dt*(7+3*amplitude),2*Mathf.PI);
            var side=Vector3.Cross(up,chord).normalized;
            float tension=Mathf.SmoothStep(0,1,Mathf.InverseLerp(TrikeTether.Reach,9,length));
            float drop=(riding ? .065f : Mathf.Min(1.25f,.195f*length))*tension;
            float rise=Mathf.Min(.31f,.08f+length*.54f);
            for(int i=0;i<=Segments;i++)
            {
                float t=(float)i/Segments;
                float span=t*t*(3-2*t);
                float arch=4*t*(1-t);
                float distance=length*span;
                float wave=phase-(1-t)*Mathf.Min(14,length*3);
                float lead=riding?1:1-Mathf.SmoothStep(0,1,(distance-.45f)*.55f);
                float released=riding?1:Mathf.SmoothStep(0,1,(distance-.5f)/1.45f);
                guide[i]=start+chord*span+outlet*(rise*arch*lead);
                float sway=amplitude*arch*tension*(riding ? .014f : .036f);
                deflection[i]=side*(sway*Mathf.Sin(wave))-
                    up*(drop*arch*released+sway*.6f*Mathf.Cos(wave));
            }
            guide[Segments]=belt;
            guide[1]=start+outlet*.032f;
            deflection[1]=Vector3.zero;
            Hang(slack);
            return true;
        }

        internal float Fit(float desired,float previous,System.Func<Vector3[],bool> clear)
        {
            if(clear(path)) return desired;
            // A still hose that is already just above a surface must not
            // bounce between two bisection steps while the reel pays out.
            if(previous>0 && previous<desired)
            {
                Hang(previous);
                if(clear(path)) return previous;
            }
            Hang(0);
            if(!clear(path)) return -1;
            float low=0,high=desired;
            for(int i=0;i<5;i++)
            {
                float test=(low+high)*.5f;
                Hang(test);
                if(clear(path)) low=test;
                else high=test;
            }
            Hang(low);
            return low;
        }

        void Hang(float slack)
        {
            for(int i=0;i<=Segments;i++) path[i]=guide[i]+deflection[i]*slack;
            // Keep the ferrule's last ring distinct even on a short bend.
            var end=path[Segments];
            path[Segments-1]=end+Vector3.ClampMagnitude((path[Segments-2]-end)*.75f,.032f);
        }

        void Build(Transform port)
        {
            var root=new GameObject("Air hose");
            root.transform.SetParent(port,false);
            mesh=new Mesh{name="Trike air hose"};
            mesh.MarkDynamic();
            mesh.vertices=vertices;
            var tube=new int[(Segments-2)*Sides*6];
            var ends=new int[2*Sides*6];
            for(int j=0;j<Sides;j++)
            {
                float angle=2*Mathf.PI*j/Sides;
                circle[j]=new Vector2(Mathf.Cos(angle),Mathf.Sin(angle));
                for(int i=0;i<Segments;i++)
                {
                    int a=i*Sides+j,b=i*Sides+(j+1)%Sides;
                    bool cap=i==0 || i==Segments-1;
                    var indices=cap?ends:tube;
                    int index=((cap?(i==0?0:1):i-1)*Sides+j)*6;
                    indices[index]=a; indices[index+1]=b; indices[index+2]=a+Sides;
                    indices[index+3]=b; indices[index+4]=b+Sides; indices[index+5]=a+Sides;
                }
            }
            mesh.subMeshCount=2;
            mesh.SetTriangles(tube,0);
            mesh.SetTriangles(ends,1);
            root.AddComponent<MeshFilter>().sharedMesh=mesh;
            hose=root.AddComponent<MeshRenderer>();
            hose.sharedMaterials=new[]{FreightCase.Palette[FreightCase.Lock],FreightCase.Palette[FreightCase.Steel]};
        }

        internal void Render(Transform port)
        {
            if(!hose) Build(port);
            hose.enabled=true;
            for(int i=0;i<=Segments;i++) path[i]=port.InverseTransformPoint(path[i]);
            // Start normal to the bend at the standpipe. A fixed axis twists
            // the crimp when the line points sideways at full extension.
            var axis=Vector3.Cross(path[1],path[Segments]).normalized;
            if(axis.magnitude==0) axis=Vector3.right;
            for(int i=0;i<=Segments;i++)
            {
                var tangent=(path[Mathf.Min(i+1,Segments)]-path[Mathf.Max(i-1,0)]).normalized;
                axis=Vector3.ProjectOnPlane(axis,tangent).normalized;
                var other=Vector3.Cross(tangent,axis);
                float radius=i<=1 || i>=Segments-1 ? .019f : .012f;
                for(int j=0;j<Sides;j++)
                {
                    int k=i*Sides+j;
                    normals[k]=axis*circle[j].x+other*circle[j].y;
                    vertices[k]=path[i]+normals[k]*radius;
                }
            }
            mesh.SetVertices(vertices);
            mesh.SetNormals(normals);
        }

        public void Dispose()
        {
            if(hose) Object.Destroy(hose.gameObject);
            if(mesh) Object.Destroy(mesh);
        }
    }

    public sealed partial class Instruments
    {
        void TrikeAirDisplay(float h,TrikeTether hose)
        {
            float x=31,y=h-117;
            bool feeding=hose.Connected;
            float left=feeding?hose.Seconds:game.SuitSeconds;
            var tint=feeding && hose.Distance<TrikeTether.Reach-2 && left>60?water:amber;
            Fill(x,y,263,87,panel);
            Fill(x,y,3,87,tint);
            Text(x+16,y+5,feeding?"TRIKE OXYGEN":"SUIT OXYGEN",13,tint,133);
            Text(x+151,y+3,Avionics.TimeLeft(left/(1+game.Exposure.SuitDrain)),17,frost,105,true);
            Fill(x+16,y+37,229,3,line);
            Fill(x+16,y+37,229*(feeding?left/TrikeTether.Capacity:game.Air/100),3,tint);
            if(feeding)
            {
                Text(x+16,y+48,$"Line {hose.Distance:0.0} / {TrikeTether.Reach} m",14,tint,132);
                Text(x+148,y+48,$"Suit {game.Air:0}%",14,muted,105,true);
            }
            else
                Text(x+16,y+48,hose.Seconds<=0?"R   Connect in sealed hold":
                    hose.Distance<=TrikeTether.Couple?"Air line obstructed":
                    $"Within {TrikeTether.Couple} m to reconnect",14,frost,232);
        }
    }
}
