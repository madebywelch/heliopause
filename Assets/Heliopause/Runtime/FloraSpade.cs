using System.Collections.Generic;
using UnityEngine;
using static UnityEngine.Mathf;
using Object=UnityEngine.Object;

namespace Heliopause
{
    public sealed partial class FloraField
    {
        // The dark damp loam that sedge stands in, as Basalt.shader paints it.
        internal static readonly Vector4 Loam=new(.034f,.0325f,.0165f,1);
        readonly Mesh[] sodMarks=new Mesh[4];
        Material sodEarth;
        internal Material Earth
        {
            get
            {
                if(sodEarth) return sodEarth;
                sodEarth=new Material(Resources.Load<Shader>("Burrow")){name="Damp earth",hideFlags=HideFlags.HideAndDontSave};
                sodEarth.SetVector("_Soil",Loam);
                sodEarth.SetFloat("_Relief",.006f);
                return sodEarth;
            }
        }

        // What the spade leaves on the ground. Keep it cosmetic, so lifting
        // turf never edits the terrain under a building.
        void DrawPasture(Vector3 camera,Quaternion inv)
        {
            foreach(var plug in sedges.Values)
            {
                if(plug.seed!=seed) continue;
                if(!plug.Placed && (!Beds(plug.Donor).TryGetValue(plug.Donor,out var other) || sedges[other].OffGround))
                    SoilMark(plug.Donor,Sod.Mark.Gap);
                if(!plug.OffGround) SoilMark(plug.Bed,plug.carrier==-1?Sod.Mark.Loose:plug.composted?Sod.Mark.Compost:Sod.Mark.Pressed);
            }

            void SoilMark((int,int,int) site,Sod.Mark mark)
            {
                SedgePoint(site,out double e,out double n);
                float x=(float)(e-east),z=(float)(n-north);
                float distance=(x-camera.x)*(x-camera.x)+(z-camera.z)*(z-camera.z);
                if(distance>12*12 || Abs(camera.y)>80 || !CachedFloor(e,n,out float y,out var normal)) return;
                var position=new Vector3(x,y-height,z);
                float fade=1-InverseLerp(8,12,(position-camera).magnitude);
                if(fade<=0) return;
                ref var mesh=ref sodMarks[(int)mark];
                if(!mesh) mesh=Sod.OnGround(mark);
                // No two cuts lie the same way round.
                var turn=Quaternion.AngleAxis((site.Item1*137+site.Item2*59+site.Item3*83)%360,Vector3.up);
                var pose=Matrix4x4.TRS(inv*position,inv*Quaternion.FromToRotation(Vector3.up,normal)*turn,Vector3.one*fade);
                Graphics.RenderMesh(new RenderParams(Earth){layer=Sightlines.Landscape,receiveShadows=true},mesh,0,pose);
            }
        }

        internal enum BedMark { Lift, Roots, Wilts }
        double markedEast,markedNorth;
        BedMark bedMark;
        int markedFrame=-1;
        Mesh bedRing;
        readonly Material[] bedLight=new Material[3];

        // The tuft or the bed that E is about to change.
        internal void MarkBed((int,int,int) site,BedMark mark)
        {
            SedgePoint(site,out double e,out double n);
            MarkBed(e,n,mark);
        }

        void MarkBed(double e,double n,BedMark mark) =>
            (markedEast,markedNorth,bedMark,markedFrame)=(e,n,mark,Time.frameCount);

