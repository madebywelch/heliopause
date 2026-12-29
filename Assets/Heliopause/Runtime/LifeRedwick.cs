using System;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.Rendering;
using static UnityEngine.Mathf;
using Object=UnityEngine.Object;

namespace Heliopause
{
    internal sealed partial class LifeFrost
    {
        WickForms wickForms;

        struct Redwick
        {
            internal Vector3 lip;
            internal Quaternion pose;
            internal float length,withdrawFrom;
            internal double start,returnAt;

            internal float Extension(double now)
            {
                if(returnAt==0) return 1;
                return SmoothStep(withdrawFrom,0,(float)(now-start)/.24f)+SmoothStep(0,1,(float)(now-returnAt)/20);
            }
        }

        // Fill nested ellipses from the outside in, leaving the centre open.
        static Redwick[] Bed(LifeLake.Mouth m)
        {
            uint seed=m.Seed;
            float Next() => OceanWorld.Hash(unchecked(seed+=0x9e3779b9u));
            var bed=new Redwick[60+Min(60,(int)(61*Next()))];
            var across=new Vector2(-m.Along.y,m.Along.x);
            int i=0;
            for(int row=0;row<3;row++)
            {
                float major=1-.11f*row,minor=.51f-.11f*row,phase=Next();
                int count=row==2?bed.Length-i:RoundToInt(bed.Length*(.40f-.067f*row));
                for(int j=0;j<count;j++)
                {
                    float a=2*PI*(phase+(j+.18f*Next())/count);
                    var p=(major+.03f*Next())*Cos(a)*m.Along+(minor+.03f*Next())*Sin(a)*across;
                    float length=.25f+.09f*Next();
                    bed[i++]=new Redwick {
                        lip=new Vector3(p.x,.095f-.12f*Next()-length,p.y),
                        pose=Quaternion.Euler(0,360*Next(),0),length=length
                    };
                }
            }
            return bed;
        }

        void Wicks(Collar c,LifeLake.Breath tide,Vector3 root,float distance)
        {
            ref readonly var m=ref c.mouth;
            double now=BinarySystem.Time;
            var bed=c.wicks??=Bed(m);
            while(Tremor.Next(ref c.felt,out var beat))
            {
                if(beat.Digging || beat.Time>now || now-beat.Time>620) continue;
                var step=new Vector3((float)(beat.East-m.East),0,(float)ImpactField.Wrap(LifeLake.Home,beat.North-m.North));
                float reach=beat.Reach>=Tremor.Run?10:5;
                if(step.sqrMagnitude>(reach+2)*(reach+2)) continue;
                foreach(ref var w in bed.AsSpan())
                {
                    float d=new Vector2(step.x-w.lip.x,step.z-w.lip.z).magnitude/reach;
                    if(d>1) continue;
                    double start=beat.Time+.16*d;
                    if(start>=w.returnAt)
                    {
                        w.withdrawFrom=w.Extension(beat.Time);
                        w.start=start;
                    }
                    w.returnAt=Math.Max(w.returnAt,beat.Time+600-420*d);
                }
            }
            // Celsius at ground level is Day.Now without computing daily extremes.
            bool awake=tide.Out(m.Set) && tide.Draught>.6f && game.Sun.Direction.y>.5f &&
                game.Sun.Visibility>=1 && game.weather.LocalAir.SurfaceWind.sqrMagnitude<4 &&
                WorldClimate.Celsius(LifeLake.Home,m.East/OceanWorld.Radius,m.North/OceanWorld.Radius,m.Height,m.Height,now)>-27;
            // Fall away over the last fraction of the outgoing breath.
            float flow=now>tide.Peak?SmoothStep(0,1,InverseLerp(.6f,.604f,tide.Draught)):1;
            var forms=wickForms??=new WickForms();
            int red=0;
            for(int i=0;i<bed.Length;i++)
            {
                ref var w=ref bed[i];
                float open=awake?Min(flow,w.Extension(now)):0;
                var lip=root+turn*w.lip;
                var pose=turn*w.pose;
                forms.tubes[i]=Matrix4x4.TRS(lip,pose,Vector3.one);
                var hinge=Quaternion.AngleAxis(-115*Min(1,open*6),Vector3.forward);
                var pivot=Vector3.right*.024f;
                forms.lids[i]=Matrix4x4.TRS(lip+pose*(pivot-hinge*pivot),pose*hinge,Vector3.one);
                if(open<=.08f) continue;
                float rise=InverseLerp(.08f,1,open),spread=SmoothStep(.16f,1,rise);
                forms.plumes[red++]=Matrix4x4.TRS(lip,pose,new Vector3(spread,rise*w.length,spread));
            }
            forms.Draw(bed.Length,red,distance<9);
        }

        sealed class WickForms : IDisposable
        {
            internal readonly Matrix4x4[] tubes=new Matrix4x4[120],lids=new Matrix4x4[120],plumes=new Matrix4x4[120];
            readonly Mesh tube=Horn(false),lid=Horn(true),plume=Feathers(12,18),far=Feathers(5,5);
            readonly Material bone=Finish("Ringed tube",.48f),horn=Finish("Stopper",.6f),blood=Finish("Redwick",.7f);

