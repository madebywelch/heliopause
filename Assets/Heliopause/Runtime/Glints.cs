using System;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.Rendering;
using static Heliopause.OceanWorld;
using static UnityEngine.Mathf;
using Object=UnityEngine.Object;

namespace Heliopause
{
    // Perches belong to the actual triangles of a wet leaf, the mouth of
    // a vent or a Nightlamp cap. All plants of one lineage share a mesh.
    internal sealed class GlintBed
    {
        readonly struct Perch
        {
            internal readonly Vector3 a,b,c,up;
            internal Perch(Vector3 a,Vector3 b,Vector3 c)
            {
                (this.a,this.b,this.c)=(a,b,c);
                var n=Vector3.Cross(b-a,c-a);
                up=n.sqrMagnitude<1e-16f?Vector3.up:n*(Sign(n.y)/Sqrt(n.sqrMagnitude));
            }
            internal Vector3 Point(uint seed)
            {
                float x=.13f+.61f*Hash(seed+1),y=(1-x)*(.16f+.68f*Hash(seed+2));
                return a+(b-a)*x+(c-a)*y;
            }
        }

        readonly List<Perch> surface=new(48),lamps=new();
        internal bool Empty => surface.Count==0;
        internal void Face(Vector3 a,Vector3 b,Vector3 c,bool lamp) =>
            (lamp?lamps:surface).Add(new Perch(a,b,c));

        internal (Vector3 seat,Vector3 up) Rest(uint seed,bool lamp)
        {
            var faces=lamp && lamps.Count>0?lamps:surface;
            var face=faces[Min(faces.Count-1,(int)(Hash(seed)*faces.Count))];
            return (face.Point(seed),face.up);
        }

        internal static GlintBed Leaves(Mesh plant)
        {
            var bed=new GlintBed();
            var p=plant.vertices;
            var uv=plant.uv;
            var faces=plant.triangles;
            for(int i=0;i<faces.Length;i+=3)
            {
                int a=faces[i],b=faces[i+1],c=faces[i+2];
                if(uv[c].y<.99f || p[c].y<.083f || uv[a].y<.32f || uv[b].y<.32f) continue;
                bed.Face(p[c],p[a],p[b],false);
            }
            return bed;
        }
    }

    public sealed partial class FloraField
    {
        // Consult only already drawn moss around the eye. Sampling the field
        // also removes a patch when its plant is dug up, crushed or snowed in.
        internal void GlintSites(Glints swarm,Vector3 eye,double x,double z,float y)
        {
            if(world!=2 || seed!=Seed(2) || !forest || game.Sun.Direction.y<=0 || game.weather.Snow==null) return;
            double e=x+eye.x,n=z+eye.z;
            var grass=layers[3];
            float rain=game.weather.LocalAir.Rain;
            for(int i=(int)Math.Floor((e-Glints.Range)/GrassSide);i<=(int)Math.Floor((e+Glints.Range)/GrassSide);i++)
            for(int j=(int)Math.Floor((n-Glints.Range)/GrassSide);j<=(int)Math.Floor((n+Glints.Range)/GrassSide);j++)
            {
                var patch=grass.At(i,j);
                if(patch.x!=i || patch.z!=j || !patch.submitted) continue;
                var offset=new Vector3((float)(i*(double)GrassSide-x),-y,(float)(j*(double)GrassSide-z));
                foreach(ref readonly var plant in patch.plants[..patch.count])
                {
                    // Settled leaves only. Juvenile, dying and dwarf fronds unfurl
                    // or droop substantially away from their resting triangles.
                    if(plant.drawn!=1 || plant.thaw<.995f || plant.harm.Dead || plant.scale<.38f ||
                        plant.ecology.Age is <.16f or >.75f || plant.ecology.Mutation==FloraMutation.Dwarf ||
                        Hash(plant.lineageSite^0x814ca317u)>.09f) continue;
                    var root=offset+plant.root;
                    if((root-eye).sqrMagnitude>=Glints.Range*Glints.Range) continue;
                    var surface=game.weather.Snow.On(x+root.x,z+root.z,plant.ground,plant.rotation*Vector3.up);
                    if(surface.depth>.005f || plant.water+.31f*Max(rain,surface.wet)<.60f) continue;
                    var model=batches[3*plant.line].mesh;
                    if(model) swarm.Moss(model,plant.lineageSite,root,plant.rotation,plant.scale,plant.brush);
                }
            }
        }
    }