        void DrawBedMark(Quaternion inv)
        {
            if(markedFrame!=Time.frameCount) return;
            double e=markedEast,n=markedNorth;
            if(!CachedFloor(e,n,out float y,out var normal)) return;
            if(!bedRing) bedRing=BedRing();
            ref var light=ref bedLight[(int)bedMark];
            if(!light) light=new Material(Resources.Load<Shader>("HomeOutline")){hideFlags=HideFlags.HideAndDontSave,
                color=bedMark switch
                {
                    BedMark.Lift=>new Color(1.1f,1.05f,.9f,.8f),
                    BedMark.Roots=>new Color(.06f,2.4f,.68f,.84f),
                    _=>new Color(2,.38f,.03f,.85f)
                }};
            var position=new Vector3((float)(e-east),y-height,(float)(n-north))+normal*.03f;
            var pose=Matrix4x4.TRS(inv*position,inv*Quaternion.FromToRotation(Vector3.up,normal),Vector3.one);
            Graphics.RenderMesh(new RenderParams(light){layer=Sightlines.Landscape,receiveShadows=false,
                shadowCastingMode=UnityEngine.Rendering.ShadowCastingMode.Off},bedRing,0,pose);
        }

        // Lines for HomeOutline.shader: along in the normal, half width in the uv.
        static Mesh BedRing()
        {
            const int sides=48;
            const float radius=.19f,half=.005f;
            var points=new List<Vector3>();
            var along=new List<Vector3>();
            var widths=new List<Vector2>();
            var faces=new List<int>();
            for(int i=0;i<=sides;i++)
            {
                float a=2*PI*i/sides;
                for(int side=-1;side<=1;side+=2)
                {
                    points.Add(new Vector3(Sin(a),0,Cos(a))*radius);
                    along.Add(new Vector3(Cos(a),0,-Sin(a)));
                    widths.Add(new Vector2(side*half,0));
                }
                if(i==sides) break;
                int p=2*i;
                faces.AddRange(new[]{p,p+1,p+2,p+2,p+1,p+3});
            }
            var mesh=new Mesh{name="Bed ring",hideFlags=HideFlags.HideAndDontSave};
            mesh.SetVertices(points);
            mesh.SetNormals(along);
            mesh.SetUVs(0,widths);
            mesh.SetTriangles(faces,0);
            mesh.UploadMeshData(true);
            return mesh;
        }

        internal static int PlugModel(CrewPlants.Change plug) => plug.Shrub
            ? FirstKeepnut+(int)(plug.Lineage%Keepnut.Forms) : plug.bloom
            ? KnotFirst+(int)(plug.Lineage%Knotbloom.OrdinaryForms) : plug.line;
        internal Mesh SedgeMesh(int line) => line>=FirstKeepnut ? Keepnut.Build(line-FirstKeepnut,0,0) : Build(line,0);
        internal static float PlugSoil(int model) =>
            model>=FirstKeepnut ? Keepnut.Soil : model>=KnotFirst ? Knotbloom.Soil : 0;
    }

    public sealed partial class HeldTools
    {
        SedgeModel sedge;
        float raiseSedge;

        internal sealed class SedgeModel
        {
            static readonly Quaternion Handle=CellHands.Hand.GloveFor(1);
            static readonly Quaternion CaseHold=Quaternion.Euler(15,17,4)*Handle;
            // Palm up, fingers cupped around the far edge of the soil.
            static readonly Quaternion Palm=Quaternion.Inverse(Handle);
            static readonly Quaternion ClodHold=Quaternion.Euler(-6,-40,6)*Palm;
            Mesh cupped;
            internal Mesh Cupped => cupped ? cupped : cupped=ToolGrip.MakeGlove(Glove.Shape.Relaxed);
            internal static Quaternion Hold(bool loose) => loose?ClodHold:CaseHold;
            readonly KeeperCase carrier;
            readonly Transform sod,mount;
            readonly Mesh clod;
            readonly MeshFilter tuft;
            Mesh blades;
            int sedgeLine=-1;

