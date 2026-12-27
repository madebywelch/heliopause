using System.Collections.Generic;
using UnityEngine;

namespace Heliopause
{
    internal sealed partial class MarineModels
    {
        // Elliptical stations through a body, blade or limb. The two axes
        // need not be horizontal, so fins can change their camber and sweep.
        readonly struct Station
        {
            public readonly Vector3 center, chord, rise;
            public Station(Vector3 center,Vector3 chord,Vector3 rise)
            {
                this.center=center; this.chord=chord; this.rise=rise;
            }
        }
        static Station Trunk(float z,float y,float width,float height) =>
            new(new Vector3(0,y,z),Vector3.right*width,Vector3.up*height);
        static Station Wing(float x,float y,float z,float front,float thickness) =>
            new(new Vector3(x,y,z),Vector3.forward*front,Vector3.up*thickness);
        static Station Keel(float y,float z,float front,float thickness) =>
            new(new Vector3(0,y,z),Vector3.forward*front,Vector3.right*thickness);

        sealed class Anatomy
        {
            readonly List<Vector3> positions=new(8000);
            readonly List<int> triangles=new(46000);
            readonly List<Color32> colours=new(8000);
            readonly List<Vector3> samples=new(8000);
            static Vector3 Blend(Vector3 a,Vector3 b,Vector3 c,Vector3 d,float t) =>
                b+.5f*t*(c-a+t*(2*a-5*b+4*c-d+t*(3*(b-c)+d-a)));

            internal void Sweep(int facets,int steps,int part,Color belly,Color back,params Station[] sections)
            {
                int first=positions.Count;
                var root=sections[0];
                bool reverse=Vector3.Dot(Vector3.Cross(root.chord,root.rise),sections[1].center-root.center)<0;
                void Face(int a,int b,int c)
                {
                    triangles.Add(a);triangles.Add(reverse?c:b);triangles.Add(reverse?b:c);
                }
                int rows=(sections.Length-1)*steps;
                for(int i=0;i<=rows;i++)
                {
                    int k=Mathf.Min(i/steps,sections.Length-2);
                    float t=i/(float)steps-k;
                    var a=sections[Mathf.Max(0,k-1)];var b=sections[k];
                    var c=sections[k+1];var d=sections[Mathf.Min(k+2,sections.Length-1)];
                    var center=Blend(a.center,b.center,c.center,d.center,t);
                    var chord=Blend(a.chord,b.chord,c.chord,d.chord,t);
                    var rise=Blend(a.rise,b.rise,c.rise,d.rise,t);
                    for(int j=0;j<facets;j++)
                    {
                        float theta=2*Mathf.PI*j/facets;
                        float v=Mathf.Sin(theta),u=Mathf.Cos(theta);
                        int n=positions.Count;
                        positions.Add(center+chord*u+rise*v);
                        samples.Add(new(part,(float)i/rows,u));
                        colours.Add(Color.Lerp(belly,back,Mathf.SmoothStep(0,1,Mathf.InverseLerp(-.53f,.57f,v))));
                        if(i==0) continue;
                        int m=j+1==facets?n+1-facets:n+1;
                        Face(n-facets,m-facets,n);Face(m-facets,m,n);
                    }
                }
                int tail=positions.Count-facets;
                for(int j=2;j<facets;j++)
                {
                    Face(first,first+j,first+j-1);
                    Face(tail,tail+j-1,tail+j);
                }
            }

            internal void Eye(int side,Vector3 center,float r,Color iris,Color lid)
            {
                // Iris, raised cornea and pupil all share a circular aperture.
                var along=Vector3.right*(side*r);
                Station Ring(float outwards,float radius) =>
                    new(center+along*outwards,Vector3.forward*(r*radius),Vector3.up*(r*radius));
                Sweep(22,3,4,lid,lid,
                    Ring(-.64f,1.5f),Ring(-.3f,1.36f),Ring(-.04f,1.14f),Ring(.20f,.90f),Ring(.26f,.62f));
                Sweep(24,3,3,iris*.7f,iris,
                    Ring(.10f,.86f),Ring(.30f,.78f),Ring(.46f,.56f),Ring(.52f,.015f));
                Sweep(22,3,2,new Color(.006f,.013f,.024f),new Color(.003f,.008f,.012f),
                    Ring(.37f,.56f),Ring(.50f,.50f),Ring(.60f,.03f));
            }

            internal Mesh Finish(MarineSpecies species)
            {
                var mesh=new Mesh{name=species.ToString()};
                mesh.SetVertices(positions);mesh.SetColors(colours);mesh.SetUVs(0,samples);
                mesh.SetTriangles(triangles,0);mesh.RecalculateNormals();
                var bounds=mesh.bounds;
                bounds.Expand(bounds.size.z*.5f);
                mesh.bounds=bounds;
                return mesh;
            }
        }

