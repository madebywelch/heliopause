using System;
using System.Collections.Generic;
using UnityEngine;
using static UnityEngine.Mathf;
using Object = UnityEngine.Object;

namespace Heliopause
{
    sealed partial class IslandStream
    {
        static readonly int PlungeFrame = Shader.PropertyToID("_PlungeFrame");
        CragShapes riverStone;
        Material wetStone, whiteWater;
        Transform staircase;
        Mesh ledge, jets;
        RiverFalls currentFalls, nearbyFalls;
        int fallsX=int.MinValue, fallsZ=int.MinValue;

        // Candidate edges are kilometres apart. Keep the nearest set of
        // ledges with the local river and move it in the same floating frame.
        void FollowFalls(double east,double north,int x,int z,Vector2 observerOffset)
        {
            if(!OceanWorld.RiverTree(OceanWorld.World))
            {
                Shader.SetGlobalVector(PlungeFrame,Vector4.zero);
                if(staircase) ClearFalls();
                return;
            }
            if(x!=fallsX || z!=fallsZ)
            {
                fallsX=x;
                fallsZ=z;
                nearbyFalls=default;
                double best=double.PositiveInfinity;
                for(int j=-RadiusInCells;j<=RadiusInCells;j++)
                for(int i=-RadiusInCells;i<=RadiusInCells;i++)
                {
                    if(!ReliefMap.Cascade((x+i)*(double)Side,(z+j)*(double)Side,out var site)) continue;
                    var gap=site.Origin-new Unity.Mathematics.double2(east+observerOffset.x,north+observerOffset.y);
                    gap.y=RiverFalls.Wrap(gap.y,OceanWorld.Radius);
                    double distance=Unity.Mathematics.math.lengthsq(gap);
                    if(distance>=best) continue;
                    best=distance;
                    nearbyFalls=site;
                }
            }
            var next=nearbyFalls;
            if(staircase && !currentFalls.centre.Equals(next.centre)) ClearFalls();
            if(next.centre.w==0)
            {
                Shader.SetGlobalVector(PlungeFrame,Vector4.zero);
                return;
            }
            var origin=next.Origin;
            var offset=new Vector2((float)(origin.x-east),(float)RiverFalls.Wrap(origin.y-north,OceanWorld.Radius));
            // Same local metres as the river after it subtracts _FloorOrigin.
            var axis=next.Heading/next.centre.w;
            Shader.SetGlobalVector(PlungeFrame,new Vector4(offset.x,offset.y,axis.x,axis.y));
            float nearest=(offset-observerOffset).sqrMagnitude;
            if(!staircase)
            {
                riverStone??=new CragShapes();
                if(!riverStone.Ready(nearest<80*80)) return;
                if(!wetStone)
                {
                    wetStone=new Material(Resources.Load<Shader>("Crag"));
                    wetStone.CopyMatchingPropertiesFromMaterial(basalt);
                    wetStone.enableInstancing=true;
                    whiteWater=new Material(Resources.Load<Shader>("RiverFalls")) { renderQueue=3001 };
                }
                currentFalls=next;
                staircase=new GameObject("River staircase").transform;
                staircase.SetParent(root,false);
                var dir=next.Heading;
                staircase.localRotation=Quaternion.LookRotation(new Vector3(dir.x,0,dir.y));
                staircase.localScale=Vector3.one*next.centre.w;
                BuildFalls((int)origin.x ^ (int)origin.y);
            }
            staircase.localPosition=new Vector3(offset.x,next.upstream.w,offset.y);
        }

        void ClearFalls()
        {
            if(staircase)
            {
                staircase.gameObject.SetActive(false);
                Object.Destroy(staircase.gameObject);
                staircase=null;
            }
            Object.Destroy(ledge);
            Object.Destroy(jets);
        }

        void DisposeFalls()
        {
            Shader.SetGlobalVector(PlungeFrame,Vector4.zero);
            ClearFalls();
            riverStone?.Dispose();
            Object.Destroy(wetStone);
            Object.Destroy(whiteWater);
        }

        sealed class ReachMesh
        {
            readonly List<Vector3> points=new();
            readonly List<Vector4> data=new();
            readonly List<int> faces=new();

