using System.Collections.Generic;
using UnityEngine;
using static UnityEngine.Mathf;

namespace Heliopause
{
    // Only the undercut river caps in CragRule.Ledge have a wet shelf over
    // open air. Keep these roots in rock space through every origin shift.
    sealed class FloraCoins
    {
        internal const float Range=36;
        internal bool Shown=true;
        const int Forms=4;
        readonly Mesh[] beds=new Mesh[CragShapes.Ledges*Forms];
        Material skin;

        internal void Draw(in Crag rock,Mesh cap,Matrix4x4 pose)
        {
            if(!Shown) return;
            int slot=(rock.form-CragShapes.FirstLedge)*Forms+
                FloorToInt((rock.tone*7+rock.size*13)*Forms)%Forms;
            if(!beds[slot]) beds[slot]=new Bed().Grow(cap,(uint)(slot+1)*7919);
            if(beds[slot].vertexCount==0) return;
            if(!skin) skin=new Material(Shader.Find("Heliopause/Flora")) { name="Trailing coins" };
            Graphics.RenderMesh(new RenderParams(skin) { layer=Sightlines.Landscape,receiveShadows=true,
                shadowCastingMode=UnityEngine.Rendering.ShadowCastingMode.On },beds[slot],0,pose);
        }

        internal void Clear()
        {
            foreach(var bed in beds) if(bed) Object.Destroy(bed);
            if(skin) Object.Destroy(skin);
        }

        sealed class Bed
        {
            readonly List<Vector3> points=new();
            readonly List<Color> colors=new();
            readonly List<Vector4> blades=new(),joints=new(),crowns=new();
            readonly List<int> faces=new();
            Unity.Mathematics.Random dice;

            internal Mesh Grow(Mesh cap,uint seed)
            {
                dice=new Unity.Mathematics.Random(seed);
                var p=cap.vertices;
                var tint=cap.colors32;
                var triangles=cap.triangles;
                var pockets=new List<(Vector3 lip,Vector3 front)>();
                // CragShapes.Carve marks the rim with full wear (green)
                // and the shoulder below it with a quarter. The paired
                // triangles give both sides of the rounded step. Leave
                // narrow corners and the submerged lower beds bare.
                for(int i=0;i+5<triangles.Length;i+=3)
                {
                    int a=triangles[i],c=triangles[i+1],d=triangles[i+2],b=triangles[i+5];
                    if(tint[a].g!=63 || tint[c].g!=255 || tint[d].g!=255 ||
                        triangles[i+3]!=a || triangles[i+4]!=d || tint[b].g!=63) continue;
                    var edge=p[d]-p[c];
                    if(edge.magnitude<.55f) continue;
                    // The rim winds counterclockwise in the x,z plane.
                    var front=new Vector3(edge.z,0,-edge.x).normalized;
                    if(front.z<.38f) continue;
                    float t=dice.NextFloat(.31f,.69f);
                    var lip=Vector3.Lerp(p[a],p[b],t);
                    lip.y=Lerp(p[c].y,p[d].y,t);
                    if(lip.y<.52f || lip.z<-.4f) continue;
                    pockets.Add((lip,front));
                }
                // Loose silt settles first on the low steps. Prefer those
                // open to the river over cracks behind another cap.
                pockets.Sort((a,b)=>(b.lip.z-b.lip.y).CompareTo(a.lip.z-a.lip.y));
                var roots=new List<Vector3>();
                int limit=dice.NextInt(3,6);
                foreach(var (lip,front) in pockets)
                {
                    if(roots.Exists(root=>Abs(root.x-lip.x)<.7f)) continue;
                    roots.Add(lip);
                    Cluster(lip,front);
                    if(roots.Count==limit) break;
                }
                var mesh=new Mesh { name="Trailing coins", hideFlags=HideFlags.DontSave };
                mesh.SetVertices(points);
                mesh.SetColors(colors);
                mesh.SetUVs(0,blades);
                mesh.SetUVs(1,joints);
                mesh.SetUVs(3,crowns);
                mesh.SetTriangles(faces,0);
                mesh.RecalculateNormals();
                return mesh;
            }