            internal SedgeModel(Transform mount,FloraField field)
            {
                this.mount=mount;
                carrier=new KeeperCase(mount);
                carrier.Frame.localRotation=Quaternion.Inverse(Handle);
                carrier.Frame.localPosition=carrier.Frame.localRotation*(-KeeperCase.HandleCentre);
                sod=Child(carrier.Frame,"Ribbon Sedge with roots");
                clod=Sod.InHand();
                sod.gameObject.AddComponent<MeshFilter>().sharedMesh=clod;
                var earth=sod.gameObject.AddComponent<MeshRenderer>();
                earth.sharedMaterial=field.Earth;
                var grain=new MaterialPropertyBlock();
                // Torn open it is a little paler than the trodden face of the ground.
                Vector4 loam=FloraField.Loam*2.2f;
                loam.w=0;
                grain.SetVector("_Soil",loam);
                earth.SetPropertyBlock(grain);
                var plant=Child(sod,"Blades");
                tuft=plant.gameObject.AddComponent<MeshFilter>();
                var surface=plant.gameObject.AddComponent<MeshRenderer>();
                surface.sharedMaterial=field.leaves;
                var block=new MaterialPropertyBlock();
                block.SetVector("_PlantCoverage",new Vector4(1,0,0,0));
                // Oil on the ground below does not reach what is carried over it.
                block.SetVector("_OilSeep",Vector4.zero);
                surface.SetPropertyBlock(block);
            }

            internal void Show(FloraField field,CrewPlants.Change plug)
            {
                bool plant=plug.kind==CrewPlants.Change.Sedge;
                bool loose=plant && plug.loose;
                carrier.Frame.gameObject.SetActive(!loose);
                Power(plug);
                var parent=loose?mount:carrier.Frame;
                if(sod.parent!=parent) sod.SetParent(parent,false);
                sod.localRotation=loose?Handle:Quaternion.Euler(0,0,-90);
                sod.localPosition=loose?sod.localRotation*new Vector3(-.024f,.056f,-.025f):new Vector3(-.119f,0,-.081f);
                sod.gameObject.SetActive(plant);
                if(!plant)
                {
                    field.game.Fauna.FillCase(carrier,field.Sleepers);
                    return;
                }
                carrier.ClearPair();
                int model=FloraField.PlugModel(plug);
                if(sedgeLine!=model)
                {
                    if(blades) Object.Destroy(blades);
                    tuft.sharedMesh=blades=field.SedgeMesh(sedgeLine=model);
                }
                // Gather the blades along the long axis without trimming the saved cut.
                var bounds=blades.bounds;
                float scale=Clamp(plug.size,.6f,1.05f)*(.23f+.77f*plug.clipped);
                var fit=new Vector3(Min(scale,.087f/Max(.001f,Abs(bounds.center.x)+bounds.extents.x)),
                    Min(scale,.252f/Max(.001f,bounds.max.y)),Min(scale,.05f/Max(.001f,Abs(bounds.center.z)+bounds.extents.z)));
                // Fit the healthy crown first so the height limit cannot hide wilting.
                float remaining=plug.Shrub && plug.injured ? .6f : .23f+.77f*plug.clipped;
                float healthy=plug.Shrub ? plug.size/remaining : plug.size;
                float crown=Min(Clamp(healthy,.6f,1.05f),.245f/Max(.001f,bounds.max.y));
                tuft.transform.localScale=loose?Vector3.one*(crown*remaining):fit;
                // Keep the mesh soil line on the sod even after a cut shortens the stems.
                tuft.transform.localPosition=Vector3.up*(.046f-FloraField.PlugSoil(sedgeLine)*tuft.transform.localScale.y);
            }

            internal Transform Frame => carrier.Frame;
            internal void Power(in CrewPlants.Change plug) => carrier.Power(plug);

            internal void Hide()
            {
                if(sod && sod.gameObject.activeSelf) sod.gameObject.SetActive(false);
                if(carrier.Frame && carrier.Frame.gameObject.activeSelf) carrier.Frame.gameObject.SetActive(false);
            }

            internal void Dispose()
            {
                if(blades) Object.Destroy(blades);
                if(clod) Object.Destroy(clod);
                if(cupped) Object.Destroy(cupped);
                carrier.Dispose();
            }
        }

