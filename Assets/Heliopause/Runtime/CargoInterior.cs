using UnityEngine;
using UnityEngine.Rendering.Universal;
using static UnityEngine.Mathf;
using static Heliopause.FreightCase;
using Kind=Heliopause.HullFinish.Kind;

namespace Heliopause
{
    [Unity.Scripting.LifecycleManagement.AutoStaticsCleanup]
    public sealed partial class CargoInterior
    {
        const float Fore=-9.35f,Aft=-17.30f,Mid=(Fore+Aft)*.5f,Length=Fore-Aft;
        [Unity.Scripting.LifecycleManagement.NoAutoStaticsCleanup]
        static readonly float[] Frames={-9.74f,-12.30f,-14.60f,-16.64f};
        static bool Reactor(int side,float z) => side>0 && z> -12.68f;

        // Local, alternate and peer hulls use this same open-ended structure.
        // Both thresholds are owned by the doors and must remain passable.
        public static void BuildWalk(Transform parent)
        {
            var frame=new GameObject("Cargo pressure liner").transform;
            frame.SetParent(parent,false);
            void Surface(string name,Vector3 center,Vector3 size,float roll=0)
            {
                var child=new GameObject(name).transform;
                child.SetParent(frame,false);
                child.localPosition=center;
                child.localRotation=Quaternion.Euler(0,0,roll);
                child.gameObject.AddComponent<BoxCollider>().size=size;
            }
            Surface("Cargo deck",new(0,-.055f,Mid),new(4.46f,.15f,Length+.002f));
            Surface("Cargo overhead",new(0,2.71f,Mid),new(4.46f,.12f,Length+.002f));
            for(int i=0;i<3;i++)
                Surface("Cargo diffuser",new(0,2.57f,FreightRack.Center(i,true).z),new(.73f,.16f,1.92f));
            foreach(float z in Frames)
                Surface("Cargo crossmember",new(0,2.59f,z),new(3.64f,.11f,.144f));
            Surface("Service reel",new(-1.965f,2.17f,-13.45f),new(.33f,.2f,.32f));
            for(int s=-1;s<=1;s+=2)
            {
                Surface("Cargo liner",new(s*2.22f,1.33f,Mid),new(.08f,2.68f,Length));
                Surface("Cargo shoulder",new(s*2.045f,2.515f,Mid),new(.53f,.072f,Length),-s*45);
                float start=s<0?Frames[0]:-12.69f,end=Frames[Frames.Length-1];
                Surface("Cargo panels",new(s*2.155f,1.15f,(start+end)*.5f),new(.05f,2.22f,start-end));
                foreach(float z in Frames)
                    if(!Reactor(s,z)) Surface("Cargo frame",new(s*2.12f,1.16f,z),new(.12f,2.32f,.15f));
            }
        }

        internal static readonly Quaternion Tilt=Quaternion.Euler(44,0,0);
        static readonly Vector3 Face=new(0,-.275f,-.457f);
        internal static readonly Vector3 Label=Face-Tilt*Vector3.forward*.013f;
        static readonly Quaternion Up=Quaternion.Euler(-90,0,0),Side=Quaternion.Euler(0,90,0);
        const int Liner=0,Petrol=1,Frame=2,Track=3,Grip=4,Orange=5,Lens=6,Guide=7;
        static Kit kit=default;
        readonly Light[] lamps;
        readonly bool solid;

        internal CargoInterior(Transform parent,bool local)
        {
            kit??=new Kit();
            solid=local;
            kit.Hold.Instance(parent);
            var place=new MaterialPropertyBlock();
            for(int i=0;i<3;i++)
            {
                // The three spans share one pressing. Scuffs must not repeat.
                var span=kit.Bay.Instance(parent);
                span.localPosition=new(0,0,FreightRack.Center(i,true).z);
                place.SetVector("_Shift",span.localPosition);
                span.GetComponent<MeshRenderer>().SetPropertyBlock(place);
            }
            if(!local) return;
            lamps=new Light[6];
            for(int i=0;i<3;i++)
            {
                var center=FreightRack.Center(i,true);
                var go=new GameObject("Cargo downlight").transform;
                go.SetParent(parent,false);
                go.localPosition=new(0,2.48f,center.z);
                go.localRotation=Quaternion.LookRotation(new(Sign(center.x)*.26f,-1,0),Vector3.forward);
                var lamp=lamps[2*i]=go.gameObject.AddComponent<Light>();
                lamp.type=LightType.Spot;
                lamp.spotAngle=100;
                lamp.innerSpotAngle=52;
                lamp.range=3.65f;
                lamp.color=new Color(1,.89f,.77f);
                lamp.intensity=9.6f;
                lamp.shadows=LightShadows.Soft;
                lamp.shadowStrength=.74f;
                lamp.shadowBias=.25f;
                lamp.shadowNormalBias=.28f;
                var data=lamp.GetUniversalAdditionalLightData();
                data.usePipelineSettings=false;
                data.customShadowLayers=true;
                data.shadowRenderingLayers=HullFinish.Default|HullFinish.Lamplit|HullFinish.Sunlit;
                data.additionalLightsShadowResolutionTier=UniversalAdditionalLightData.AdditionalLightsShadowResolutionTierMedium;
                var scatter=new GameObject("Cargo liner bounce").transform;
                scatter.SetParent(go,false);
                // Over the hoop of a vehicle parked in the lane, which would glare beside it.
                scatter.position=new(0,1.95f,center.z);
                var glow=lamps[2*i+1]=scatter.gameObject.AddComponent<Light>();
                glow.type=LightType.Point;
                glow.range=3.47f;
                glow.color=new Color(.92f,.97f,1);
                glow.intensity=2.1f;
            }
        }

