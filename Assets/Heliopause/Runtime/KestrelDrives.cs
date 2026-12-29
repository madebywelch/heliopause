using System.Collections.Generic;
using UnityEngine;
using static Heliopause.DriveLayout;

namespace Heliopause
{
    // Ship-space measurements of the fixed bells, lift grilles and mounting
    // planes on the Kestrel loft. The thrust vector is independent of the
    // fairing normal so the jet leaves a bevelled seat, clear of the skin.
    sealed class KestrelDrives
    {
        readonly List<(Renderer lens,int bank)> throats=new();
        readonly MaterialPropertyBlock emission=new();
        readonly Material[] finish=new Material[3];
        readonly List<Vector3> vertices=new();
        readonly List<int>[] faces={new(),new(),new()};
        readonly Transform parent;
        readonly ShipType ship;
        Mesh ports;

        public KestrelDrives(KestrelModel model,Transform parent)
        {
            this.parent=parent;
            ship=model.Type;
            foreach(var part in model.Parts)
            {
                if(ship.Plan!=null)
                {
                    // Every nozzle of this hull is modelled. Only its throats glow.
                    if(part.Material is "Dray  /  Drive  /  Carbon throat" or "Dray  /  Drive  /  Heat bluing")
                        throats.Add((part.Renderer,part.Parent.StartsWith("Lift",System.StringComparison.Ordinal) ? part.Bounds.center.z>0 ? 1 : 2 : 0));
                    // Heron's intakes and exhausts share one carbon finish.
                    if(part.Material=="Heron  /  Drive  /  Carbon throat" && part.Parent.StartsWith("Bell ",System.StringComparison.Ordinal))
                        throats.Add((part.Renderer,part.Bounds.center.z>0 ? 1 : 2));
                    continue;
                }
                if(!part.Material.StartsWith("Kestrel  /  Drive  /  ",System.StringComparison.Ordinal)) continue;
                switch(part.Material.Substring("Kestrel  /  Drive  /  ".Length))
                {
                    case "Satin titanium": finish[0]=part.Renderer.sharedMaterial; break;
                    case "Carbon composite": finish[1]=part.Renderer.sharedMaterial; break;
                    case "Thermal oxide": finish[2]=part.Renderer.sharedMaterial; break;
                    case "Carbon throat" when part.Name.Contains("Twin fixed"):
                        // The intake and cooling duct share this carbon liner.
                        // Keep them dark while the injector ring radiates.
                        break;
                    case "Carbon throat":
                    case "Heat bluing":
                        throats.Add((part.Renderer,part.Name.Contains("Twin fixed") ? 0 : part.Bounds.center.z>0 ? 1 : 2));
                        break;
                }
            }
        }

        // A LAN peer or the title may show the other silhouette.
        internal static KestrelDrives BuildPorts(KestrelModel model,Transform parent)
        {
            var drives=new KestrelDrives(model,parent);
            if(drives.ship.Plan!=null) return drives;
            foreach(Circuit circuit in System.Enum.GetValues(typeof(Circuit)))
            {
                drives.Mount(circuit,-1);
                drives.Mount(circuit,1);
            }
            drives.Finish();
            return drives;
        }

        // The ship in use has its ports on the engine wash, any other on its model.
        // Null for a hull that has them in its own mesh.
        internal static MeshRenderer Ports(Expedition game,KestrelModel model)
        {
            var mount=(model==game.Model ? game.weather.exhaust.transform : model.transform).Find("Ceramic control ports");
            return mount ? mount.GetComponent<MeshRenderer>() : null;
        }

        // The freighter carries the cutter's engine pair in the middle of its
        // cargo shoulder. This is how far outboard and up the starboard pair
        // moves. SEAT in Tools/Blender/Sounder/shipcut.py moves the model, and
        // the ship check measures one against the other.
        internal static Vector3 Seat(bool sounder) => sounder ? new(1.2f,.2f,0) : default;

        // Main exits from port to starboard, then the fore and aft lift jets.
        // Exhaust, dust, sound, smoke, soot and contacts all start from here.
        static Vector3 Outlet(int i,bool sounder)
        {
            if(i<4)
            {
                var exit=new Vector3(i is 0 or 3 ? 4.165f : 3.155f,1.45f,-13.47f)+Seat(sounder);
                if(i<2) exit.x=-exit.x;
                return exit;
            }
            float side=i%2==0 ? -1 : 1;
            return i<6 ? new Vector3(2*side,-1.012f,5.2f) : new Vector3(2.2f*side,-.832f,-7.1f);
        }