        bool CarrySedge(bool free,float dt)
        {
            if(!free || game.Pack.Held!=Inventory.Tool.None ||
                !game.weather.TryGetComponent<FloraField>(out var field) || !field.InHand(out var plug) && !field.PairInHand)
            {
                if(raiseSedge>0 && !cells.Right.Lent) hand.Wear(null);
                sedge?.Hide();
                raiseSedge=0;
                return false;
            }
            sedge??=new SedgeModel(mount,field);
            raiseSedge=MoveTowards(raiseSedge,1,dt/.36f);
            float up=SmoothStep(0,1,raiseSedge);
            var grip=plug.loose?new Vector3(.203f,-.17f,.45f):new Vector3(.205f,-.325f,.63f);
            mount.localPosition=grip-Vector3.up*(.28f*(1-up))+.024f*game.Feet.Heave;
            mount.localRotation=SedgeModel.Hold(plug.loose);
            mount.localScale=Vector3.one*.9f;
            sedge.Show(field,plug);
            hand.Wear(plug.loose?sedge.Cupped:null);
            hand.Pose(1,up,.9f,.35f);
            return true;
        }
    }

    // Torn turf for the Burrow shader. A spade parts the soil along its roots, so
    // nothing here is round: lumps of a few centimetres, crumbs, and root ends.
    sealed class Sod
    {
        internal enum Mark { Gap, Loose, Pressed, Compost }

        readonly List<Vector3> points=new(), normals=new();
        readonly List<Color> colours=new();
        readonly List<int> faces=new();
        readonly System.Random random;
        Sod(int seed) => random=new System.Random(seed);

        float Any(float low,float high) => Lerp(low,high,(float)random.NextDouble());

        // About -1 to 1, the same for the skin and for what lies on it.
        static float Rough(Vector3 p,float pitch)
        {
            p=p*pitch+Vector3.one*37.3f;
            return (PerlinNoise(p.x,p.y+p.z*.7f)+PerlinNoise(p.z+9.1f,p.x-p.y*.8f)-.94f)*1.6f;
        }

        // Rings about the upright axis, from the middle of the top outwards.
        void Skin(int rings,int sides,System.Func<int,float,(Vector3 at,Color part)> shape)
        {
            int first=points.Count;
            for(int r=0;r<rings;r++)
            for(int s=0;s<sides;s++)
            {
                var (at,part)=shape(r,2*PI*s/sides);
                points.Add(at);
                normals.Add(Vector3.zero);
                colours.Add(part);
            }
            for(int r=0;r+1<rings;r++)
            for(int s=0;s<sides;s++)
            {
                int p=first+r*sides+s,q=first+r*sides+(s+1)%sides;
                Face(p,p+sides,q);
                Face(q,p+sides,q+sides);
            }
            for(int i=first;i<points.Count;i++) normals[i]=normals[i].sqrMagnitude>0?normals[i].normalized:Vector3.up;

            void Face(int a,int b,int c)
            {
                var n=Vector3.Cross(points[b]-points[a],points[c]-points[a]);
                (normals[a],normals[b],normals[c])=(normals[a]+n,normals[b]+n,normals[c]+n);
                faces.Add(a);
                faces.Add(b);
                faces.Add(c);
            }
        }

        void Crumb(Vector3 at,float half)
        {
            Rubble.Lump(points,normals,faces,at,Quaternion.Euler(Any(0,360),Any(0,360),Any(0,360)),
                new Vector3(half,half*Any(.55f,.9f),half*Any(.7f,1.2f)),0,random.Next(1000));
            while(colours.Count<points.Count) colours.Add(Color.clear);
        }

        // A thread that thins out to nothing.
        void Root(List<Vector3> way,float thick,float dark=0)
        {
            int first=points.Count;
            for(int i=0;i<way.Count;i++)
            {
                var along=(way[Min(i+1,way.Count-1)]-way[Max(i-1,0)]).normalized;
                var side=Vector3.Cross(along,Abs(along.y)>.8f?Vector3.right:Vector3.up).normalized;
                float half=thick*.5f*(1-.85f*i/(way.Count-1));
                for(int k=0;k<3;k++)
                {
                    var n=Quaternion.AngleAxis(120*k,along)*side;
                    points.Add(way[i]+n*half);
                    normals.Add(n);
                    colours.Add(new Color(dark,0,1,1));
                    if(i==0) continue;
                    int p=first+3*(i-1)+k,q=first+3*(i-1)+(k+1)%3;
                    faces.AddRange(new[]{p,q,p+3,q,q+3,p+3});
                }
            }
        }

