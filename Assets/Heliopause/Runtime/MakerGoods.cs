using System.Collections.Generic;
using System.Threading.Tasks;
using UnityEngine;
using static UnityEngine.Mathf;
using Tool=Heliopause.Inventory.Tool;

namespace Heliopause
{
    // What comes out of a machine. Exactly one of the three is set.
    internal readonly struct MakerProduct
    {
        internal readonly Tool Item;
        internal readonly HomeKind Part;
        internal readonly Substance? Material;
        internal MakerProduct(Tool item) : this() => Item=item;
        internal MakerProduct(HomeKind part) : this() => Part=part;
        internal MakerProduct(Substance material) : this() => Material=material;
    }

    // The mesh of the real thing, made ready to grow: one piece, every finish in
    // its vertices, standing on its foot, and the way of the head round each layer.
    internal sealed class MakerThing
    {
        internal const int Layers=48, Stops=40;
        internal Mesh Mesh;
        // Metres from foot to top.
        internal float High;
        // Where the head goes at each height, x and z, and how long one round is.
        internal Vector2[] Path;
        internal float[] Round;

        // On the outline of the layer at this height, at this share of its round.
        internal Vector2 At(float made,float share)
        {
            int layer=Clamp((int)(made*Layers),0,Layers-1)*Stops;
            float t=Repeat(share,1)*Stops;
            int i=(int)t%Stops;
            return Vector2.Lerp(Path[layer+i],Path[layer+(i+1)%Stops],t-(int)t);
        }
        internal float Length(float made) => Round[Clamp((int)(made*Layers),0,Layers-1)];
    }

    [Unity.Scripting.LifecycleManagement.NoAutoStaticsCleanup] // Meshes made once and shared by every machine.
    internal static class MakerGoods
    {
        internal static MakerProduct Of(byte kind,byte recipe) => recipe==0 ? default :
            kind==MakerState.Furnace ? new(Smelt.Table[recipe-1].Makes) :
            Print.Table[recipe-1].Fitting==HomeKind.None ? new(Print.Table[recipe-1].Makes) : new(Print.Table[recipe-1].Fitting);

        // Finish in linear light, how much of it is metal, and its gloss.
        internal static (Color paint,float gloss) Look(Substance matter) => matter switch
        {
            Substance.Blocks=>(new(.23f,.17f,.115f,0),.12f), Substance.Steel=>(new(.40f,.40f,.39f,1),.50f), Substance.Glass=>(new(.34f,.45f,.42f,0),.93f),
            Substance.Aluminium=>(new(.72f,.73f,.74f,1),.56f), Substance.Wire=>(new(.78f,.34f,.17f,1),.60f), Substance.Carbon=>(new(.018f,.018f,.02f,0),.42f),
            Substance.Cells=>(new(.45f,.47f,.42f,1),.45f), Substance.Circuits=>(new(.80f,.60f,.24f,1),.62f), _=>(new(.44f,.45f,.52f,1),.66f)
        };

        // The chamber takes this much. What is larger is made in the same shape at a smaller scale.
        const float Wide=.40f, Deep=.255f, Tall=.26f;
        static readonly Dictionary<(Tool,HomeKind,int),MakerThing> known=new();
        static readonly Dictionary<(Tool,HomeKind,int),Task<(Vector3[],Vector3[],Color[],Vector4[],int[],MakerThing)>> coming=new();

        // Null until another thread has it ready, some frames after the first question.
        internal static MakerThing Thing(Expedition game,in MakerProduct product)
        {
            var key=(product.Item,product.Part,product.Material is Substance s ? (int)s : -1);
            if(known.TryGetValue(key,out var thing) && thing.Mesh) return thing;
            if(coming.TryGetValue(key,out var task))
            {
                if(!task.IsCompleted) return null;
                coming.Remove(key);
                var (points,normals,paints,made,faces,ready)=task.Result;
                ready.Mesh=new Mesh{name="Printed thing",indexFormat=points.Length>ushort.MaxValue?UnityEngine.Rendering.IndexFormat.UInt32:UnityEngine.Rendering.IndexFormat.UInt16};
                ready.Mesh.vertices=points;
                ready.Mesh.normals=normals;
                ready.Mesh.colors=paints;
                ready.Mesh.SetUVs(0,made);
                ready.Mesh.triangles=faces;
                ready.Mesh.UploadMeshData(true);
                return known[key]=ready;
            }
            var (mesh,finish)=product.Material!=null ? default : product.Part!=default ? Part(product.Part) :
                product.Item==Tool.Grip ? game.Tools.ClawUpgrade : game.Tools.Real(product.Item);
            if(!mesh)
            {
                // A material leaves the printer as a bar of itself.
                var (paint,gloss)=Look(product.Material ?? Substance.Steel);
                var bar=new MakerShape();
                bar.Bar(Vector3.zero,new(.20f,.05f,.09f),.008f,.003f,paint,p=>new(p.y/.05f,gloss,0,0));
                var cast=bar.Cast("Bar",false);
                coming[key]=Prepare(cast.vertices,cast.normals,cast.colors,cast.triangles,gloss);
                Object.Destroy(cast);
                return null;
            }
            var points0=mesh.vertices;
            var colors=new Color[points0.Length];
            var shine=new float[points0.Length];
            var all=new List<int>();
            for(int slot=0;slot<finish.Length;slot++)
            {
                var m=finish[slot];
                var c=m.HasProperty("_BaseColor") ? m.GetColor("_BaseColor").linear : new Color(.3f,.32f,.33f);
                c.a=m.HasProperty("_Metallic") ? m.GetFloat("_Metallic") : 0;
                float g=m.HasProperty("_Smoothness") ? m.GetFloat("_Smoothness") : .9f;
                foreach(int corner in mesh.GetTriangles(slot))
                {
                    all.Add(corner);
                    colors[corner]=c;
                    shine[corner]=g;
                }
            }
            coming[key]=Prepare(points0,mesh.normals,colors,all.ToArray(),0,shine);
            return null;
        }

