using System;
using System.Collections.Generic;
using System.Threading.Tasks;
using UnityEngine;
using UnityEngine.Rendering;
using static UnityEngine.Mathf;
using Object=UnityEngine.Object;

namespace Heliopause
{
    // A machine that makes things, as one sees and hears it. Everything follows
    // from the state, so a friend beside it sees the same.
    [Unity.Scripting.LifecycleManagement.NoAutoStaticsCleanup] // Castings are made once and shared by every machine.
    internal abstract class MakerModel
    {
        // Where the finished thing lies and where material goes in, in the axes of root.
        internal Vector3 Tray {get;private protected set;}
        internal Vector3 Mouth {get;private protected set;}
        // What a look at the machine meets, in the axes of root.
        internal BoxCollider Reach {get;}

        internal const float Far=25;
        const float Near=9;
        protected readonly Transform root;
        protected readonly Expedition game;
        protected readonly List<Object> owned=new();
        // Seen from anywhere, and only from close by.
        readonly List<Renderer> shell=new();
        protected readonly List<Renderer> works=new();
        protected readonly MakerSound sound;
        protected Material[] finishes;
        protected bool near=true;
        bool shown=true, fresh=true;
        internal bool ShellVisible => shown;
        // No machine starts or stops at once.
        protected float work;

        internal static MakerModel Build(byte kind,Transform root) => kind==MakerState.Furnace ? new MakerFurnace(root) : new MakerPrinter(root,home:kind==MakerState.HomePrinter);

        protected MakerModel(Transform root,Bounds reach,bool hot)
        {
            this.root=root;
            game=Object.FindAnyObjectByType<Expedition>();
            Reach=root.gameObject.AddComponent<BoxCollider>();
            (Reach.center,Reach.size)=(reach.center,reach.size);
            root.gameObject.AddComponent<End>().Model=this;
            sound=new MakerSound(game,root,hot);
        }

        internal void Show(in MakerState state,float dt)
        {
            float range=game && game.eyes ? (game.eyes.transform.position-root.position).magnitude : 0;
            Turn(shell,ref shown,range<Far);
            Turn(works,ref near,range<Near);
            if(fresh) dt=1000;
            fresh=false;
            bool busy=state.Running && !state.Starved && state.Done<1;
            work=MoveTowards(work,busy?1:0,dt/1.2f);
            Move(state,busy,dt,range<Near);
            sound.Update(state,work,dt,Voice);
        }

        // How high the voice of the drives lies just now, around 1.
        protected virtual float Voice => 1;
        protected abstract void Move(in MakerState state,bool busy,float dt,bool close);

        static void Turn(List<Renderer> parts,ref bool on,bool wanted)
        {
            if(on==wanted) return;
            on=wanted;
            foreach(var part in parts) if(part) part.forceRenderingOff=!wanted;
        }

        protected void Finish() => sound.Finish();

        // Everything hangs under root and goes with it. What Unity would keep goes here.
        internal sealed class End : MonoBehaviour
        {
            internal MakerModel Model;
            void OnDestroy() => Model?.Dispose();
        }
        protected virtual void Closing() {}
        internal void Dispose()
        {
            Closing();
            sound.Dispose();
            foreach(var thing in owned) if(thing) Object.Destroy(thing);
            owned.Clear();
        }

        protected static Transform Node(Transform parent,string name,Vector3 at=default)
        {
            var t=new GameObject(name).transform;
            t.gameObject.layer=parent.gameObject.layer;
            t.SetParent(parent,false);
            t.localPosition=at;
            return t;
        }

        static readonly Dictionary<string,(Mesh mesh,int[] wears)> castings=new();
        static readonly Dictionary<string,Mesh> shapes=new();
        static readonly Dictionary<string,Task<MakerCasting>> coming=new();
        static readonly Dictionary<string,Task<MakerShape>> shaping=new();

        // Works a casting out on another thread, long before its machine is set up.
        protected static void Ahead(string name,Func<MakerCasting> make)
        {
            if(!castings.ContainsKey(name) && !coming.ContainsKey(name)) coming[name]=Task.Run(make);
        }
        protected static void Ahead(string name,Func<MakerShape> make)
        {
            if(!shapes.ContainsKey(name) && !shaping.ContainsKey(name)) shaping[name]=Task.Run(make);
        }

        protected Transform Part(Transform parent,string name,Func<MakerCasting> make,bool big,Vector3 at=default)
        {
            var t=Node(parent,name,at);
            if(!castings.TryGetValue(name,out var cast) || !cast.mesh)
            {
                var casting=coming.Remove(name,out var task) ? task.Result : make();
                cast.mesh=casting.Cast(name,finishes,out cast.wears);
                castings[name]=cast;
            }
            Draw(t,cast.mesh,big,Array.ConvertAll(cast.wears,i=>finishes[i]));
            return t;
        }

        protected static Mesh Shape(string name,Func<MakerShape> make)
        {
            if(shapes.TryGetValue(name,out var mesh) && mesh) return mesh;
            return shapes[name]=(shaping.Remove(name,out var task) ? task.Result : make()).Cast(name);
        }