        internal void Lighting(Expedition game)
        {
            bool cabin=game.systems.IsOn("Cabin");
            bool deck=game.systems.IsOn("Deck");
            if(kit.Cabin!=cabin || kit.Deck!=deck) kit.Switch(cabin,deck);
            foreach(var lamp in lamps) if(lamp.enabled!=cabin) lamp.enabled=cabin;
        }

        internal Transform Pallet(Transform parent,int index)
        {
            var root=kit.Loader.Instance(parent);
            var center=FreightRack.Center(index,true);
            root.localPosition=center;
            root.localRotation=Quaternion.Euler(0,Sign(center.x)*90,0);
            if(solid)
            {
                // The front control surface and the receiver accept the same
                // action. Leave the space above the footplates unobstructed.
                void Contact(Vector3 p,Vector3 size)
                {
                    var shape=root.gameObject.AddComponent<BoxCollider>();
                    shape.center=p;
                    shape.size=size;
                }
                Contact(new(0,-.372f,0),new(1.23f,.376f,1.10f));
                Contact(new(0,-.130f,0),new(.61f,.112f,.281f));
                Contact(new(0,-.080f,.17f),new(.51f,.22f,.075f));
            }
            return root;
        }

        internal Transform Dog(Transform parent) => kit.Dog.Instance(parent);

        internal Panel Mark(Transform parent,int index,Font font,Material ink)
        {
            var bay=FreightRack.Center(index,true);
            var label=new GameObject("Bay marking").transform;
            label.SetParent(parent,false);
            label.localPosition=new(Sign(bay.x)*2.132f,1.38f,bay.z);
            label.localRotation=Quaternion.Euler(0,90*Sign(bay.x),0);
            return new Panel(label,font,ink);
        }

        internal static void Release()
        {
            kit?.Dispose();
            kit=null;
        }

        // A single cache for local and networked ships. Pressings are authored
        // in millimetres, including the movable leaves and pallet carriages.
        sealed class Kit
        {
            public readonly Stamp Hold,Bay,Loader,Dog,Guideway,Leaf;
            readonly Material[] finishes;
            readonly Material door;
            public bool Cabin {get;private set;}
            public bool Deck {get;private set;}
            public Kit()
            {
                // Lens colours belong to the circuits. Keep them on the stock shader.
                Material Lamp(string label,uint rgb,float gloss)
                {
                    var m=new Material(Shader.Find("Universal Render Pipeline/Lit")){name=label};
                    m.SetColor("_BaseColor",HullFinish.Rgb(rgb).gamma);
                    m.SetFloat("_Smoothness",gloss);
                    m.EnableKeyword("_EMISSION");
                    return m;
                }
                Material Surface(string label,Kind kind,uint rgb,float roughness,float coat=0) =>
                    HullFinish.Create(label,kind,HullFinish.Place.Hold,HullFinish.Rgb(rgb),HullFinish.Rgb(rgb),0,roughness,coat);
                finishes=new[]{
                    Surface("Ceramic liner",Kind.Paint,0xc9c2b2,.42f,.1f),
                    Surface("Petrol lacquer",Kind.Paint,0x31525a,.34f,.35f),
                    Surface("Manganese phosphate",Kind.Paint,0x53585c,.44f),
                    Surface("Milled guide",Kind.Metal,0xacb5b7,.34f),
                    Surface("Nitrile isolation",Kind.Rubber,0x252b30,.6f),
                    Surface("Restraint paint",Kind.Paint,0xe0822a,.36f,.2f),
                    Lamp("Cargo diffuser",0x858380,.32f),
                    Lamp("Deck marker",0x827c6e,.48f)
                };
                Switch(true,true);
                var c=new FreightCasting();
                Shell(c);
                Hold=new Stamp("Sounder pressure deck",c,finishes);
                Section(c);
                Bay=new Stamp("Hold span",c,finishes);
                Carrier(c);
                Loader=new Stamp("Pallet carriage",c,finishes);
                ClampHead(c);
                Dog=new Stamp("Locking dog",c,finishes);
                GuidewayCasting(c);
                Guideway=new Stamp("Sounder cargo gate",c,finishes);
                LeafCasting(c);
                // Both faces of this door are handled with work gloves on.
                door=Surface("Worn door enamel",Kind.Paint,0xb9b2a2,.56f);
                door.SetFloat("_Oil",.35f);
                var leaf=(Material[])finishes.Clone();
                leaf[Liner]=door;
                Leaf=new Stamp("Pressure leaf",c,leaf);
            }