        // A main or lift outlet. Reach is the length of its flame against that of
        // a Kestrel bell of the same bore.
        internal readonly struct Bore
        {
            internal readonly Vector3 Point;
            internal readonly float Radius, Reach;
            internal readonly string Body;
            internal Bore(Vector3 point,float radius,float reach=1,string body=null)
            {
                Point=point;
                Radius=radius;
                Reach=reach;
                Body=body;
            }
        }

        internal static readonly Bore[] CutterOutlets=Bells(false), FreightOutlets=Bells(true);
        static Bore[] Bells(bool sounder)
        {
            var result=new Bore[8];
            for(int i=0;i<8;i++) result[i]=new(Outlet(i,sounder),i<4?.415f:.465f);
            return result;
        }

        // Two bells of 2.7 m. Their flames would be as long as the ship.
        internal static readonly Bore[] HaulerOutlets={
            new(new(-4.72f,3.77f,-16.7f),1.34f,.42f,"Bell port"),default,default,new(new(4.72f,3.77f,-16.7f),1.34f,.42f,"Bell starboard"),
            new(new(-3.32f,2.17f,8.2f),.639f,.8f,"Lift nozzle Fore port"),new(new(3.32f,2.17f,8.2f),.639f,.8f,"Lift nozzle Fore starboard"),
            new(new(-4.72f,1.45f,-7.15f),.62f,.8f,"Lift nozzle Aft port"),new(new(4.72f,1.45f,-7.15f),.62f,.8f,"Lift nozzle Aft starboard")
        };

        internal static readonly Bore[] DrillerOutlets={
            new(new(-4.45f,2.38f,-10.36f),.75f,.6f,"Bell port"),default,default,new(new(4.45f,2.38f,-10.36f),.75f,.6f,"Bell starboard"),
            new(new(-3.35f,.36f,7.4f),.36f,.8f,"Lift Fore port"),new(new(3.35f,.36f,7.4f),.36f,.8f,"Lift Fore starboard"),
            new(new(-4.45f,.94f,-5.05f),.44f,.8f,"Lift Aft port"),new(new(4.45f,.94f,-5.05f),.44f,.8f,"Lift Aft starboard")
        };

        // Four engines turn from lift to cruise. No fixed bell. The first
        // position still locates the port engine for smoke after a failure.
        internal static readonly Bore[] BuilderOutlets={
            new(new(-6.8886f,4.1796f,-9),0),default,default,default,
            new(new(-6.8886f,4.1796f,4.8f),.60f,.8f,"Bell 1"),new(new(6.8886f,4.1796f,4.8f),.60f,.8f,"Bell 2"),
            new(new(-6.8886f,4.1796f,-9),.60f,.8f,"Bell 3"),new(new(6.8886f,4.1796f,-9),.60f,.8f,"Bell 4")
        };

        // One bell in the stern, and four engines that turn. Their mouths are given as they
        // blow straight down.
        internal static readonly Bore[] VanOutlets={
            new(new(0,1.02f,-4.93f),.44f,.75f),default,default,default,
            new(new(-1.77f,-.50f,2.52f),.27f,.62f,"Engine fore port"),new(new(1.77f,-.50f,2.52f),.27f,.62f,"Engine fore starboard"),
            new(new(-1.77f,-.50f,-3.03f),.27f,.62f,"Engine aft port"),new(new(1.77f,-.50f,-3.03f),.27f,.62f,"Engine aft starboard")
        };

        // In her skin, before and behind the engines. The drawing has none.
        internal static readonly Port[] VanPorts={
            Jet(1.62f,.85f,3.3f,Vector3.right,.04f), Jet(1.60f,.85f,-3.95f,Vector3.right,.04f),
            Jet(1.4f,-.26f,1.6f,Vector3.down,.045f), Jet(1.4f,2.24f,1.6f,Vector3.up,.045f),
            Jet(1.25f,.16f,-3.95f,Vector3.down,.045f), Jet(1.2f,2.02f,-3.95f,Vector3.up,.045f),
            Jet(1.10f,.12f,3.98f,Vector3.forward,.032f), Jet(.95f,-.12f,3.95f,Vector3.forward,.032f)
        };

        public static void Volume(Renderer flame,Vector3 axis,float radius,bool control) => Volume(flame,axis,radius,control?1.65f:1);

        internal static void Volume(Renderer flame,Vector3 axis,float radius,float reach)
        {
            float scale=radius/.46f;
            flame.transform.localPosition=axis*(4.7f*scale*reach);
            flame.transform.localRotation=Quaternion.FromToRotation(Vector3.back,axis);
            flame.transform.localScale=new Vector3(2.6f,2.6f,10*reach)*scale;
            flame.enabled=false;
        }