    internal sealed partial class HearthField
    {
        Glints glints;

        void DrawGlints(double now,FloraField moss)
        {
            var turn=game.Rotation;
            var eye=turn*game.eyes.transform.position;
            glints??=new Glints();
            glints.Begin(eye);
            for(int i=0;i<Active;i++)
            {
                var h=homes[i];
                if(h.distance>6 || h.heat<.35f) continue;
                for(int k=0;k<3;k++)
                {
                    var vent=h.vents[k];
                    if((h.wound.At-vent).magnitude<h.wound.Hole(now)+.25f) continue;
                    var anchor=turn*h.root+vent;
                    glints.Vent(h.shell.lips[k],h.site.Seed+(uint)k,anchor,vent,h.glow,h.heat);
                }
            }
            moss?.GlintSites(glints,eye,east,north,height);
            if(!glints.Present) return;
            if(game.Outside && game.Feet!=null)
            {
                if(game.Feet.TryLeg(true,out _,out var left)) glints.Boot(turn*left);
                if(game.Feet.TryLeg(false,out _,out var right)) glints.Boot(turn*right);
            }
            var crew=game.Crew;
            if(crew!=null && crew.Active)
            foreach(var pilot in crew.Pilots)
            {
                if(pilot.Peer==crew.LocalPeer || !pilot.Heard || !pilot.Frame.Outside || pilot.Frame.Lost) continue;
                var captain=crew.Pilot(pilot.Aboard);
                if(captain==null) continue;
                ref var f=ref captain.Frame;
                if(f.World!=2 || f.Orbit || f.InTransfer || f.Lost) continue;
                glints.Boot(new Vector3((float)(f.Latitude*Radius-east),(float)f.Altitude-height,
                    (float)CrewMortality.LongitudeDelta(f.World,f.Longitude*Radius-north))+f.Rotation*pilot.Frame.Feet);
            }
            glints.Draw(Thatch,Quaternion.Inverse(turn),now,game.weather.LocalAir.SurfaceWind);
        }
    }

    // A patch is a close-range effect. A site and the shared clock determine
    // every rest and hop. Only a boot's brief disturbance needs local memory.
    internal sealed partial class Glints : IDisposable
    {
        internal const float Range=2.65f;
        const int Sites=4,Group=64;
        struct Site
        {
            internal GlintBed bed;
            internal uint key;
            internal Vector3 root,origin,boot,lean;
            internal Quaternion turn;
            internal float scale,glow,distance,near,activity;
            internal bool vent;
            internal (Vector3 pos,Vector3 up) Perch(uint seed,bool lamp)
            {
                var (seat,up)=bed.Rest(seed,lamp);
                return ((turn*(seat-origin)+lean*seat.y)*scale,turn*up);
            }
        }
        struct Alarm
        {
            internal uint key;
            internal double when,seen;
            internal Vector3 from;
            internal bool close;
        }
        readonly Site[] sites=new Site[Sites];
        readonly Alarm[] alarms=new Alarm[Sites*2];
        readonly Dictionary<Mesh,GlintBed> leaves=new();
        Vector3 eye;
        float limit;
        int count;
        internal bool Present => count>0;

        internal void Begin(Vector3 camera)
        {
            count=0;
            limit=Range*Range;
            eye=camera;
        }

        internal void Vent(GlintBed bed,uint key,Vector3 root,Vector3 mouth,float glow,float heat)
            => Add(bed,key,root,mouth,Quaternion.identity,1,glow,heat,true);

        internal void Moss(Mesh plant,uint key,Vector3 root,Quaternion turn,float scale,Vector2 brush)
        {
            if(!leaves.TryGetValue(plant,out var bed)) leaves[plant]=bed=GlintBed.Leaves(plant);
            Add(bed,key,root,Vector3.zero,turn,scale,0,1,false,new Vector3(brush.x,-.45f*brush.sqrMagnitude,brush.y));
        }