            public void Switch(bool cabin,bool deck)
            {
                Cabin=cabin;
                Deck=deck;
                finishes[Lens].SetColor("_EmissionColor",cabin?new Color(2.9f,2.35f,1.8f):Color.black);
                finishes[Guide].SetColor("_EmissionColor",deck?new Color(1.58f,.61f,.13f):Color.black);
            }

            public void Dispose()
            {
                Hold.Dispose();
                Bay.Dispose();
                Loader.Dispose();
                Dog.Dispose();
                Guideway.Dispose();
                Leaf.Dispose();
                foreach(var m in finishes) Object.Destroy(m);
                Object.Destroy(door);
            }
        }

        static void Shell(FreightCasting c)
        {
            const float z=Mid*1000,l=Length*1000;
            c.Body(Grip,new(0,-37,z),4430,l,98,28,5,Up);
            c.Body(Frame,new(0,2680,z),4410,l,60,19,5,Up);
            for(int s=-1;s<=1;s+=2)
            {
                // Set the lashing tracks flush with the tread. Both pallet
                // skids are pinned to rails on 800 mm centres.
                c.Body(Track,new(s*809,14,z),26,l,11,8,2,Up);
                c.Body(Orange,new(s*780,14,z),15,l,10,6,2,Up);
                foreach(int x in new[]{1100,1900})
                {
                    c.Body(Track,new(s*x,12,z),94,l,14,11,2,Up);
                    c.Body(Grip,new(s*x,17,z),53,l,6,7,1,Up);
                }
                c.Body(Frame,new(s*2220,1325,z),l,2650,80,26,6,Side);
                c.Body(Petrol,new(s*2045,2515,z),530,72,l,13,5,Quaternion.Euler(0,0,-45*s));
                c.Body(Track,new(s*1650,2604,z),100,102,l,23,6);
                c.Body(Grip,new(s*1650,2555,z),54,17,l,7,2);
                for(int n=0;n<2;n++)
                {
                    float x=s*(1323+102*n);
                    c.Body(n==1?Track:Orange,new(x,2550,z),63,63,l,31.5f,4);
                    foreach(float at in Frames)
                        c.Body(Grip,new(x,2550,at*1000),81,81,183,40.5f,6);
                }

                for(int i=0;i<Frames.Length-1;i++)
                {
                    float start=Frames[i],end=Frames[i+1];
                    if(s>0) start=Min(start,-12.69f);
                    if(start-end<.5f) continue;
                    float run=(start-end)*1000-130,mid=(start+end)*500;
                    // Continuous canted shoulder with seam covers. The first
                    // starboard bay is left flat for the reactor pressure skid.
                    c.Body(Grip,new(s*2168,1169,mid),run,2216,28,65,8,Side);
                    c.Body(Liner,new(s*2152,1550,mid),run-40,1365,36,86,9,Side);
                    c.Body(Petrol,new(s*2150,452,mid),run-40,757,40,46,8,Side);
                    c.Body(Track,new(s*2110,846,mid),run,47,39,17,7,Side);
                    c.Body(Frame,new(s*2144,846,mid),run,72,42,19,7,Side);
                    c.Body(Petrol,new(s*2125,2021,mid),run-73,258,38,54,7,Side);
                    for(int j=0;j<5;j++)
                        c.Body(Grip,new(s*2105,1956+31*j,mid),run-215,16,11,7,3,Side);
                    c.Body(Frame,new(s*2125,114,mid),run,185,81,22,6,Side);
                    c.Body(Guide,new(s*2084,143,mid),run*.62f,19,10,8,2,Side);
                    // Pressure panel presses against a pair of longitudinal
                    // channels where tie rods secure the front and rear edges.
                    for(int e=-1;e<=1;e+=2)
                    {
                        float edge=mid+e*(run*.5f-114);
                        c.Body(Frame,new(s*2134,1355,edge),64,800,16,27,5,Side);
                        for(int k=-1;k<=1;k+=2)
                            c.Body(Track,new(s*2124,1355+k*359,edge),25,25,11,12.5f,3,Side);
                    }
                    c.Body(Petrol,new(s*2130,1768,mid),run-387,18,13,8,4,Side);
                }
            }
            for(int i=0;i<3;i++)
            {
                var bay=FreightRack.Center(i,true);
                float s=Sign(bay.x),at=bay.z*1000;
                for(int e=-1;e<=1;e+=2)
                {
                    // Tie-down sockets flanking each painted bay number.
                    float center=at+e*378;
                    c.Body(Frame,new(s*2124,1380,center),272,86,38,27,7,Side);
                    c.Body(Grip,new(s*2103,1380,center),236,56,14,18,5,Side);
                    for(int j=-1;j<=1;j++)
                    {
                        float socket=center+j*79;
                        c.Body(Track,new(s*2096,1380,socket),54,42,18,19,4,Side);
                        c.Body(Grip,new(s*2088,1380,socket),40,28,8,12,2,Side);
                    }
                    c.Body(Orange,new(s*2128,1380,at+e*206),18,268,17,8,2,Side);
                }
            }
            for(int i=0;i<Frames.Length;i++)
            {
                float at=Frames[i]*1000;
                c.Body(Frame,new(0,2595,at),3640,110,144,22,6);
                c.Body(Grip,new(0,2543,at),3000,21,82,8,3);
                for(int s=-1;s<=1;s+=2)
                {
                    var q=Quaternion.Euler(0,0,-45*s);
                    c.Body(Frame,new(s*1973,2438,at),554,129,144,21,6,q);
                    c.Body(Track,new(s*1931,2396,at),416,17,82,8,3,q);
                    if(Reactor(s,at/1000)) continue;
                    c.Body(Frame,new(s*2120,1158,at),120,2300,144,17,6);
                    c.Body(Grip,new(s*2060,1162,at),90,1982,18,25,4,Side);
                    c.Body(Track,new(s*2051,1162,at),44,1734,15,16,5,Side);
                    for(int e=-1;e<=1;e+=2)
                    {
                        c.Body(Petrol,new(s*2089,1162+e*935,at),162,265,148,18,5,Side);
                        c.Body(Orange,new(s*2016,1162+e*935,at),97,26,8,7,2,Side);
                    }
                }
            }
        }

