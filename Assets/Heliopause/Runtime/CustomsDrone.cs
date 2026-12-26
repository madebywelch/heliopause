using System.Collections.Generic;
using UnityEngine;
using Object=UnityEngine.Object;

namespace Heliopause
{
    // The optical collar, nacelle bands and tail beacon share a circuit.
    // From either direction the pilot can see acquisition and release.
    sealed class CustomsDrone
    {
        const int Ceramic=0, Alloy=1, Hazard=2, Signal=3;
        readonly GameObject craft;
        readonly Mesh airframe,impeller;
        readonly Transform[] fans=new Transform[2];
        readonly Material[] finish=new Material[4];

        public CustomsDrone()
        {
            var lit=Shader.Find("Universal Render Pipeline/Lit");
            Material Paint(string name,Color32 color,float metal,float gloss)
            {
                var m=new Material(lit){name=name};
                m.SetColor("_BaseColor",color);
                m.SetFloat("_Metallic",metal);
                m.SetFloat("_Smoothness",gloss);
                return m;
            }
            finish[Ceramic]=Paint("Patrol enamel",new(215,218,209,255),.21f,.51f);
            finish[Alloy]=Paint("Patrol graphite",new(48,59,66,255),.73f,.48f);
            finish[Hazard]=Paint("Safety orange",new(246,108,24,255),.15f,.39f);
            finish[Signal]=Paint("Interrogator",new(44,53,65,255),.16f,.68f);
            finish[Signal].EnableKeyword("_EMISSION");
            airframe=Build();
            craft=new GameObject("Customs / twin duct patrol"){hideFlags=HideFlags.DontSave};
            craft.AddComponent<MeshFilter>().sharedMesh=airframe;
            craft.AddComponent<MeshRenderer>().sharedMaterials=finish;
            impeller=Rotor();
            for(int i=0;i<fans.Length;i++)
            {
                var rotor=new GameObject("Duct rotor");
                var pivot=fans[i]=rotor.transform;
                pivot.SetParent(craft.transform,false);
                pivot.localPosition=new Vector3(i==0?-2.82f:2.82f,.04f,0);
                // Counterrotate the starboard fan using the opposite blade pitch.
                if(i==1) pivot.localScale=new(-1,1,1);
                rotor.AddComponent<MeshFilter>().sharedMesh=impeller;
                rotor.AddComponent<MeshRenderer>().sharedMaterial=finish[Alloy];
            }
        }

        public void Show(Quaternion inverse,Vector3 offset,Color signal,float pulse)
        {
            Vector3 look=new(-offset.x,0,-offset.z);
            if(look.sqrMagnitude<.01f) look=Vector3.forward;
            craft.transform.SetPositionAndRotation(inverse*offset,inverse*Quaternion.LookRotation(look));
            finish[Signal].SetColor("_EmissionColor",signal*pulse);
            float angle=(float)(BinarySystem.Time%1)*360*7;
            for(int i=0;i<fans.Length;i++)
                fans[i].localRotation=Quaternion.Euler(0,i==0?angle:-angle,0);
            if(!craft.activeSelf) craft.SetActive(true);
        }

        public void Hide()
        {
            if(craft.activeSelf) craft.SetActive(false);
        }

        public void Dispose()
        {
            Object.Destroy(craft);
            Object.Destroy(airframe);
            Object.Destroy(impeller);
            foreach(var paint in finish) Object.Destroy(paint);
        }

        static Mesh Rotor()
        {
            const int blades=11;
            var vertices=new List<Vector3>();
            var faces=new List<int>();
            for(int i=0;i<blades;i++)
            {
                var q=Quaternion.Euler(0,i*360f/blades,0);
                for(int j=0;j<=6;j++)
                {
                    float t=j/6f;
                    var center=new Vector3(.265f+.704f*t,0,-.15f*t*t);
                    var chord=new Vector3(0,.056f-.032f*t,.070f+.074f*t);
                    int n=vertices.Count;
                    vertices.Add(q*(center-chord));
                    vertices.Add(q*(center+chord));
                    vertices.Add(q*(center+chord+Vector3.up*.02f));
                    vertices.Add(q*(center-chord+Vector3.up*.02f));
                    if(j==0) continue;
                    for(int k=0;k<4;k++)
                    {
                        int p=n+k,b=n+(k+1)%4;
                        faces.Add(p-4); faces.Add(p); faces.Add(b);
                        faces.Add(p-4); faces.Add(b); faces.Add(b-4);
                    }
                }
                int end=vertices.Count-4;
                faces.Add(end); faces.Add(end+2); faces.Add(end+1);
                faces.Add(end); faces.Add(end+3); faces.Add(end+2);
            }
            var rotor=new Mesh{name="Customs / swept rotor"};
            rotor.SetVertices(vertices);
            rotor.SetTriangles(faces,0);
            rotor.RecalculateNormals();
            rotor.UploadMeshData(true);
            return rotor;
        }