        // The starboard jet of a circuit. Point and normal belong to the skin.
        internal readonly struct Port
        {
            internal readonly Vector3 Point,Normal,Axis;
            internal readonly float Radius;
            internal Port(Vector3 point,Vector3 normal,Vector3 axis,float radius)
            {
                Point=point;
                Normal=normal;
                Axis=axis;
                Radius=radius;
            }
        }

        // In the order of DriveLayout.Circuit.
        internal static readonly Port[] CutterPorts={
            new(new(3.3134f,-.077f,8.76f),new(.937f,-.28f,.209f),Vector3.right,.084f),
            new(new(5.64f,1.19f,-9.1f),new(.708f,.705f,.051f),Vector3.right,.084f),
            new(new(1.5f,-.8906f,9.74f),new(.137f,-.981f,.139f),Vector3.down,.098f),
            new(new(1.5f,2.7205f,9.74f),new(.128f,.983f,.136f),Vector3.up,.098f),
            new(new(5f,.7345f,-9.41f),new(.423f,-.906f,-.024f),Vector3.down,.098f),
            new(new(5f,1.576f,-9.41f),new(-.232f,.97f,-.078f),Vector3.up,.098f),
            new(new(.79f,2.3859f,11.69f),new(.046f,.981f,.190f),new(0,.68f,.733f),.109f),
            new(new(.79f,-.5865f,11.69f),new(.096f,-.964f,.25f),new(0,-.68f,.733f),.109f)
        };

        // Surveyed on the freight cladding. Keep the original horizontal
        // moment arms and thrust axes for the shared control mixer.
        internal static readonly Port[] FreightPorts={
            new(new(3.4398f,-.22f,8.76f),new(.890f,-.443f,.109f),Vector3.right,.084f),
            new(new(7.035f,.68f,-9.1f),Vector3.right,Vector3.right,.084f),
            new(new(1.5f,-1.1420f,9.74f),new(.056f,-.993f,-.106f),Vector3.down,.098f),
            new(new(1.5f,4.1149f,9.74f),new(.032f,.992f,.120f),Vector3.up,.098f),
            new(new(5,-.3443f,-9.41f),new(-.017f,-.999f,-.039f),Vector3.down,.098f),
            new(new(5,3.9305f,-9.41f),new(-.033f,.999f,-.018f),Vector3.up,.098f),
            new(new(.79f,3.7618f,11.69f),new(.022f,.980f,.20f),new(0,.68f,.733f),.109f),
            new(new(.79f,-1.1713f,11.69f),new(.011f,-1,.014f),new(0,-.68f,.733f),.109f)
        };

        // Modelled jets blow along their own axis. No mounting plane is needed.
        static Port Jet(float x,float y,float z,Vector3 axis,float radius) => new(new(x,y,z),axis,axis,radius);
        internal static readonly Port[] HaulerPorts={
            Jet(5.74f,4.65f,8.02f,Vector3.right,.07f), Jet(6.46f,4.61f,-12.25f,Vector3.right,.07f),
            Jet(4.22f,3.25f,8.86f,Vector3.down,.08f), Jet(5.5f,4.81f,8.02f,Vector3.up,.08f),
            Jet(6.42f,3.03f,-12.25f,Vector3.down,.08f), Jet(6.26f,4.78f,-12.25f,Vector3.up,.08f),
            Jet(5.5f,4.65f,8.24f,Vector3.forward,.085f), Jet(4.22f,3.47f,9.02f,Vector3.forward,.085f)
        };

        // On the beams of her fore legs and on the engine pods. The drawing has none.
        internal static readonly Port[] DrillerPorts={
            Jet(5.12f,1.45f,7.25f,Vector3.right,.07f), Jet(5.36f,2.4f,-7.5f,Vector3.right,.07f),
            Jet(4.1f,.78f,7.25f,Vector3.down,.08f), Jet(4.1f,2.13f,7.25f,Vector3.up,.08f),
            Jet(4.45f,1.5f,-7.5f,Vector3.down,.08f), Jet(4.45f,3.3f,-7.5f,Vector3.up,.08f),
            Jet(4.1f,1.75f,7.64f,Vector3.forward,.085f), Jet(4.1f,1.15f,7.64f,Vector3.forward,.085f)
        };

        // Two small jets atop each leg, canted up away from the cargo.
        // No vertical ports. The two pairs of end jets face opposite ways.
        internal static readonly Port[] BuilderPorts={
            Jet(5.29f,7.06f,4.8f,new(.995f,.0995f,0),.055f),Jet(5.29f,7.06f,-9,new(.995f,.0995f,0),.055f),
            default,default,default,default,
            Jet(5.05f,7.06f,5.04f,new(0,.0995f,.995f),.055f),Jet(5.05f,7.06f,-9.24f,new(0,.0995f,-.995f),.055f)
        };