        static void Section(FreightCasting c)
        {
            // One replaceable nonskid deck plate per half span with recessed
            // handholds and bilge drains running into the longitudinal channels.
            for(int s=-1;s<=1;s+=2)
            {
                c.Body(Frame,new(0,11,s*575),1530,1137,17,57,4,Up);
                c.Body(Petrol,new(0,16,s*575),1360,959,8,49,3,Up);
                for(int e=-1;e<=1;e+=2)
                {
                    c.Body(Grip,new(e*699,19,s*575),36,222,6,16,2,Up);
                    c.Body(Track,new(e*699,21,s*575),15,135,5,6,1,Up);
                    c.Body(Frame,new(e*1499,10,s*575),687,1137,18,42,5,Up);
                    c.Body(Frame,new(e*947,10,s*575),192,1137,18,24,4,Up);
                }
                for(int j=-4;j<=4;j++)
                    c.Body(Grip,new(0,19.5f,s*575+j*91),1044,12,3,5,1,Up);
                for(int n=-3;n<=3;n++)
                {
                    float z=n*328;
                    c.Body(Guide,new(844*s,18,z),15,155,6,7,2,Up);
                    foreach(int x in new[]{1100,1900})
                    {
                        c.Body(Grip,new(x*s,17,z),79,135,7,28,2,Up);
                        c.Body(Track,new(x*s,19,z),59,99,6,24,2,Up);
                        c.Body(Grip,new(x*s,21,z),38,80,5,18,1,Up);
                        c.Body(Track,new(x*s,23,z),46,14,5,5,1,Up);
                    }
                }

                // Shoulders carry paired longitudinal hand rails and insulated
                // service pipes. Collars bridge the rails to each light tray.
                c.Body(Liner,new(s*997,2630,0),1195,1967,51,83,10,Up);
                c.Body(Petrol,new(s*998,2606,0),1041,1755,19,52,6,Up);
                c.Body(Grip,new(s*947,2591,0),621,1588,19,53,4,Up);
                c.Body(Liner,new(s*947,2584,0),576,1521,26,41,4,Up);
                for(int i=0;i<2;i++)
                {
                    float x=s*(1323+102*i);
                    for(int k=-1;k<=1;k+=2)
                        c.Body(Frame,new(x,2575,808*k),90,135,63,37,8);
                }
            }
            c.Body(Grip,new(0,2595,0),734,1921,109,88,14,Up);
            c.Body(Frame,new(0,2558,0),675,1844,75,75,11,Up);
            c.Body(Track,new(0,2525,0),524,1504,35,57,7,Up);
            c.Body(Grip,new(0,2510,0),454,1427,20,43,5,Up);
            for(int s=-1;s<=1;s+=2)
            {
                c.Body(Lens,new(s*101,2498,0),158,1371,14,28,4,Up);
                for(int i=-2;i<=2;i++)
                    c.Body(Grip,new(s*288,2517,i*290),31,210,14,15,3,Up);
            }
        }