        Mesh Finish(string name)
        {
            var mesh=new Mesh{name=name,hideFlags=HideFlags.HideAndDontSave};
            mesh.SetVertices(points);
            mesh.SetNormals(normals);
            mesh.SetColors(colours);
            mesh.SetTriangles(faces,0);
            mesh.UploadMeshData(true);
            return mesh;
        }

        static Vector3 Polar(float angle,float radius,float y) => new(Sin(angle)*radius,y,Cos(angle)*radius);

        internal static Mesh OnGround(Mark mark)
        {
            // Radius and height, then how dark and how crumbled.
            var profile=mark switch
            {
                Mark.Gap=>new Vector4[]{new(0,.004f,.86f,0),new(.040f,.005f,.86f,0),new(.066f,.006f,.82f,0),new(.079f,.011f,.70f,0),new(.088f,.021f,.42f,0),
                    new(.099f,.026f,.12f,0),new(.116f,.021f,0,0),new(.138f,.011f,0,.2f),new(.168f,.003f,0,.6f),new(.205f,-.012f,0,1)},
                Mark.Compost=>new Vector4[]{new(0,.008f,.44f,0),new(.050f,.012f,.55f,0),new(.096f,.016f,.60f,0),
                    new(.135f,.014f,.54f,0),new(.171f,.010f,.50f,0),new(.205f,.005f,.32f,.25f),new(.236f,-.008f,0,1)},
                // A crack stays round the plug until somebody presses it in.
                Mark.Loose=>new Vector4[]{new(0,.031f,0,0),new(.035f,.033f,0,0),new(.062f,.031f,0,0),new(.076f,.022f,.2f,0),new(.084f,.008f,.62f,0),
                    new(.094f,.013f,.2f,0),new(.112f,.014f,0,.05f),new(.138f,.008f,0,.3f),new(.168f,.002f,0,.65f),new(.205f,-.012f,0,1)},
                _=>new Vector4[]{new(0,.006f,0,0),new(.035f,.006f,0,0),new(.062f,.007f,0,0),new(.084f,.007f,0,.1f),
                    new(.108f,.005f,0,.3f),new(.136f,.003f,0,.55f),new(.165f,0,0,.8f),new(.195f,-.010f,0,1)}
            };
            var sod=new Sod(11+(int)mark);
            float loose=mark==Mark.Pressed?.25f:1;
            // The blade went in on one side and the soil came up on the other.
            float Lip(float angle) => Clamp(.75f+.45f*Cos(angle)+.65f*Rough(Polar(angle,.10f,0),21),.12f,1.7f);
            float Reach(float angle,float r) => r*(1+.05f*Sin(4*angle+.6f)+.17f*Rough(Polar(angle,.09f,.02f),17)+.09f*Rough(Polar(angle,.09f,r),48));
            sod.Skin(profile.Length,52,(ring,angle)=>
            {
                var p=profile[ring];
                var at=Polar(angle,Reach(angle,p.x),p.y);
                if(p.y>.006f) at.y=.006f+(p.y-.006f)*(p.x>.07f?Lip(angle):1);
                if(p.z<.7f && p.w<1) at.y+=loose*(.005f*Rough(at,45)+.003f*Rough(at,110));
                return (at,new Color(p.z,p.w,0,1));
            });
            for(int i=0;i<(mark==Mark.Pressed?7:34);i++)
            {
                // Most of them roll off the high side, a few lie well out.
                float angle=sod.Any(-1,1)*sod.Any(.4f,1)*PI, out_=sod.Any(0,1);
                float size=Lerp(.0085f,.0022f,out_)*sod.Any(.6f,1.3f);
                float r=Lerp(.094f,.215f,out_*out_);
                float y=r<.15f?Lerp(.022f*loose,.003f,InverseLerp(.10f,.15f,r))*Lip(angle):0;
                sod.Crumb(Polar(angle,Reach(angle,r),y+size*.3f),size);
            }
            if(mark==Mark.Gap) for(int i=0;i<17;i++)
            {
                // Torn ends that reach in from the wall.
                float angle=sod.Any(0,2*PI),r=Reach(angle,.092f),y=sod.Any(.010f,.017f),turn=sod.Any(-.5f,.5f),length=sod.Any(.012f,.036f);
                var way=new List<Vector3>();
                for(int k=0;k<5;k++) way.Add(Polar(angle+turn*k*k/16,r-length*k/4,y+.004f*Sin(k*1.4f+i)));
                sod.Root(way,sod.Any(.0016f,.0030f),.3f);
            }
            return sod.Finish("Sod "+mark);
        }

