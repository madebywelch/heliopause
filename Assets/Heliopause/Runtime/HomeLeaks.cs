using UnityEngine;
using UnityEngine.Rendering;
using static UnityEngine.Mathf;

namespace Heliopause
{
    internal sealed partial class HomeField
    {
        readonly AudioSource hiss;
        Mesh split, patch, plume;
        Material mist;
        MaterialPropertyBlock weld, vent;

        // Positive flow comes out of side zero, the upper face or the wall's +Z.
        static float Flow(HomeSite site,ushort key)
        {
            double Pressure(int side) => site.Air.Of(site.Side(key,side))?.Pressure??site.Air.Ambient;
            float delta=(float)(Pressure(1)-Pressure(0));
            return Abs(delta)<.01f?0:Sign(delta)*Sqrt(Abs(delta)/(float)HomeAir.Standard);
        }

        // As aboard ship, one loop follows the loudest opening at the listener.
        void ListenForLeaks()
        {
            float best=0, volume=0;
            var ear=game.eyes.transform.position;
            foreach(var v in order)
            {
                if(!v.Awake) continue;
                foreach(var block in v.Scars)
                {
                    if(v.Site.Parts[block.Key].Condition!=PanelCondition.Torn) continue;
                    var at=v.Root.TransformPoint(block.Centre);
                    float range=Vector3.Distance(ear,at);
                    if(range>=hiss.maxDistance) continue;
                    float gain=Abs(Flow(v.Site,block.Key));
                    float heard=gain*InverseLerp(hiss.maxDistance,hiss.minDistance,range);
                    if(heard<=best) continue;
                    best=heard;
                    volume=gain;
                    hiss.transform.position=at;
                }
            }
            hiss.volume=volume*game.Settings.cabin*(game.sounds?game.sounds.Others:1);
            if(hiss.volume>0)
            {
                if(!hiss.clip) hiss.clip=game.damage.vent.clip;
                if(!hiss.isPlaying) hiss.Play();
            }
            else if(hiss.isPlaying) hiss.Stop();
        }

        // A dark rip with raised, ragged edges. Glass has no opaque surface
        // for the vent shader's frost, so the rip itself needs geometry.
        static Mesh Rip()
        {
            float[] x={-.075f,-.018f,-.038f,.012f,-.008f,.065f,.052f};
            float[] width={0,.018f,.026f,.047f,.024f,.012f,0};
            var vertices=new Vector3[x.Length*4];
            var core=new int[(x.Length-1)*6];
            var lip=new int[core.Length*2];
            for(int i=0;i<x.Length;i++)
            {
                int k=i*4;
                float y=(i-3)*.069f;
                float w=width[i];
                vertices[k]=new(x[i]-w*1.75f,y,0);
                vertices[k+1]=new(x[i]-w,y,w*.48f);
                vertices[k+2]=new(x[i]+w,y,w*.33f);
                vertices[k+3]=new(x[i]+w*1.6f,y,0);
                if(i==0) continue;
                for(int j=0;j<3;j++)
                {
                    int a=k+j;
                    var faces=j==1?core:lip;
                    int f=(i-1)*6+(j==2?core.Length:0);
                    faces[f]=a-4; faces[f+1]=a-3; faces[f+2]=a;
                    faces[f+3]=a; faces[f+4]=a-3; faces[f+5]=a+1;
                }
            }
            var mesh=new Mesh { name="Panel tear",vertices=vertices,subMeshCount=2 };
            mesh.SetTriangles(core,0);
            mesh.SetTriangles(lip,1);
            mesh.RecalculateNormals();
            return mesh;
        }

        void DrawScars(Vector3 eye)
        {
            foreach(var v in order)
            foreach(var block in v.Scars)
            {
                var centre=v.Root.TransformPoint(block.Centre);
                if((centre-eye).sqrMagnitude>40*40 || !v.Site.Parts.TryGetValue(block.Key,out var part)) continue;
                bool level=HomeShape.Level(part.Kind);
                var face=v.Root.rotation*block.Turn*(level?Quaternion.Euler(-90,0,0):Quaternion.identity);
                float depth=level?block.Half.y:block.Half.z;
                float flow=part.Condition==PanelCondition.Torn?Flow(v.Site,part.Key):0;
                for(int side=0;side<2;side++)
                {
                    var turn=side==0?face:face*Quaternion.Euler(0,180,0);
                    var at=centre+turn*Vector3.forward*(depth+.007f);
                    var pose=Matrix4x4.TRS(at,turn,Vector3.one);
                    if(part.Condition==PanelCondition.Patched)
                    {
                        if(!patch)
                        {
                            patch=FoamPlate.Build(new FoamSeal { Into=Vector3.forward, Along=Vector3.up*.245f, Wide=.135f },false,Vector3.zero);
                            weld=new MaterialPropertyBlock();
                            weld.SetFloat("_Metal",1);
                        }
                        Graphics.RenderMesh(new RenderParams(FoamYard.Material) { matProps=weld },patch,0,pose);
                        continue;
                    }
                    if(!split) split=Rip();
                    Graphics.RenderMesh(new RenderParams(HomeParts.Finish[5]),split,0,pose);
                    Graphics.RenderMesh(new RenderParams(HomeParts.Finish[4]),split,1,pose);
                    if(flow==0) continue;
                    if(!mist)
                    {
                        mist=new Material(Resources.Load<Shader>("PressureVent"));
                        plume=CoreUtils.CreateCubeMesh(new Vector3(-1,-1,-.24f),Vector3.one);
                        vent=new MaterialPropertyBlock();
                    }
                    float direction=side==0?Sign(flow):-Sign(flow);
                    vent.SetVector("_Vent",new Vector4(Sqrt(Abs(flow)),direction,0,0));
                    var draw=new RenderParams(mist) { matProps=vent,shadowCastingMode=ShadowCastingMode.Off,receiveShadows=false };
                    Graphics.RenderMesh(draw,plume,0,Matrix4x4.TRS(at,turn,new Vector3(.23f,.23f,direction>0?1.17f:.86f)));
                }
            }
        }

        void ReleaseScars()
        {
            if(split) Object.Destroy(split);
            if(patch) Object.Destroy(patch);
            if(plume) Object.Destroy(plume);
            if(mist) Object.Destroy(mist);
        }
    }
}
