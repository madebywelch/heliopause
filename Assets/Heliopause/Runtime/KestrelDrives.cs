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
        readonly bool sounder;
        Mesh ports;

        public KestrelDrives(KestrelModel model,Transform parent)
        {
            this.parent=parent;
            sounder=model.IsSounder;
            foreach(var part in model.Parts)
            {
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
            foreach(Circuit circuit in System.Enum.GetValues(typeof(Circuit)))
            {
                drives.Mount(circuit,-1);
                drives.Mount(circuit,1);
            }
            drives.Finish();
            return drives;
        }

        // The ship in use has its ports on the engine wash, any other on its model.
        internal static MeshRenderer Ports(Expedition game,KestrelModel model) =>
            (model==game.Model ? game.weather.exhaust.transform : model.transform).Find("Ceramic control ports").GetComponent<MeshRenderer>();

        // The freighter carries the cutter's engine pair in the middle of its
        // cargo shoulder. This is how far outboard and up the starboard pair
        // moves. SEAT in Tools/Blender/Sounder/shipcut.py moves the model, and
        // the ship check measures one against the other.
        internal static Vector3 Seat(bool sounder) => sounder ? new(1.2f,.2f,0) : default;

        // Main exits from port to starboard, then the fore and aft lift jets.
        // Exhaust, dust, sound, smoke, soot and contacts all start from here.
        public static Vector3 Outlet(int i,bool sounder)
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

        public static void Volume(Renderer flame,Vector3 axis,float radius,bool control)
        {
            float scale=radius/.46f, reach=control?1.65f:1;
            flame.transform.localPosition=axis*(4.7f*scale*reach);
            flame.transform.localRotation=Quaternion.FromToRotation(Vector3.back,axis);
            flame.transform.localScale=new Vector3(2.6f,2.6f,10*reach)*scale;
            flame.enabled=false;
        }

        internal static (Vector3 point,Vector3 normal,Vector3 mouth,Vector3 axis,float radius)
            Socket(Circuit circuit,float side,bool sounder)
        {
            (Vector3 point,Vector3 normal,Vector3 axis,float radius) socket=circuit switch
            {
                Circuit.LateralFore => (new(3.3134f,-.077f,8.76f),new(.937f,-.28f,.209f),Vector3.right,.084f),
                Circuit.LateralAft => (new(5.64f,1.19f,-9.1f),new(.708f,.705f,.051f),Vector3.right,.084f),
                Circuit.RollUp => (new(1.5f,-.8906f,9.74f),new(.137f,-.981f,.139f),Vector3.down,.098f),
                Circuit.RollDown => (new(1.5f,2.7205f,9.74f),new(.128f,.983f,.136f),Vector3.up,.098f),
                Circuit.Trim => (new(5f,.7345f,-9.41f),new(.423f,-.906f,-.024f),Vector3.down,.098f),
                Circuit.Dorsal => (new(5f,1.576f,-9.41f),new(-.232f,.97f,-.078f),Vector3.up,.098f),
                Circuit.Reverse => (new(0.79f,2.3859f,11.69f),new(.046f,.981f,.190f),new(0,.68f,.733f),.109f),
                Circuit.Brake => (new(0.79f,-.5865f,11.69f),new(.096f,-.964f,.25f),new(0,-.68f,.733f),.109f),
                _ => throw new System.ArgumentOutOfRangeException(nameof(circuit))
            };
            var (point,normal,axis,radius)=socket;
            // Surveyed on the freight cladding. Keep the original horizontal
            // moment arms and thrust axes for the shared control mixer.
            if(sounder)
            {
                (point,normal)=circuit switch
                {
                    Circuit.LateralFore => (new Vector3(3.4398f,-.22f,8.76f),new Vector3(.890f,-.443f,.109f)),
                    Circuit.LateralAft => (new Vector3(7.035f,.68f,-9.1f),Vector3.right),
                    Circuit.RollUp => (new Vector3(1.5f,-1.1420f,9.74f),new Vector3(.056f,-.993f,-.106f)),
                    Circuit.RollDown => (new Vector3(1.5f,4.1149f,9.74f),new Vector3(.032f,.992f,.120f)),
                    Circuit.Trim => (new Vector3(5,-.3443f,-9.41f),new Vector3(-.017f,-.999f,-.039f)),
                    Circuit.Dorsal => (new Vector3(5,3.9305f,-9.41f),new Vector3(-.033f,.999f,-.018f)),
                    Circuit.Reverse => (new Vector3(.79f,3.7618f,11.69f),new Vector3(.022f,.980f,.20f)),
                    Circuit.Brake => (new Vector3(.79f,-1.1713f,11.69f),new Vector3(.011f,-1,.014f)),
                    _ => throw new System.ArgumentOutOfRangeException(nameof(circuit))
                };
            }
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

        public (Vector3 mouth,Vector3 axis,float radius) Mount(Circuit circuit,float side)
        {
            var (point,normal,mouth,axis,radius)=Socket(circuit,side,sounder);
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
