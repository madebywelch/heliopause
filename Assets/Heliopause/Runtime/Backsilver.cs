using System.Collections.Generic;
using UnityEngine;
using static UnityEngine.Mathf;

namespace Heliopause
{
    // Surfgrass of Vesper's marsh shallows, approved in hp-jqkl6. One plant is a
    // tuft of long ribbons, and with age the short fans that its buried runners
    // send up around it. Forward in the mesh is out to sea: the long backwash
    // combs the ribbons that way with their green side up, and each crest folds
    // them over. Backsilver.shader moves them with the drawn water.
    public static class Backsilver
    {
        // Metres that no wave can carry a ribbon beyond.
        const float Reach=1.7f;

        // Growth runs from a new fan at 0 to an old plant with its runners at 1.
        public static Mesh Build(float growth,uint seed,int lod=0)
        {
            growth=Clamp01(growth);
            var random=new System.Random(unchecked((int)seed));
            float Unit() => (float)random.NextDouble();
            var points=new List<Vector3>();
            var tints=new List<Color>();
            var leaf=new List<Vector4>();
            var shoot=new List<Vector4>();
            var habit=new List<Vector4>();
            var faces=new List<int>();

            // Every number is drawn even for a ribbon that is left out, so those
            // that stay look the same at each level of detail.
            void Tuft(Vector2 at,int count,float longest,float spread,float facing)
            {
                for(int i=0;i<count;i++)
                {
                    float rank=count>1 ? i/(count-1f) : 0, phase=Unit();
                    float length=longest*Lerp(1,.38f,rank)*(.86f+.28f*Unit());
                    float bearing=facing+spread*(2*Unit()-1);
                    float ring=.012f+.055f*longest*Sqrt(Unit()), around=2*PI*Unit();
                    var foot=new Vector3(at.x+ring*Sin(around),-.012f,at.y+ring*Cos(around));
                    float lean=(.16f+.34f*Unit())*Clamp01(longest/.4f), arch=(Lerp(1.15f,.45f,rank)+.3f*Unit())*Clamp01(longest/.5f);
                    float twist=(Unit()<.5f ? -1 : 1)*Lerp(.5f,1.9f,Unit())*Clamp01(longest/.4f);
                    float half=(.009f+.0115f*longest)*(.85f+.3f*Unit());
                    float shade=.82f+.36f*Unit(), warm=Unit();
                    if(lod>0 && i%(lod==1 ? 3 : 5)>(lod==1 ? 1 : 0)) continue;
                    half*=lod==0 ? 1 : lod==1 ? 1.4f : 2.4f;
                    var tint=new Color(shade*(1+.25f*warm),shade,shade*(1-.15f*warm),1);
                    Ribbon(foot,bearing,length,half,new Vector4(lean,arch,twist,phase),tint);
                }
            }

            void Ribbon(Vector3 foot,float bearing,float length,float half,Vector4 set,Color tint)
            {
                int parts=lod==0 ? length>.3f ? 13 : 5 : lod==1 ? 4 : 2, first=points.Count;
                var radial=new Vector3(Sin(bearing),0,Cos(bearing));
                var side=Vector3.Cross(Vector3.up,radial);
                var p=foot;
                for(int i=0;i<=parts;i++)
                {
                    float s=i/(float)parts;
                    // Parallel margins, drawn in at the sheath and to a point.
                    float width=i==parts ? 0 : half*Lerp(.55f,1,SmoothStep(0,1,s*4))*Sqrt(1-s*s*s);
                    for(int k=-1;k<=(i==parts ? -1 : 1);k+=2)
                    {
                        points.Add(p+side*(k*width));
                        tints.Add(tint);
                        leaf.Add(new Vector4(i==parts ? 0 : k,s,length,width));
                        shoot.Add(new Vector4(foot.x,foot.y,foot.z,bearing));
                        habit.Add(set);
                    }
                    // The pose in still water, as Tangent has it in the shader.
                    float a=(i+.5f)/parts, turn=set.x+set.y*a+.24f*a*Sin(2*PI*set.w+5.5f*a);
                    float wind=.75f*a*Sin(2*PI*set.w+2+6.5f*a);
                    p+=(Vector3.up*Cos(turn)+(radial*Cos(wind)+side*Sin(wind))*Sin(turn))*(length/parts);
                    if(i==parts) break;
                    int v=first+2*i;
                    faces.Add(v); faces.Add(v+2); faces.Add(v+1);
                    if(i<parts-1) { faces.Add(v+1); faces.Add(v+2); faces.Add(v+3); }
                }
            }

            float age=SmoothStep(0,1,growth);
            Tuft(Vector2.zero,RoundToInt(Lerp(5,17,age)),Lerp(.19f,.88f,age),Lerp(1.15f,.85f,age),0);
            if(growth>.55f)
                for(int i=0;i<2;i++)
                    Tuft(new Vector2((i==0 ? -1 : 1)*(.09f+.08f*Unit()),.10f*(Unit()-.5f)),6,.46f*age,1,0);
            int fans=FloorToInt(growth*3.99f);
            for(int i=0;i<fans;i++)
            {
                float way=(i+.2f+.6f*Unit())*2*PI/3, far=.34f+.36f*Unit();
                Tuft(new Vector2(Sin(way)*far,Cos(way)*far),6,.24f+.08f*Unit(),1.6f,0);
            }

            var mesh=new Mesh {name="Backsilver",hideFlags=HideFlags.DontSave};
            mesh.SetVertices(points);
            mesh.SetColors(tints);
            mesh.SetUVs(0,leaf);
            mesh.SetUVs(1,shoot);
            mesh.SetUVs(2,habit);
            mesh.SetTriangles(faces,0);
            mesh.bounds=new Bounds(new Vector3(0,.25f,0),new Vector3(2*Reach,1.1f,2*Reach));
            return mesh;
        }

        public static Material Skin()
        {
            var shader=Resources.Load<Shader>("Backsilver");
            return new Material(shader) {name="Backsilver",enableInstancing=true,hideFlags=HideFlags.DontSave};
        }
    }
}