        protected MeshRenderer Draw(Transform t,Mesh mesh,bool big,params Material[] palette)
        {
            t.gameObject.AddComponent<MeshFilter>().sharedMesh=mesh;
            var renderer=t.gameObject.AddComponent<MeshRenderer>();
            renderer.sharedMaterials=palette;
            renderer.shadowCastingMode=big ? ShadowCastingMode.On : ShadowCastingMode.Off;
            (big ? shell : works).Add(renderer);
            return renderer;
        }

        // The hull's own finishes, worn where the casting says so.
        protected Material Surface(string name,HullFinish.Kind kind,HullFinish.Place place,uint colour,float rough,float wear,float metal=0,float shelter=.7f)
        {
            var m=Worn(name,kind,place,colour,rough,wear,metal,shelter);
            owned.Add(m);
            return m;
        }
        protected static Material Worn(string name,HullFinish.Kind kind,HullFinish.Place place,uint colour,float rough,float wear,float metal=0,float shelter=.7f)
        {
            var tone=HullFinish.Rgb(colour);
            var m=HullFinish.Create(name,kind,place,tone,tone,metal,rough,0);
            m.SetFloat("_Handled",1);
            m.SetFloat("_Wear",wear);
            m.SetFloat("_Deck",0);
            m.SetFloat("_Field",0);
            m.SetFloat("_Shelter",shelter);
            return m;
        }

        // A diffuser. Its own light is set while it burns.
        protected Material Lamp(string name,Color tone)
        {
            var m=new Material(Shader.Find("Universal Render Pipeline/Lit")){name=name};
            m.SetFloat("_Cull",(float)CullMode.Off);
            m.SetFloat("_Smoothness",.55f);
            m.SetColor("_BaseColor",tone);
            m.EnableKeyword("_EMISSION");
            m.SetColor("_EmissionColor",Color.black);
            owned.Add(m);
            return m;
        }

        // The same settings as the clear panes of the hull, so no variant of its own.
        protected Material Glass(string name,Color tone)
        {
            var m=Lamp(name,tone);
            m.SetFloat("_Smoothness",.96f);
            m.SetOverrideTag("RenderType","Transparent");
            m.SetFloat("_Surface",1);
            m.SetInt("_SrcBlend",(int)BlendMode.SrcAlpha);
            m.SetInt("_DstBlend",(int)BlendMode.OneMinusSrcAlpha);
            m.SetInt("_ZWrite",0);
            m.EnableKeyword("_SURFACE_TYPE_TRANSPARENT");
            m.renderQueue=(int)RenderQueue.Transparent;
            return m;
        }

        protected Material Hot(string name,int kind,float high,float shelter)
        {
            var shader=Resources.Load<Shader>("Maker");
            if(!shader) throw new InvalidOperationException("Missing Resources/Maker.shader");
            var m=new Material(shader){name=name};
            m.SetFloat("_Kind",kind);
            m.SetFloat("_High",high);
            m.SetFloat("_Shelter",shelter);
            owned.Add(m);
            return m;
        }

        // The glass plate one touches, in the measures of all plates: a field of 64 mm
        // in 14 mm of frame, 6 mm proud. It shows the work and nothing else.
        protected Material Plate(Vector3 at)
        {
            var m=Hot("Maker plate",5,1,.5f);
            Draw(Node(root,"Plate",at),Shape("Maker plate",Pane),false,m);
            return m;
        }

        static MakerShape Pane()
        {
            const float half=46, rim=3, proud=6, g=half-rim;
            var s=new MakerShape();
            // Seen from +Z, so x runs to the left there.
            void Face(Vector3 a,Vector3 b,Vector3 c,Vector3 d,float glass) =>
                s.Quad(a*.001f,b*.001f,c*.001f,d*.001f,Color.black,p=>new(p.x*-1000,p.y*1000,glass,0));
            Vector3 P(float x,float y,float z) => new(x,y,z);
            Face(P(g,-g,proud),P(g,g,proud),P(-g,g,proud),P(-g,-g,proud),1);
            for(int k=0;k<4;k++)
            {
                var q=Quaternion.Euler(0,0,90*k);
                Face(q*P(half,-half,proud-1),q*P(half,half,proud-1),q*P(g,g,proud),q*P(g,-g,proud),0);
                Face(q*P(half,-half,0),q*P(half,half,0),q*P(half,half,proud-1),q*P(half,-half,proud-1),0);
            }
            return s;
        }

        protected Light Shine(Transform parent,string name,Vector3 at,float range)
        {
            var light=Node(parent,name,at).gameObject.AddComponent<Light>();
            light.type=LightType.Point;
            light.range=range;
            light.shadows=LightShadows.None;
            light.enabled=false;
            return light;
        }

        protected static void Burn(Light light,float power,Color tone)
        {
            if(light.enabled!=power>.002f) light.enabled=power>.002f;
            light.intensity=power;
            light.color=tone;
        }

        protected static readonly int Cut=Shader.PropertyToID("_Cut"), High=Shader.PropertyToID("_High"), Heat=Shader.PropertyToID("_Heat"), Warm=Shader.PropertyToID("_Warm"),
            Nozzle=Shader.PropertyToID("_Nozzle"), Emission=Shader.PropertyToID("_EmissionColor"),
            A=Shader.PropertyToID("_A"), B=Shader.PropertyToID("_B"), C=Shader.PropertyToID("_C"), D=Shader.PropertyToID("_D");
    }
}