            internal void Grid(int columns,int rows,Func<float,float,(Vector3,Vector4)> sample)
            {
                for(int j=0;j<=rows;j++)
                for(int i=0;i<=columns;i++)
                {
                    var (p,d)=sample((float)i/columns,(float)j/rows);
                    int k=points.Count;
                    points.Add(p);
                    data.Add(d);
                    if(i==0 || j==0) continue;
                    int prev=k-columns-1;
                    faces.Add(prev-1); faces.Add(k-1); faces.Add(prev);
                    faces.Add(prev); faces.Add(k-1); faces.Add(k);
                }
            }

            internal Mesh Build(string label)
            {
                var mesh=new Mesh { name=label };
                mesh.SetVertices(points);
                mesh.SetUVs(0,data);
                mesh.SetTriangles(faces,0);
                return mesh;
            }

        }

        // Three widening beds from the freshwater preview. The river mesh
        // supplies the pool and upstream flow beyond the sill.
        void BuildFalls(int seed)
        {
            var rock=new ReachMesh();
            var fall=new ReachMesh();
            var rng=new System.Random(seed);
            float Unit()=>(float)rng.NextDouble();
            float Lip(float x)=>RiverFalls.Lip(x);
            const float pitch=RiverFalls.Pitch, flight=RiverFalls.Flight;
            float Height(int step)=>7-step*(7f/3);
            float Width(int step)=>RiverFalls.Width(step);
            float Rim(int step,float x)=>Lip(x)-pitch*step;
            // Roll the submerged edge under the crest. Behind the broken
            // pillars the intact sill spans the gaps all the way to the bed.
            rock.Grid(112,28,(u,v)=>{
                float x=24*u-12;
                float bankRise=SmoothStep(0,1,(Abs(x)-2.15f)/1.1f);
                float cap=6.46f+.09f*Sin(3*x)+.04f*Cos(7*x)+bankRise*(1.2f+.26f*Sin(2*x));
                float rim=Lip(x)+.24f*Sin(2.8f*x);
                float d=2*v-1;
                float drop=Max(0,-d), run=Max(0,d);
                float y=cap-9*drop*drop-1.6f*run*run;
                float z=rim-1.28f*drop+5*run;
                return (new Vector3(x,y,z),Vector4.zero);
            });

            for(int step=1;step<=2;step++)
            {
                rock.Grid(88,24,(u,v)=>{
                    float x=16*u-8;
                    float edge=SmoothStep(0,1,(Abs(x)-Width(step)+.3f)/1.25f);
                    float split=.12f*Sin(4*x+step)+.06f*Cos(11*x);
                    float face=Max(0,1-2*v);
                    float back=Max(0,2*v-1);
                    float y=Height(step)-.32f+split+edge*(.62f+.31f*Sin(3*x))-4*face;
                    float z=Rim(step,x)+split+.14f*Sin(5*x+v*9)-.16f*face+2.65f*back;
                    return (new Vector3(x,y,z),Vector4.zero);
                });
            }

            // Use the same metre-scale triplanar stone and worn edges as CragField.
            var style=new MaterialPropertyBlock();
            void Stone(Mesh mesh,Vector3 at,Quaternion turn,Vector3 scale,int form,float foot,float wet)
            {
                var go=new GameObject("Fractured basalt") { layer=Sightlines.Landscape };
                go.transform.SetParent(staircase,false);
                go.transform.SetLocalPositionAndRotation(at,turn);
                go.transform.localScale=scale;
                go.AddComponent<MeshFilter>().sharedMesh=mesh;
                go.AddComponent<MeshCollider>().sharedMesh=mesh==ledge ? mesh : riverStone.Collider(form);
                var draw=go.AddComponent<MeshRenderer>();
                draw.sharedMaterial=wetStone;
                style.SetVector("_CragLook",new Vector4(1,Unit(),wet,form));
                style.SetVector("_CragFoot",new Vector4(0,0,currentFalls.upstream.w+foot*currentFalls.centre.w,scale.x));
                draw.SetPropertyBlock(style);
            }
            ledge=rock.Build("Wet ledge");
            ledge.RecalculateNormals();
            var colors=new Color32[ledge.vertexCount];
            Array.Fill(colors,new Color32(195,32,0,255));
            ledge.colors32=colors;
            Stone(ledge,Vector3.zero,Quaternion.identity,Vector3.one,CragShapes.FirstBoulder,6.7f,1);

            // Fit a whole jointed outcrop on each bank. Smaller fallen blocks
            // close the gap under the lip without cutting a plane into the stone.
            void Shoulder(int side,int form,float inner,float z,float bottom,float top,float width)
            {
                var mesh=riverStone[form,0];
                var turn=Quaternion.Euler(0,Unit()*360,0);
                var bounds=new Bounds(Vector3.zero,Vector3.zero);
                foreach(var p in mesh.vertices) bounds.Encapsulate(turn*p);
                float horizontal=width/bounds.size.x;
                float vertical=(top-bottom)/bounds.size.y;
                var at=new Vector3(side*(inner+width*.5f)-bounds.center.x*horizontal,
                    bottom-bounds.min.y*vertical,z-bounds.center.z*horizontal);
                Stone(mesh,at,turn,new Vector3(horizontal,vertical,horizontal),form,Max(0,bottom),.85f);
            }
            for(int side=-1;side<=1;side+=2)
            {
                Shoulder(side,side<0?0:1,3.65f,0,-3,side<0?10.6f:9.5f,11);
                Shoulder(side,side<0?3:4,8,-2,-3,8.6f,10);
                Shoulder(side,CragShapes.FirstBlock+rng.Next(CragShapes.Blocks),4.9f,-4,-2,4.9f,5);
                Shoulder(side,CragShapes.FirstBlock+rng.Next(CragShapes.Blocks),2.53f,.35f,3.5f,8.3f,4.7f);
            }
            // Bridge the submerged upstream triangles to the broken lip.
            fall.Grid(64,20,(u,v)=>{
                float across=2*u-1;
                float x=across*Lerp(Width(0),4,v);
                float z=Lerp(Lip(x),6,v);
                return (new Vector3(x,7-.06f*v,z),new Vector4(1,.54f,across,-v));
            });
            for(int step=0;step<3;step++)
            {
                float top=Height(step), bottom=Height(step+1);
                float width=Width(step), landing=width+.35f;
                fall.Grid(72,20,(u,v)=>{
                    float across=2*u-1;
                    float x=across*Lerp(width,landing,v);
                    float z=Rim(step,x)-flight*v+.07f*Sin(41*u)*v*(1-v);
                    float y=Lerp(top,bottom,v*v);
                    return (new Vector3(x,y,z),new Vector4(1,.54f,across,v));
                });
                if(step<2)
                {
                    fall.Grid(72,8,(u,v)=>{
                        float across=2*u-1;
                        float x=across*Lerp(landing,Width(step+1),v);
                        float z=Rim(step,x)-Lerp(flight,pitch,v);
                        float y=bottom+.09f*Sin(PI*v)*(1+.4f*Sin(33*u));
                        return (new Vector3(x,y,z),new Vector4(2,.32f,across,(v-1)*.32f));
                    });
                }
                int count=step==2?320:160;
                for(int i=0;i<count;i++)
                {
                    float x=(2*Unit()-1)*landing;
                    var p=new Vector3(x,bottom+.04f,Rim(step,x)-flight-.25f*Unit());
                    float phase=Unit();
                    fall.Grid(1,1,(u,v)=>(p,new Vector4(i<count/12?4:3,phase,2*u-1,2*v-1)));
                }
            }
            jets=fall.Build("Staircase falls and spray");
            jets.bounds=new Bounds(jets.bounds.center,jets.bounds.size+Vector3.one*9);
            var water=new GameObject("Falling water");
            water.transform.SetParent(staircase,false);
            water.AddComponent<MeshFilter>().sharedMesh=jets;
            var waterDraw=water.AddComponent<MeshRenderer>();
            waterDraw.sharedMaterial=whiteWater;
            waterDraw.shadowCastingMode=UnityEngine.Rendering.ShadowCastingMode.Off;
        }
    }
}