        void Add(GlintBed bed,uint key,Vector3 root,Vector3 origin,Quaternion turn,float scale,float glow,float activity,bool vent,Vector3 lean=default)
        {
            if(bed==null || bed.Empty) return;
            float d=(eye-root).sqrMagnitude;
            if(d>=limit) return;
            // The nearest omitted clump sets the fade. Crossing another
            // patch must not swap an entire visible group in one frame.
            if(count==Sites) limit=Max(d,sites[Sites-1].distance);
            int slot=count;
            while(slot>0 && d<sites[slot-1].distance)
            {
                if(slot<Sites) sites[slot]=sites[slot-1];
                slot--;
            }
            if(slot==Sites) return;
            sites[slot]=new Site { bed=bed,key=key,root=root,origin=origin,turn=turn,scale=scale,glow=glow,
                activity=activity,vent=vent,lean=lean,distance=d,near=float.PositiveInfinity };
            count=Min(count+1,Sites);
        }

        internal void Boot(Vector3 p)
        {
            for(int i=0;i<count;i++)
            {
                ref var s=ref sites[i];
                var offset=p-s.root;
                if(Abs(offset.y)>.25f || offset.sqrMagnitude>=s.near) continue;
                s.boot=offset;
                s.near=offset.sqrMagnitude;
            }
        }

        Alarm Startle(in Site s,double now)
        {
            int index=0;
            for(int i=0;i<alarms.Length;i++)
            {
                if(alarms[i].key==s.key) { index=i; break; }
                if(alarms[i].seen<alarms[index].seen) index=i;
            }
            ref var alarm=ref alarms[index];
            if(alarm.key!=s.key || now<alarm.seen)
                alarm=new Alarm { key=s.key,when=double.NegativeInfinity };
            if(s.near<.48f*.48f && !alarm.close && now>alarm.when+5.3)
            {
                alarm.when=now;
                alarm.from=s.boot;
                alarm.close=true;
            }
            if(s.near>.69f*.69f) alarm.close=false;
            alarm.seen=now;
            return alarm;
        }

        // Each endpoint shifted by the wind and the jump height must still
        // be inside the vent's half metre of warm air. Their convex hull
        // contains the entire parabola, including on an uphill lip.
        static float Ceiling(Vector3 p,Vector3 drift)
        {
            p+=drift;
            return Sqrt(Max(0,.498f*.498f-p.x*p.x-p.z*p.z))-p.y;
        }

        readonly struct Route
        {
            readonly (Vector3 pos,Vector3 up) a,b;
            readonly float height;
            readonly Vector3 drift;
            internal readonly float duration;

            internal Route((Vector3 pos,Vector3 up) a,(Vector3 pos,Vector3 up) b,
                float peak,float flight,Vector3 drift,bool vent)
            {
                (this.a,this.b,this.drift)=(a,b,drift);
                height=vent?Max(.01f,Min(peak,Min(Ceiling(a.pos,drift),Ceiling(b.pos,drift)))):peak;
                duration=flight*Sqrt(height);
            }

            internal (Vector3 pos,Vector3 up) Hop(float t)
            {
                float arc=4*t*(1-t);
                var p=Vector3.LerpUnclamped(a.pos,b.pos,t)+(Vector3.up*height+drift)*arc;
                return (p,Vector3.LerpUnclamped(a.up,b.up,t).normalized);
            }
        }