        static Mesh Build()
        {
            var points=new List<Vector3>(4096);
            List<int>[] faces={new(),new(),new(),new()};
            const int segments=48;
            // Fold a section back through the duct to leave an open, finished bore.
            void Loft(Vector3 center,Vector3 right,Vector3 up,params (float z,float r,int paint)[] rings)
            {
                var axis=Vector3.Cross(right,up).normalized;
                int start=points.Count;
                foreach(var (z,r,paint) in rings)
                {
                    int first=points.Count;
                    for(int i=0;i<segments;i++)
                    {
                        float a=i*(2*Mathf.PI/segments);
                        points.Add(center+axis*z+(right*Mathf.Cos(a)+up*Mathf.Sin(a))*r);
                        if(first==start) continue;
                        int b=first+i,c=first+(i+1)%segments;
                        var f=faces[paint];
                        f.Add(b-segments); f.Add(c-segments); f.Add(b);
                        f.Add(c-segments); f.Add(c); f.Add(b);
                    }
                }
            }

            // Pressure vessel, rear heat sink and the shrouded lens at the bow.
            Loft(Vector3.zero,Vector3.right,Vector3.up*.79f,
                (-2.36f,.001f,Alloy),(-2.36f,.37f,Alloy),(-2.35f,.43f,Signal),(-2.30f,.57f,Signal),
                (-2.20f,.68f,Alloy),(-2.08f,.70f,Alloy),(-2.03f,.77f,Alloy),(-1.91f,.81f,Ceramic),
                (-1.65f,.92f,Hazard),(-1.45f,.98f,Ceramic),(-1.4f,.96f,Alloy),
                (-1.34f,.96f,Alloy),(-1.29f,1.035f,Alloy),(-1.08f,1.08f,Ceramic),
                (0,1.24f,Ceramic),(.49f,1.24f,Ceramic),(.54f,1.21f,Alloy),(.6f,1.215f,Alloy),
                (.66f,1.24f,Ceramic),(.75f,1.22f,Ceramic),
                (1.03f,1.16f,Alloy),(1.30f,1.06f,Hazard),(1.56f,.93f,Ceramic),(1.63f,.84f,Ceramic),
                (1.65f,.80f,Alloy),(1.65f,.74f,Alloy),(1.86f,.74f,Alloy),(1.94f,.71f,Ceramic),
                (1.97f,.66f,Alloy),(1.97f,.60f,Signal),(1.97f,.48f,Alloy),(1.93f,.44f,Alloy),(1.83f,.42f,Alloy),
                (1.90f,.34f,Alloy),(1.95f,.18f,Alloy),(1.97f,.001f,Alloy));
            foreach(int side in new[]{-1,1})
            {
                // The flattened spar seats the nacelle's inner wall.
                Loft(Vector3.zero,Vector3.up*.27f,side*Vector3.forward,
                    (.80f,.84f,Alloy),(1.23f,.84f,Alloy),(1.29f,.75f,Hazard),(1.57f,.60f,Ceramic));
                var duct=new Vector3(side*2.82f,0,0);
                Loft(duct,Vector3.right,Vector3.back,
                    (-.35f,.001f,Alloy),(-.32f,.17f,Alloy),(-.24f,.28f,Alloy),
                    (-.17f,.31f,Hazard),(.10f,.31f,Alloy),(.15f,.29f,Alloy),
                    (.23f,.24f,Ceramic),(.28f,.16f,Ceramic),(.30f,.001f,Hazard));
                for(int i=0;i<4;i++)
                {
                    var turn=Quaternion.Euler(0,i*90+30,0);
                    Loft(duct+Vector3.down*.18f,turn*Vector3.right*.42f,Vector3.up,
                        (.25f,.089f,Alloy),(.97f,.063f,Alloy),(1.08f,.068f,Alloy));
                }
                Loft(duct,Vector3.right,Vector3.back,
                    (-.36f,1.09f,Alloy),(-.36f,1.24f,Alloy),(-.29f,1.33f,Signal),(-.20f,1.36f,Alloy),
                    (.10f,1.38f,Ceramic),(.19f,1.38f,Signal),(.28f,1.36f,Hazard),(.35f,1.31f,Alloy),
                    (.38f,1.19f,Ceramic),(.35f,1.10f,Alloy),(.22f,1.04f,Alloy),(.04f,1.04f,Signal),
                    (-.12f,1.04f,Alloy),(-.36f,1.09f,Alloy));
            }
            var mesh=new Mesh{name="Customs / shrouded lift fans"};
            mesh.SetVertices(points);
            mesh.subMeshCount=faces.Length;
            for(int i=0;i<faces.Length;i++) mesh.SetTriangles(faces[i],i);
            mesh.RecalculateNormals();
            mesh.UploadMeshData(true);
            return mesh;
        }
    }
}