        internal static Mesh Build(MarineSpecies species)
        {
            var body=new Anatomy();
            if(species==MarineSpecies.Glassfin) Glassfin(body);
            else if(species==MarineSpecies.Veilray) Veilray(body);
            else Ridgewhale(body);
            return body.Finish(species);
        }

        static void Glassfin(Anatomy body)
        {
            Color back=new(.045f,.105f,.115f), shell=new(.62f,.66f,.63f);
            Color copper=new(.20f,.15f,.085f), filament=new(.13f,.17f,.17f);
            body.Sweep(32,5,0,shell,back,
                Trunk(-.431f,.014f,.011f,.019f),Trunk(-.341f,.009f,.029f,.035f),
                Trunk(-.214f,.009f,.064f,.098f),Trunk(-.07f,.007f,.089f,.151f),
                Trunk(.092f,-.004f,.108f,.173f),Trunk(.239f,-.011f,.101f,.14f),
                Trunk(.331f,-.005f,.077f,.097f),Trunk(.422f,-.006f,.036f,.038f),
                Trunk(.459f,-.015f,.004f,.005f));
            // A deeply forked caudal fin with longer trailing ventral streamer.
            foreach(int lobe in new[]{-1,1})
            {
                body.Sweep(16,4,1,filament,copper,
                    Keel(.006f,-.407f,.058f,.015f),Keel(.043f*lobe,-.461f,.062f,.01f),
                    Keel(.086f*lobe,-.509f,.044f,.006f),Keel(.14f*lobe,-.565f,.027f,.0035f),
                    Keel((lobe<0?.20f:.178f)*lobe,-.644f,.002f,.001f));
            }
            body.Sweep(16,5,1,filament,back,Keel(.112f,-.046f,.159f,.014f),
                Keel(.154f,-.025f,.115f,.008f),Keel(.209f,-.057f,.064f,.004f),
                Keel(.256f,-.088f,.025f,.002f),Keel(.271f,-.117f,.001f,.0007f));
            body.Sweep(16,4,1,back,copper,Keel(-.094f,-.102f,.11f,.018f),
                Keel(-.151f,-.144f,.084f,.006f),Keel(-.18f,-.205f,.022f,.003f),
                Keel(-.199f,-.27f,.001f,.0006f));
            foreach(int s in new[]{-1,1})
            {
                body.Eye(s,new Vector3(.076f*s,.023f,.308f),.019f,new(.42f,.40f,.31f),new(.16f,.19f,.19f));
                body.Sweep(16,4,1,shell,filament,
                    Wing(.077f*s,-.023f,.169f,.064f,.02f),Wing(.122f*s,-.029f,.113f,.072f,.009f),
                    Wing(.167f*s,-.041f,.021f,.053f,.006f),Wing(.188f*s,-.051f,-.054f,.018f,.003f),
                    Wing(.195f*s,-.064f,-.099f,.002f,.0006f));
                // Sensory barbels grow from the lower jaw.
                body.Sweep(8,4,4,shell,copper,
                    Wing(.029f*s,-.025f,.392f,.014f,.007f),Wing(.061f*s,-.048f,.394f,.006f,.004f),
                    Wing(.084f*s,-.091f,.366f,.004f,.003f),Wing(.107f*s,-.153f,.235f,.001f,.001f));
            }
        }