            void Point(Vector3 p,Color color,float across,float along)
            {
                points.Add(p);
                colors.Add(color);
                blades.Add(new Vector4(across,along,0,Range));
                joints.Add(new Vector4(0,.42f*Max(0,1-p.y),0,2));
                crowns.Add(new Vector4(0,0,0,1));
            }

            void Stem(Vector3 a,Vector3 b,Vector3 side)
            {
                int k=points.Count;
                var bark=new Color(.46f,.52f,.18f,0);
                var width=side*.005f;
                Point(a-width,bark,0,0);
                Point(a+width,bark,0,0);
                Point(b-width,bark,0,1);
                Point(b+width,bark,0,1);
                faces.AddRange(new[]{k,k+2,k+1,k+1,k+2,k+3});
            }

            // Two cupped halves meet on a lighter midrib. The small new
            // coins at the end of each runner catch the most light.
            void Coin(Vector3 foot,Vector3 length,Vector3 normal,float light)
            {
                int k=points.Count;
                var axis=length.normalized;
                var side=Vector3.Cross(axis,normal).normalized;
                var mid=foot+.5f*length;
                var green=new Color(.64f*light,.79f*light,.27f*light,1);
                Point(mid+.065f*length.magnitude*normal,Color.Lerp(green,new Color(.9f,.96f,.48f),.45f),0,.5f);
                for(int i=0;i<10;i++)
                {
                    float a=i*PI*.2f,x=Sin(a),y=Cos(a);
                    var at=mid+.5f*(length*y+length.magnitude*x*side);
                    var tint=green*Lerp(.72f,1.08f,.5f+.5f*y);
                    tint.a=1;
                    Point(at,tint,.63f*x,.49f+.48f*y);
                    faces.Add(k); faces.Add(k+1+(i+1)%10); faces.Add(k+1+i);
                }
            }

            void Cluster(Vector3 lip,Vector3 front)
            {
                var side=Vector3.Cross(Vector3.up,front);
                var root=lip-.17f*front+.025f*Vector3.up;
                Stem(root-.16f*Vector3.up,root,side);
                for(int i=0;i<7;i++)
                {
                    float a=i*2.4f;
                    var ray=side*Cos(a)+front*Sin(a);
                    Coin(root,.16f*ray+Vector3.up*dice.NextFloat(.025f,.1f),Vector3.up,.86f);
                }
                int count=dice.NextInt(3,6);
                for(int i=0;i<count;i++)
                {
                    float spread=(i/(count-1f)-.5f)*.4f;
                    var shoulder=lip+side*spread+.045f*Vector3.up;
                    var at=shoulder+front*dice.NextFloat(.085f,.16f)-.06f*Vector3.up;
                    Stem(root,shoulder,side);
                    Stem(shoulder,at,side);
                    int pairs=Min(dice.NextInt(4,9),FloorToInt(lip.y/.088f));
                    float phase=dice.NextFloat(0,6);
                    for(int j=0;j<pairs;j++)
                    {
                        float age=j/(float)pairs;
                        float size=.116f*(1-.36f*age*age);
                        for(int sign=-1;sign<=1;sign+=2)
                        {
                            var ray=side*(sign*.69f)+front*dice.NextFloat(.15f,.56f)-Vector3.up*.8f;
                            Coin(at,ray.normalized*size,front+Vector3.up*.38f,dice.NextFloat(.83f,1.03f)+age*.12f);
                        }
                        var next=at-Vector3.up*.084f+side*(.014f*Sin(phase+j));
                        if(j+1<pairs) Stem(at,next,side);
                        at=next;
                    }
                }
            }
        }
    }
}