        // With Lumen's gravity a 30 cm hop lasts just over a second.
        static (Vector3 pos,Vector3 up) Leap(in Site s,in Alarm alarm,uint id,double now,float flight,Vector3 drift)
        {
            bool lamp=s.vent && Hash(id+5)<.74f*s.glow;
            var a=s.Perch(id,lamp);
            var b=s.Perch(id+101,lamp);
            float pause=6+15*Hash(id+7);
            float height=.238f+.062f*Hash(id+13);
            var regular=new Route(a,b,height,flight,drift,s.vent);
            double offset=2*pause*Hash(id+11);
            double phase=(now+offset)%(2*pause);
            float t=phase>=pause?(float)(phase-pause):(float)phase;
            double startled=alarm.when+.15f*Hash(id+17);
            if(now>=startled && now<startled+5.3)
            {
                // Wait for touchdown before reacting. Then choose the most
                // sheltered of several nearby perches away from the boot.
                double start=(startled+offset)%(2*pause);
                var here=start<pause?b:a;
                double leave=startled+Math.Max(0,regular.duration-start%pause);
                if(now>=leave)
                {
                    var far=here;
                    for(uint k=2;k<=5;k++)
                    {
                        var next=s.Perch(unchecked(id+101*k),false);
                        if((next.pos-alarm.from).sqrMagnitude>(far.pos-alarm.from).sqrMagnitude) far=next;
                    }
                    var outwards=new Route(here,far,height,flight,drift,s.vent);
                    if(now<leave+outwards.duration) return outwards.Hop((float)(now-leave)/outwards.duration);
                    // Rejoin the shared schedule on a stationary footfall.
                    // Retiming the return avoids a snap on a late observer.
                    double ready=leave+1.56+.34*Hash(id+9);
                    double home=(ready+1.13+offset)%(2*pause);
                    var back=new Route(far,home<pause?b:a,height,flight,drift,s.vent);
                    double end=ready+1.13+Math.Max(0,regular.duration-home%pause);
                    if(now<=end-back.duration) return far;
                    if(now<end) return back.Hop(1-(float)(end-now)/back.duration);
                }
            }
            return phase<pause ? t<regular.duration?regular.Hop(t/regular.duration):b
                : t<regular.duration?regular.Hop(1-t/regular.duration):a;
        }

        // The hearth can raise a brood in two or three local days. Across
        // the tundra a single brood survives most of an Earth year. Phase
        // each animal separately so a patch never turns over all at once.
        static uint Individual(in Site s,int j,double now,out float growth)
        {
            uint slot=unchecked(s.key+(uint)j*0x9e3779b9u);
            double life=s.vent?(2+Hash(slot+29))*SolarSystem.DayOf(2):(290+75*Hash(slot+29))*86400;
            double t=now/life+Hash(slot+31);
            int brood=(int)Math.Floor(t);
            float age=(float)(t-brood);
            growth=SmoothStep(0,1,Min(age/.18f,(1-age)/.018f));
            return unchecked(slot+(uint)brood*0x85ebca6bu);
        }

        // One moving mesh at true scale. Six small feet and two projecting
        // feelers keep the silhouette readable against the backlit caps.
        const int Loops=6,Sides=6,Limbs=8,Body=Loops*Sides+Limbs*3,Capacity=Sites*Group;
        const int Indices=(Loops-1)*Sides*6+Limbs*3;
        Vector3[] points,normals;
        readonly Vector3[] shape=new Vector3[Body],shade=new Vector3[Body];
        readonly MaterialPropertyBlock properties=new();
        Mesh mesh;
        int drawn;

        void Build()
        {
            mesh=new Mesh {name="Glints",hideFlags=HideFlags.HideAndDontSave};
            mesh.MarkDynamic();
            points=new Vector3[Capacity*Body];
            normals=new Vector3[points.Length];
            mesh.vertices=points;
            var colors=new Color32[points.Length];
            var uv=new Vector2[points.Length];
            var triangles=new int[Capacity*Indices];
            for(int i=0;i<Loops;i++)
            {
                float z=i switch {0=>-1.50f,1=>-.83f,2=>-.10f,3=>.56f,4=>1.05f,_=>1.5f};
                float r=i switch {0 or 5=>0,1=>.55f,2=>.59f,3=>.36f,_=>.44f};
                for(int j=0;j<Sides;j++)
                {
                    int v=i*Sides+j;
                    float a=j*(2*PI/Sides);
                    shade[v]=new Vector3(Sin(a),Cos(a),0);
                    shape[v]=new Vector3(0,.61f,z)+shade[v]*r;
                }
            }
            for(int k=0;k<2;k++)
            {
                int v=Loops*Sides+k*3;
                int side=k*2-1;
                shape[v]=new Vector3(side*.15f,.68f,1.15f);
                shape[v+1]=new Vector3(side*.26f,.68f,1.15f);
                shape[v+2]=new Vector3(side*.68f,1.03f,1.94f);
                shade[v]=shade[v+1]=shade[v+2]=Vector3.up;
                for(int leg=0;leg<3;leg++)
                {
                    int foot=Loops*Sides+6+(k*3+leg)*3;
                    float z=.40f*leg-.39f;
                    shape[foot]=new Vector3(side*.24f,.54f,z-.074f);
                    shape[foot+1]=new Vector3(side*.24f,.54f,z+.074f);
                    shape[foot+2]=new Vector3(side*(leg==1?.96f:.87f),.015f,z*1.91f);
                    shade[foot]=shade[foot+1]=shade[foot+2]=Vector3.up;
                }
            }
            int t=0;
            for(int n=0;n<Capacity;n++)
            {
                int at=n*Body;
                for(int k=0;k<Loops*Sides;k++)
                {
                    int j=k%Sides;
                    float shine=j==0?.88f:j is 1 or 5?.34f:.12f;
                    shine*=(k/Sides) switch {0=>.34f,2=>.70f,3=>.40f,4=>j==0?.70f:.19f,_=>1};
                    colors[at+k]=new Color(.40f*shine,.78f*shine,shine);
                    uv[at+k]=new Vector2(1,.56f*shine);
                    if(k<Sides) continue;
                    int a=at+k,b=j==Sides-1?a+1-Sides:a+1;
                    triangles[t++]=a-Sides; triangles[t++]=a; triangles[t++]=b;
                    triangles[t++]=a-Sides; triangles[t++]=b; triangles[t++]=b-Sides;
                }
                for(int k=Loops*Sides;k<Body;k++)
                {
                    colors[at+k]=new Color(.08f,.15f,.19f);
                    uv[at+k]=new Vector2(1,.05f);
                    triangles[t++]=at+k;
                }
            }
            mesh.colors32=colors;
            mesh.uv=uv;
            mesh.triangles=triangles;
        }