        internal static Mesh InHand()
        {
            var profile=new Vector2[]{new(0,.045f),new(.034f,.047f),new(.058f,.049f),new(.071f,.043f),new(.077f,.030f),new(.077f,.010f),
                new(.072f,-.010f),new(.064f,-.028f),new(.052f,-.044f),new(.034f,-.056f),new(0,-.062f)};
            const int rings=27;
            var sod=new Sod(5);

            // Point on the torn surface, share 0 in the middle of the top and 1 below.
            Vector3 On(float angle,float share,float above,out float hollow)
            {
                float t=Clamp01(share)*(profile.Length-1);
                int k=Min((int)t,profile.Length-2);
                var p=Vector2.Lerp(profile[k],profile[k+1],t-k);
                var at=Polar(angle,p.x,p.y);
                float broad=Rough(at,23),fine=Rough(at,62);
                hollow=Clamp01(-.55f*broad-.45f*fine);
                // Turf holds the top together. Below, it broke where it liked.
                float torn=Lerp(.35f,1,InverseLerp(.2f,.6f,share));
                var away=new Vector3(at.x,.6f*at.y,at.z).normalized;
                return at+away*(torn*(.017f*broad+.010f*fine)+above);
            }

            sod.Skin(rings,46,(ring,angle)=>
            {
                var at=On(angle,ring/(rings-1f),0,out float hollow);
                return (at,new Color(.55f*hollow,0,0,1));
            });
            for(int i=0;i<64;i++)
            {
                float size=sod.Any(.0025f,.0095f);
                sod.Crumb(On(sod.Any(0,2*PI),i<34?sod.Any(.12f,.38f):sod.Any(.4f,.95f),size*.25f,out _),size);
            }
            for(int i=0;i<56;i++)
            {
                float angle=i*2.4f+sod.Any(-.3f,.3f),share=sod.Any(.30f,.72f),bend=sod.Any(-.10f,.10f);
                var way=new List<Vector3>();
                // It hugs the soil, dips under a crumb here and there and then hangs free.
                for(int k=0;k<6;k++)
                {
                    way.Add(On(angle,share,sod.Any(.0002f,.0030f),out _));
                    angle+=bend+sod.Any(-.07f,.07f);
                    share=Min(.93f,share+.05f);
                }
                var end=way[^1];
                var drift=new Vector3(end.x,0,end.z)*sod.Any(-.05f,.16f);
                float hang=sod.Any(.004f,.013f);
                for(int k=1;k<5;k++) way.Add(end+drift*k+new Vector3(sod.Any(-.002f,.002f),-hang*k,sod.Any(-.002f,.002f)));
                sod.Root(way,sod.Any(.0016f,.0036f));
                if(i%6==0) sod.Crumb(way[^2],sod.Any(.0018f,.0034f));
            }
            return sod.Finish("Root ball");
        }
    }
}