        static void Carrier(FreightCasting c)
        {
            // Two through skids lock into the floor tracks. An isolated top
            // platen carries the sample case above the suspension bellows.
            for(int s=-1;s<=1;s+=2)
            {
                c.Body(Frame,new(0,-515,400*s),1220,85,158,22,8);
                c.Body(Petrol,new(0,-431,400*s),1128,102,175,26,9);
                for(int e=-1;e<=1;e+=2)
                {
                    c.Body(Track,new(512*e,-523,400*s),160,180,74,33,9,Up);
                    var foot=new Vector3(357*s,-392,247*e);
                    c.Body(Frame,foot+Vector3.down*25,235,235,116,54,9,Up);
                    for(int k=0;k<4;k++)
                        c.Body(Grip,foot+Vector3.up*(39+16*k),177,177,16,66,6,Up);
                    c.Body(Track,foot+Vector3.up*98,210,210,20,54,7,Up);
                }
                c.Body(Frame,new(361*s,-462,0),221,881,68,39,9,Up);
                c.Body(Grip,new(0,-426,482*s),757,69,23,24,4);
                c.Body(Track,new(0,-425,495*s),568,25,15,11,4);
            }
            c.Body(Petrol,new(0,-250,0),1220,81,797,35,14);
            c.Body(Frame,new(0,-212,0),941,58,573,19,6);
            c.Body(Track,new(0,-181,-168),895,68,18,11,4,Up);
            c.Body(Grip,new(0,-175,-168),820,22,10,7,2,Up);
            for(int s=-1;s<=1;s+=2)
            {
                c.Body(Grip,new(s*158,-186,0),97,230,12,21,3,Up);
                // Leave clear travel behind the jaws and ahead of the backstops.
                c.Body(Track,new(s*268,-159,0),68,236,82,23,6,Up);
                c.Body(Orange,new(s*268,-116,0),42,188,10,14,3,Up);
                c.Body(Petrol,new(s*184,-100,176),133,251,79,39,8);
                c.Body(Grip,new(s*190,-85,137),69,167,15,19,4);
                c.Body(Frame,new(s*553,-303,0),102,274,669,32,10);
                c.Body(Liner,new(s*553,-167,0),97,188,25,29,6,Up);
                for(int j=-2;j<=2;j++)
                    c.Body(Grip,new(s*553,-153,29*j),52,10,7,4,2,Up);
                c.Body(Track,new(s*416,-281,-438),90,112,153,20,6,Tilt);
                c.Body(Orange,new(s*416,-225,-488),65,91,9,16,4,Tilt);
            }

            c.Body(Frame,Face*1000+Tilt*Vector3.forward*58,751,158,101,37,9,Tilt);
            c.Body(Track,Face*1000+Tilt*Vector3.forward*5,695,135,25,26,5,Tilt);
            c.Body(Grip,Face*1000,654,104,24,18,5,Tilt);
        }

        static void ClampHead(FreightCasting c)
        {
            c.Body(Track,new(0,-166,-169),111,27,76,12,5);
            c.Body(Petrol,new(0,-130,-169),82,82,65,18,6);
            c.Body(Grip,new(0,-100,-137),28,97,15,12,4);
            c.Body(Orange,new(0,-93,-167),57,105,50,18,7);
            c.Body(Track,new(0,-117,-197),33,33,16,16.5f,3);
            c.Body(Grip,new(0,-117,-205),15,15,4,7.5f,1);
            for(int i=0;i<4;i++)
                c.Body(Petrol,new(0,-56-11*i,-192),34,5,3,2,1);
        }
    }
}