        void BodyAt(int index,Vector3 p,Vector3 up,float turn,float size)
        {
            var side=Vector3.Cross(up,new Vector3(Sin(turn),0,Cos(turn))).normalized;
            var forward=Vector3.Cross(side,up);
            int v=index*Body;
            var a=side*size;
            var b=up*size;
            var c=forward*size;
            for(int i=0;i<Body;i++,v++)
            {
                var q=shape[i];
                points[v]=new Vector3(p.x+a.x*q.x+b.x*q.y+c.x*q.z,
                    p.y+a.y*q.x+b.y*q.y+c.y*q.z,p.z+a.z*q.x+b.z*q.y+c.z*q.z);
                normals[v]=side*shade[i].x+up*shade[i].y;
            }
        }

        internal void Draw(Material material,Quaternion rotation,double now,Vector3 wind)
        {
            if(!mesh) Build();
            float flight=Sqrt(8/Orbit.GravityAt(0));
            var drift=Vector3.ClampMagnitude(new Vector3(wind.x,0,wind.z)*.0025f,.038f);
            float glow=0,edge=Sqrt(limit);
            for(int i=0;i<count;i++)
            {
                ref var s=ref sites[i];
                var alarm=Startle(s,now);
                float fade=InverseLerp(Min(1.75f,edge-.32f),edge,Sqrt(s.distance));
                float size=.001f*SmoothStep(1,0,fade)*s.activity;
                glow=Max(glow,s.glow);
                for(int j=0;j<Group;j++)
                {
                    uint id=Individual(s,j,now,out float growth);
                    var (p,n)=Leap(s,alarm,id,now,flight,drift);
                    float angle=2*PI*Hash(id+19)+.29f*Sin((float)(now%1200)*2.8f+Hash(id+21)*13);
                    BodyAt(i*Group+j,s.root+p,n,angle,size*growth*(.91f+.18f*Hash(id+23)));
                }
            }
            if(count!=drawn)
            {
                mesh.SetSubMesh(0,new SubMeshDescriptor(0,Indices*Group*count),MeshUpdateFlags.DontRecalculateBounds);
                drawn=count;
            }
            mesh.vertices=points;
            mesh.normals=normals;
            mesh.bounds=new Bounds(eye,Vector3.one*7);
            properties.SetVector("_HearthState",new Vector4(0,glow,1,0));
            var rp=new RenderParams(material) {layer=FloraField.Scenery,matProps=properties,
                shadowCastingMode=ShadowCastingMode.Off,lightProbeUsage=LightProbeUsage.Off};
            Graphics.RenderMesh(rp,mesh,0,Matrix4x4.Rotate(rotation));
        }

        public void Dispose() { if(mesh) Object.Destroy(mesh); }
    }
}
