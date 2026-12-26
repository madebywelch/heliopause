using System.Collections.Generic;
using UnityEngine;

namespace Heliopause
{
    public sealed partial class CargoRamp
    {
        internal const int Enamel=2;

        // Swept armour is separate from the rectangular seal behind it.
        // Intersect the offset edges before rounding each corner so the
        // reveal stays the same width along the shoulders and the flats.
        sealed class Armor
        {
            const int Edge=0, Gasket=1, Rib=3;
            readonly List<Vector3> points=new(),normals=new();
            readonly List<int>[] faces={new(),new(),new(),new()};

            void Plate(Vector2[] ring,int color,float z,float inset,float depth,float bevel)
            {
                var index=faces[color];
                int first=points.Count;
                const int steps=7;
                int count=ring.Length*(steps+1);
                for(int layer=0;layer<=5;layer++)
                {
                    float angle=Mathf.Max(0,layer-1)*Mathf.PI/8;
                    float offset=inset+(1-Mathf.Cos(angle))*bevel;
                    float height=layer==0?z:z-depth+bevel*(1-Mathf.Sin(angle));
                    for(int i=0;i<ring.Length;i++)
                    {
                        var p=ring[i];
                        var u=(p-ring[(i+ring.Length-1)%ring.Length]).normalized;
                        var v=(ring[(i+1)%ring.Length]-p).normalized;
                        var tangent=(u+v).normalized;
                        p+=Vector2.Perpendicular(tangent)*(offset/Vector2.Dot(tangent,u));
                        float r=70-offset*.35f;
                        for(int j=0;j<=steps;j++)
                        {
                            float t=j/(float)steps,a=1-t;
                            var q=p+(v*(t*t)-u*(a*a))*r;
                            var d=-Vector2.Perpendicular((u*a+v*t).normalized)*Mathf.Cos(angle);
                            points.Add(new Vector3(q.x,q.y,height)*.001f);
                            normals.Add(new Vector3(d.x,d.y,-Mathf.Sin(angle)));
                        }
                    }
                }
                for(int j=0;j<5;j++)
                for(int i=0;i<count;i++)
                {
                    int a=first+j*count+i,b=first+j*count+(i+1)%count;
                    index.Add(a); index.Add(a+count); index.Add(b);
                    index.Add(b); index.Add(a+count); index.Add(b+count);
                }
                int end=first+count*5;
                for(int i=1;i<count-1;i++)
                {
                    index.Add(end); index.Add(end+i+1); index.Add(end+i);
                }
            }

            public Mesh Mount(Transform leaf,bool upper,out MeshRenderer surface)
            {
                // The rising waist runs through both leaves when latched.
                Vector2[] outline=upper?new Vector2[]{
                    new(-1480,-837),new(1480,-837),new(1880,-584),new(1880,-378),
                    new(1410,-52),new(-1410,-52),new(-1880,-378),new(-1880,-584)
                }:new Vector2[]{
                    new(-1270,185),new(1270,185),new(1880,555),new(1880,1437),
                    new(1480,1734),new(-1480,1734),new(-1880,1437),new(-1880,555)
                };
                float baseZ=upper?-201:-231;
                Plate(outline,Edge,baseZ,0,28,12);
                Plate(outline,Gasket,baseZ-25,45,15,5);
                Plate(outline,Enamel,baseZ-38,67,25,9);
                Vector2[] brace=upper?new Vector2[]{
                    new(-1220,-674),new(1220,-674),new(1510,-482),new(1300,-320),
                    new(-1300,-320),new(-1510,-482)
                }:new Vector2[]{
                    new(-1120,412),new(1120,412),new(1450,644),new(1450,1296),
                    new(1190,1506),new(-1190,1506),new(-1450,1296),new(-1450,644)
                };
                Plate(brace,Rib,baseZ-62,0,14,5);
                Plate(brace,Enamel,baseZ-75,32,10,4);
                var mesh=new Mesh{name="Pressure shield"};
                mesh.SetVertices(points);
                mesh.SetNormals(normals);
                mesh.subMeshCount=faces.Length;
                for(int i=0;i<faces.Length;i++) mesh.SetTriangles(faces[i],i,false);
                mesh.RecalculateBounds();
                mesh.UploadMeshData(true);
                var item=new GameObject(mesh.name).transform;
                item.SetParent(leaf,false);
                item.gameObject.AddComponent<MeshFilter>().sharedMesh=mesh;
                var m=FreightCase.Palette;
                surface=item.gameObject.AddComponent<MeshRenderer>();
                surface.sharedMaterials=new[]{m[Alloy],m[Rubber],m[Shell],m[Chrome]};
                return mesh;
            }
        }
    }
}