        static void Veilray(Anatomy body)
        {
            Color back=new(.052f,.066f,.079f),belly=new(.56f,.59f,.56f),border=new(.115f,.135f,.14f);
            body.Sweep(40,6,0,belly,back,
                Trunk(-2.21f,.081f,.006f,.006f),Trunk(-1.96f,.047f,.016f,.012f),
                Trunk(-1.61f,-.024f,.025f,.019f),Trunk(-1.14f,-.037f,.04f,.037f),
                Trunk(-.74f,-.013f,.104f,.069f),Trunk(-.42f,.018f,.274f,.141f),
                Trunk(-.02f,.011f,.404f,.187f),Trunk(.41f,-.009f,.384f,.174f),
                Trunk(.665f,-.027f,.273f,.113f),Trunk(.757f,-.021f,.174f,.07f),
                Trunk(.817f,-.02f,.012f,.009f));
            body.Sweep(14,4,1,back,border,Keel(.047f,-.65f,.14f,.026f),
                Keel(.108f,-.681f,.097f,.013f),Keel(.157f,-.738f,.04f,.007f),
                Keel(.191f,-.805f,.004f,.003f));
            foreach(int s in new[]{-1,1})
            {
                // Elliptical leading edge, concave trailing veil and recurved tips.
                body.Sweep(42,5,1,belly,back,
                    Wing(.071f*s,.001f,-.034f,.737f,.161f),Wing(.278f*s,.006f,.017f,.665f,.146f),
                    Wing(.49f*s,.009f,.036f,.572f,.104f),Wing(.82f*s,-.006f,-.033f,.497f,.076f),
                    Wing(1.14f*s,-.048f,-.152f,.396f,.041f),Wing(1.42f*s,-.042f,-.288f,.273f,.021f),
                    Wing(1.624f*s,.012f,-.451f,.122f,.012f),Wing(1.768f*s,.105f,-.591f,.009f,.004f));
                body.Sweep(18,5,1,belly,border,
                    Wing(.178f*s,-.049f,.577f,.104f,.076f),Wing(.251f*s,-.031f,.759f,.126f,.065f),
                    Wing(.262f*s,.008f,.881f,.091f,.049f),Wing(.235f*s,.058f,.983f,.057f,.028f),
                    Wing(.207f*s,.098f,1.07f,.008f,.005f));
                body.Sweep(16,4,1,border,back,
                    Wing(.109f*s,-.012f,-.51f,.148f,.069f),Wing(.228f*s,-.033f,-.656f,.12f,.034f),
                    Wing(.291f*s,-.017f,-.775f,.087f,.026f),Wing(.305f*s,.002f,-.856f,.011f,.008f));
                body.Eye(s,new Vector3(.324f*s,.082f,.475f),.043f,new(.20f,.15f,.075f),back);
            }
        }

        static void Ridgewhale(Anatomy body)
        {
            Color dark=new(.045f,.058f,.070f),pale=new(.40f,.45f,.45f),rust=new(.095f,.088f,.078f);
            body.Sweep(52,7,0,pale,dark,
                Trunk(-3.78f,-.057f,.043f,.058f),Trunk(-3.40f,-.06f,.161f,.122f),
                Trunk(-2.84f,-.065f,.185f,.203f),Trunk(-2.071f,-.017f,.32f,.38f),
                Trunk(-1.25f,.019f,.605f,.575f),Trunk(-.13f,.054f,.796f,.769f),
                Trunk(.916f,.042f,.872f,.83f),Trunk(1.796f,.013f,.825f,.774f),
                Trunk(2.46f,-.056f,.769f,.657f),Trunk(2.994f,-.091f,.65f,.548f),
                Trunk(3.36f,-.134f,.498f,.389f),Trunk(3.611f,-.156f,.297f,.254f),
                Trunk(3.717f,-.176f,.011f,.047f));
            body.Sweep(26,5,1,dark,rust,
                Keel(.471f,-1.072f,.672f,.105f),Keel(.629f,-1.13f,.503f,.109f),
                Keel(.823f,-1.272f,.263f,.074f),Keel(1.047f,-1.485f,.106f,.034f),
                Keel(1.186f,-1.683f,.009f,.006f));
            foreach(int s in new[]{-1,1})
            {
                body.Sweep(32,5,1,pale,dark,
                    Wing(.034f*s,-.048f,-3.429f,.301f,.116f),Wing(.282f*s,-.042f,-3.446f,.346f,.111f),
                    Wing(.594f*s,-.04f,-3.584f,.362f,.082f),Wing(.985f*s,.017f,-3.69f,.254f,.052f),
                    Wing(1.346f*s,.089f,-3.884f,.119f,.031f),Wing(1.61f*s,.143f,-4.046f,.009f,.004f));
                body.Sweep(26,5,1,pale,dark,
                    Wing(.61f*s,-.214f,1.474f,.363f,.112f),Wing(.928f*s,-.239f,1.251f,.348f,.127f),
                    Wing(1.26f*s,-.354f,.896f,.335f,.095f),Wing(1.64f*s,-.494f,.486f,.294f,.079f),
                    Wing(1.965f*s,-.604f,.012f,.217f,.043f),Wing(2.115f*s,-.648f,-.442f,.012f,.007f));
                body.Eye(s,new Vector3(.728f*s,.018f,2.61f),.062f,new(.10f,.065f,.04f),dark);
                // Three longitudinal shoulder crests with decreasing relief.
                for(int j=0;j<3;j++)
                {
                    float h=j*.101f;
                    Station Ridge(float z,float y,float radius) =>
                        new(new Vector3(s*(.131f+j*.166f),y-h,z),Vector3.right*radius,Vector3.up*radius*.78f);
                    body.Sweep(12,4,4,dark,rust,
                        Ridge(-.68f,.61f,.01f),Ridge(.035f,.80f,.055f),Ridge(.90f,.862f,.075f),
                        Ridge(1.816f,.774f,.064f),Ridge(2.45f,.585f,.052f),Ridge(3.055f,.396f,.009f));
                }
            }
        }
    }
}