        static (Mesh,Material[]) Part(HomeKind kind)
        {
            HomeParts.Load();
            return HomeParts.Drawing(HomeParts.Of(kind));
        }

        static Task<(Vector3[],Vector3[],Color[],Vector4[],int[],MakerThing)> Prepare(Vector3[] v,Vector3[] n,Color[] paint,int[] faces,float gloss,float[] shine=null) => Task.Run(() =>
        {
            Vector3 low=Vector3.positiveInfinity, high=Vector3.negativeInfinity;
            foreach(var p in v) { low=Vector3.Min(low,p); high=Vector3.Max(high,p); }
            var size=high-low;
            // Upright if it stands under the head. A long one is made lying.
            var turn=Quaternion.identity;
            if(size.y>Tall && size.x<size.y) { turn=Quaternion.Euler(0,0,90); size=new(size.y,size.x,size.z); }
            if(size.z>size.x) { turn=Quaternion.Euler(0,90,0)*turn; size=new(size.z,size.y,size.x); }
            float scale=Min(1,Min(Wide/size.x,Min(Deep/size.z,Tall/size.y)));
            low=Vector3.positiveInfinity;
            high=Vector3.negativeInfinity;
            for(int i=0;i<v.Length;i++)
            {
                v[i]=turn*v[i]*scale;
                n[i]=turn*n[i];
                low=Vector3.Min(low,v[i]);
                high=Vector3.Max(high,v[i]);
            }
            var foot=new Vector3((low.x+high.x)*.5f,low.y,(low.z+high.z)*.5f);
            var thing=new MakerThing{High=Max(.01f,high.y-low.y)};
            var made=new Vector4[v.Length];
            for(int i=0;i<v.Length;i++)
            {
                v[i]-=foot;
                made[i]=new Vector4(v[i].y/thing.High,shine!=null ? shine[i] : gloss,0,0);
            }
            Trace(thing,v,faces);
            return (v,n,paint,made,faces,thing);
        });

        // Cut the thing at every layer and keep how far it reaches in each
        // direction from its middle. The head follows that outline.
        static void Trace(MakerThing thing,Vector3[] v,int[] faces)
        {
            const int layers=MakerThing.Layers, stops=MakerThing.Stops;
            var cuts=new List<Vector2>[layers];
            for(int i=0;i<layers;i++) cuts[i]=new();
            for(int f=0;f<faces.Length;f+=3)
            {
                Vector3 a=v[faces[f]], b=v[faces[f+1]], c=v[faces[f+2]];
                float lo=Min(a.y,Min(b.y,c.y)), hi=Max(a.y,Max(b.y,c.y));
                for(int k=Max(0,CeilToInt(lo/thing.High*layers-.5f));k<layers;k++)
                {
                    float y=(k+.5f)/layers*thing.High;
                    if(y>hi) break;
                    foreach(var (p,q) in new[]{(a,b),(b,c),(c,a)})
                        if(p.y<y!=q.y<y) { var at=Vector3.Lerp(p,q,(y-p.y)/(q.y-p.y)); cuts[k].Add(new(at.x,at.z)); }
                }
            }
            thing.Path=new Vector2[layers*stops];
            thing.Round=new float[layers];
            var far=new float[stops];
            for(int k=0;k<layers;k++)
            {
                var cut=cuts[k];
                if(cut.Count==0)
                {
                    if(k>0) { System.Array.Copy(thing.Path,(k-1)*stops,thing.Path,k*stops,stops); thing.Round[k]=thing.Round[k-1]; }
                    else thing.Round[k]=.1f;
                    continue;
                }
                Vector2 least=cut[0], most=cut[0];
                foreach(var p in cut) { least=Vector2.Min(least,p); most=Vector2.Max(most,p); }
                var middle=(least+most)*.5f;
                System.Array.Clear(far,0,stops);
                foreach(var p in cut)
                {
                    var d=p-middle;
                    int way=(int)(Repeat(Atan2(d.y,d.x)/(2*PI),1)*stops)%stops;
                    far[way]=Max(far[way],d.magnitude);
                }
                // Directions without a point of their own lie between their neighbours.
                for(int i=0;i<stops;i++)
                {
                    if(far[i]>0) continue;
                    int back=1, on=1;
                    while(back<stops && far[(i+stops-back)%stops]<=0) back++;
                    while(on<stops && far[(i+on)%stops]<=0) on++;
                    float r=Lerp(far[(i+stops-back)%stops],far[(i+on)%stops],back/(float)(back+on));
                    thing.Path[k*stops+i]=new(r,0);
                }
                for(int i=0;i<stops;i++)
                {
                    float r=far[i]>0 ? far[i] : thing.Path[k*stops+i].x, t=(i+.5f)/stops*2*PI;
                    thing.Path[k*stops+i]=middle+new Vector2(Cos(t),Sin(t))*r;
                }
                float round=0;
                for(int i=0;i<stops;i++) round+=(thing.Path[k*stops+i]-thing.Path[k*stops+(i+1)%stops]).magnitude;
                thing.Round[k]=Max(.05f,round);
            }
        }
    }
}