            static Material Finish(string name,float smooth)
            {
                var material=TrikeHose.Finish(name,Color.white,0,smooth);
                material.enableInstancing=true;
                return material;
            }

            internal WickForms()
            {
                horn.SetColor("_BaseColor",new Color(.40f,.24f,.15f));
                bone.mainTexture=Ramp(new Color(.74f,.67f,.55f),new Color(.23f,.16f,.10f),true);
                blood.mainTexture=Ramp(new Color(.10f,.002f,.004f),new Color(.42f,.012f,.012f),false);
                blood.SetFloat("_Cull",0);
            }

            static Texture2D Ramp(Color a,Color b,bool rings)
            {
                var map=new Texture2D(1,32,TextureFormat.RGBA32,true,true)
                    { wrapMode=rings?TextureWrapMode.Repeat:TextureWrapMode.Clamp };
                for(int i=0;i<32;i++) map.SetPixel(0,i,Color.Lerp(a,b,rings?Pow(i/31f,4):i/31f));
                map.Apply(true,true);
                return map;
            }

            internal void Draw(int count,int red,bool near)
            {
                void Batch(Material mat,Mesh mesh,Matrix4x4[] poses,int n)
                {
                    var look=new RenderParams(mat){layer=Sightlines.Landscape,shadowCastingMode=ShadowCastingMode.Off};
                    Graphics.RenderMeshInstanced(look,mesh,0,poses,n);
                }
                Batch(bone,tube,tubes,count);
                Batch(horn,lid,lids,count);
                if(red>0) Batch(blood,near?plume:far,plumes,red);
            }

            static Mesh Horn(bool cap)
            {
                var points=new List<Vector3>();
                var uv=new List<Vector2>();
                var faces=new List<int>();
                const int sides=10;
                void Ring(float y,float radius)
                {
                    int first=points.Count;
                    for(int j=0;j<sides;j++)
                    {
                        float a=j*2*PI/sides;
                        int k=first+j,l=first+(j+1)%sides;
                        points.Add(new Vector3(radius*Cos(a)+.028f*Sin(3*y),y,radius*Sin(a)));
                        uv.Add(new Vector2(0,y/.035f));
                        if(first>0) faces.AddRange(new[]{k-sides,k,l,l,l-sides,k-sides});
                    }
                }
                if(cap)
                {
                    Ring(-.003f,.026f);
                    Ring(.007f,.021f);
                    Ring(.013f,0);
                }
                else
                {
                    for(int i=20;i>0;i--) Ring(-.33f*i,.021f);
                    for(int i=9;i>=0;i--)
                    {
                        Ring(-.035f*i-.009f,.021f);
                        Ring(-.035f*i,.024f);
                    }
                    Ring(0,.016f);
                    Ring(-.02f,0);
                }
                return Build(points,uv,faces);
            }

            // Two fans of tapering threads, swept upward around a curved spine.
            static Mesh Feathers(int rows,int threads)
            {
                var points=new List<Vector3>();
                var uv=new List<Vector2>();
                var faces=new List<int>();
                for(int half=0;half<2;half++)
                for(int j=0;j<rows;j++)
                {
                    float a=PI*(half+.06f+.88f*(j+.5f)/rows);
                    var outward=new Vector3(Cos(a),0,Sin(a));
                    var side=new Vector3(-Sin(a),0,Cos(a))*(.065f/rows);
                    for(int k=0;k<threads;k++)
                    {
                        float u=.765f*(k+.4f*OceanWorld.Hash((uint)(points.Count+7)))/(threads-.6f);
                        float width=.015f+.055f*Sin(PI*(.16f+.84f*u));
                        var p=new Vector3(.045f*u*u,u,0);
                        var tip=p+outward*width+Vector3.up*(.12f+.15f*u);
                        int b=points.Count;
                        points.Add(p-side); points.Add(p+side);
                        points.Add(tip-side*.18f); points.Add(tip+side*.18f);
                        uv.Add(Vector2.zero); uv.Add(Vector2.zero);
                        uv.Add(Vector2.up); uv.Add(Vector2.up);
                        faces.AddRange(new[]{b,b+1,b+2,b+1,b+3,b+2});
                    }
                }
                return Build(points,uv,faces);
            }

            static Mesh Build(List<Vector3> points,List<Vector2> uv,List<int> faces)
            {
                var mesh=new Mesh {name="Redwick"};
                mesh.SetVertices(points);
                mesh.SetUVs(0,uv);
                mesh.SetTriangles(faces,0);
                mesh.RecalculateNormals();
                return mesh;
            }

            public void Dispose()
            {
                Object.Destroy(bone.mainTexture);
                Object.Destroy(blood.mainTexture);
                Object.Destroy(bone); Object.Destroy(horn); Object.Destroy(blood);
                Object.Destroy(tube); Object.Destroy(lid); Object.Destroy(plume); Object.Destroy(far);
            }
        }
    }
}