        internal static (Vector3 point,Vector3 normal,Vector3 mouth,Vector3 axis,float radius)
            Socket(Circuit circuit,float side,ShipType ship)
        {
            var port=ship.Ports[(int)circuit];
            var (point,normal,axis,radius)=(port.Point,port.Normal,port.Axis,port.Radius);
            point.x*=side;
            normal.x*=side;
            normal.Normalize();
            axis.x*=side;
            axis.Normalize();
            // The lip is concentric about the actual jet, the flange conforms
            // to its mounting plane. Allow for the low side of a canted port.
            float tilt=Vector3.Cross(normal,axis).magnitude;
            Vector3 mouth=point+radius*(.48f+1.25f*tilt)*normal;
            return (point,normal,mouth,axis,radius);
        }

        // Where a circuit blows, with its nozzle built unless the hull has one.
        public (Vector3 mouth,Vector3 axis,float radius) Seat(Circuit circuit,float side)
        {
            if(ship.Plan==null) return Mount(circuit,side);
            var jet=Socket(circuit,side,ship);
            return (jet.point,jet.axis,jet.radius);
        }

        public (Vector3 mouth,Vector3 axis,float radius) Mount(Circuit circuit,float side)
        {
            var (point,normal,mouth,axis,radius)=Socket(circuit,side,ship);
            Vector3 across=Vector3.Cross(normal,axis).normalized;
            if(across.sqrMagnitude<.5f) across=Vector3.up;
            const int count=40;
            int start=vertices.Count;
            void Ring(Vector3 origin,Vector3 direction,float scale,int material)
            {
                var up=Vector3.Cross(direction,across);
                int first=vertices.Count;
                for(int i=0;i<count;i++)
                {
                    float a=i*2*Mathf.PI/count;
                    vertices.Add(origin+radius*scale*(across*Mathf.Cos(a)+up*Mathf.Sin(a)));
                    if(first==start) continue;
                    int u=first+i,v=first+(i+1)%count;
                    var triangles=faces[material];
                    triangles.Add(u-count); triangles.Add(v-count); triangles.Add(u);
                    triangles.Add(v-count); triangles.Add(v); triangles.Add(u);
                }
            }
            Ring(point-normal*.046f,normal,1.54f,1);
            Ring(point+normal*.010f,normal,1.54f,1);
            Ring(point+normal*.016f,normal,1.48f,0);
            Ring(point+normal*.016f,normal,1.37f,0);
            Ring(point+normal*.014f,normal,1.35f,1);
            Ring(mouth-axis*.011f,axis,1.16f,2);
            Ring(mouth-axis*.003f,axis,1.14f,0);
            Ring(mouth,axis,1.10f,0);
            Ring(mouth,axis,.98f,0);
            Ring(mouth-axis*.006f,axis,.94f,2);
            Ring(mouth-axis*.026f,axis,.77f,1);
            Ring(mouth-axis*.027f,axis,.64f,2);
            Ring(mouth-axis*.033f,axis,.62f,1);
            int end=vertices.Count-count;
            for(int j=1;j<count-1;j++)
            {
                faces[1].Add(end); faces[1].Add(end+j); faces[1].Add(end+j+1);
            }
            return (mouth,axis,radius);
        }

        public void Finish()
        {
            ports=new Mesh { name="Ceramic control ports" };
            ports.SetVertices(vertices);
            ports.subMeshCount=faces.Length;
            for(int i=0;i<faces.Length;i++) ports.SetTriangles(faces[i],i);
            ports.RecalculateNormals();
            var go=new GameObject(ports.name);
            go.transform.SetParent(parent,false);
            go.AddComponent<MeshFilter>().sharedMesh=ports;
            go.AddComponent<MeshRenderer>().sharedMaterials=finish;
            Heat(0,0,0);
        }

        public void Heat(float main,float fore,float aft)
        {
            foreach(var (lens,bank) in throats)
            {
                if(!lens) continue;
                float drive=bank==0 ? main : bank==1 ? fore : aft;
                var color=Color.Lerp(new Color(1,.27f,.07f),new Color(.21f,.61f,1),drive*1.72f);
                emission.SetColor("_EmissionColor",color*(5.4f*Mathf.Sqrt(drive)));
                lens.SetPropertyBlock(emission);
            }
        }

        public void Dispose()
        {
            if(ports) Object.Destroy(ports);
        }
    }
}
