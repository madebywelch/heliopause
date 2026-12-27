using System;
using System.IO;
using System.IO.Compression;
using UnityEngine;
using UnityEngine.Rendering;
using Object = UnityEngine.Object;

namespace Heliopause
{
    // Root is the contact plane found by the collision solver. The chassis
    // rides above it on TrikeSprings, and each wheel hangs from its own fork
    // or arm. The two rear motors share geometry but roll independently.
    internal sealed class TrikeModel : IDisposable
    {
        internal const float HalfBase=.795f, HalfTrack=.389f;
        internal const float Berth=-13.45f, Deck=.02f, ParkX=-.85f;
        internal const float Radius=.29f;
        // Drawn hard points, in metres. Tools/Blender/trike.py owns them.
        static readonly Vector3 Pivot=new(0,.285f,-.436f), Foot=new(.214f,.356f,-.846f), Eye=new(.214f,.575f,-.816f);
        const float SwingRise=Radius-.285f, SwingReach=HalfBase-.436f;
        const float ForkSeat=.524f+3.04f*.0052f, ForkCoil=.209f-6.08f*.0052f;
        const float ShockSeat=.042f+3.04f*.0048f, ShockCoil=.157f-6.08f*.0048f;
        readonly Mesh[] meshes=new Mesh[11];
        readonly Material head,tail;
        readonly Transform fork,foot,coils;
        readonly TrikeTyre front,left,right;
        readonly Corner port,starboard;
        readonly TrikeLines lines,brakes;
        readonly Light beam;
        readonly TrikeService service;
        bool markers,posed;
        int loaded;
        public Transform Root { get; }
        internal Transform Fork => fork;
        // Sprung frame. Anything bolted to the chassis belongs under it.
        internal Transform Body { get; }
        internal TrikeSprings Springs { get; } = new();
        internal TrikeRelief Relief { get; } = new();
        public Transform AirPort { get; }
        public Transform CargoMount { get; }
        internal bool CanService => InRange(Root.localPosition,Root.localRotation);

        internal static bool InRange(Vector3 position,Quaternion rotation) =>
            CargoTrike.InBay(position,rotation) && TrikeService.Reaches(position,rotation);

        internal void Service(bool connected) => service.Show(connected);

        internal BoxCollider Contact()
        {
            var chassis=Root.gameObject.AddComponent<BoxCollider>();
            chassis.center=new(0,.53f,0);
            chassis.size=new(1.01f,1.02f,2.12f);
            return chassis;
        }

        internal void Visible(bool visible)
        {
            if(Root && Root.gameObject.activeSelf!=visible) Root.gameObject.SetActive(visible);
            service.Visible(visible);
        }

        public TrikeModel(Transform parent)
        {
            var asset=Resources.Load<TextAsset>("Trike");
            if(!asset) throw new FileNotFoundException("Missing Resources/Trike.bytes. Run Tools/Blender/trike.py");
            try
            {
                using var packed=new MemoryStream(asset.bytes,false);
                using var gzip=new GZipStream(packed,CompressionMode.Decompress);
                using var input=new BinaryReader(gzip);
                if(input.ReadUInt32()!=0x334b5254) throw new InvalidDataException("Expected TRK3 cargo trike");
                head=Lens("Driving lights",new Color32(191,220,227,255));
                tail=Lens("Rear markers",new Color32(229,59,24,255));
                Root=Node(parent,"Cargo trike",Vector3.zero);
                Body=Node(Root,"Chassis",Vector3.zero);
                Load(input,Body);
                fork=Node(Body,"Steering head",new(0,Radius,HalfBase));
                Load(input,fork);
                foot=Node(fork,"Fork foot",Vector3.zero);
                Load(input,foot);
                coils=Node(foot,"Fork springs",new(0,ForkSeat-Radius,0));
                Load(input,coils);
                front=new TrikeTyre(Node(foot,"Front wheel",Vector3.zero),Load(input,"Front wheel",out var tread,out _),tread);
                port=new Corner(Body,-1);
                starboard=new Corner(Body,1);
                Load(input,port.Arm);
                Load(input,starboard.Arm);
                Load(input,port.Lower);
                Load(input,port.Upper);
                Load(input,port.Coil);
                Copy(port.Lower,starboard.Lower);
                Copy(port.Upper,starboard.Upper);
                Copy(port.Coil,starboard.Coil);
                var hub=Load(input,"Drive wheel",out var motor,out _);
                left=new TrikeTyre(Node(port.Arm,"Port motor",new(-HalfTrack,SwingRise,-SwingReach)),hub,motor);
                right=new TrikeTyre(Node(starboard.Arm,"Starboard motor",new(HalfTrack,SwingRise,-SwingReach)),hub,motor);
                if(gzip.ReadByte()!=-1) throw new InvalidDataException("Unexpected trailing trike geometry");
                AirPort=Node(Body,"Air swivel",new(.24f,1.117f,-.419f));
                AirPort.localRotation=Quaternion.Euler(-90,0,0);
                CargoMount=Node(Body,"Case receiver",new(0,.716f+FreightCase.Size.y*.5f,-.765f));
                var hose=FreightCase.Palette[FreightCase.Ink];
                lines=new TrikeLines(fork,"Fork brake lines",hose,.306f);
                brakes=new TrikeLines(Body,"Rear brake lines",hose,.250f);
                Pose();
                beam=Node(fork,"Driving beam",new(0,.617f,.245f)).gameObject.AddComponent<Light>();
                beam.enabled=false;
                beam.type=LightType.Spot;
                beam.transform.localRotation=Quaternion.Euler(8,0,0);
                beam.innerSpotAngle=29;
                beam.spotAngle=61;
                beam.intensity=24;
                beam.range=22;
                beam.color=head.GetColor("_BaseColor");
                service=new TrikeService(parent,Body);
            }
            catch
            {
                Dispose();
                throw;
            }
            finally { Resources.UnloadAsset(asset); }
        }

        static Material Lens(string name,Color color)
        {
            var m=new Material(FreightCase.Palette[FreightCase.Ink]){name=name};
            m.SetColor("_BaseColor",color);
            m.SetFloat("_Smoothness",.75f);
            m.EnableKeyword("_EMISSION");
            m.SetColor("_EmissionColor",Color.black);
            return m;
        }

        static Transform Node(Transform parent,string name,Vector3 position)
        {
            var t=new GameObject(name).transform;
            t.SetParent(parent,false);
            t.localPosition=position;
            return t;
        }

        // Tools/Blender/trike.py packs smooth split normals with the positions
        // and one 16-bit index buffer per finish, relative to that finish's
        // first vertex. No runtime modelling pass.
        void Load(BinaryReader input,Transform part)
        {
            var mesh=Load(input,part.name,out var surfaces,out var vertices);
            var offset=Vector3.zero;
            for(var t=part;t!=Body;t=t.parent) offset+=t.localPosition;
            Relief.Add(vertices,offset);
            mesh.UploadMeshData(true);
            part.gameObject.AddComponent<MeshFilter>().sharedMesh=mesh;
            part.gameObject.AddComponent<MeshRenderer>().sharedMaterials=surfaces;
        }

        static void Copy(Transform from,Transform to)
        {
            to.gameObject.AddComponent<MeshFilter>().sharedMesh=from.GetComponent<MeshFilter>().sharedMesh;
            to.gameObject.AddComponent<MeshRenderer>().sharedMaterials=from.GetComponent<MeshRenderer>().sharedMaterials;
        }

        Mesh Load(BinaryReader input,string name,out Material[] surfaces,out byte[] vertices)
        {
            int count=input.ReadInt32(),slots=input.ReadInt32();
            if(count<=0 || count>8*ushort.MaxValue || slots<=0 || slots>8)
                throw new InvalidDataException($"Invalid {name} geometry");
            var mesh=meshes[loaded++]=new Mesh{name=name};
            surfaces=new Material[slots];
            mesh.SetVertexBufferParams(count,new VertexAttributeDescriptor(VertexAttribute.Position),
                new VertexAttributeDescriptor(VertexAttribute.Normal));
            vertices=input.ReadBytes(count*24);
            if(vertices.Length!=count*24) throw new EndOfStreamException();
            mesh.SetVertexBufferData(vertices,0,0,vertices.Length);
            mesh.subMeshCount=slots;
            for(int i=0;i<slots;i++)
            {
                int finish=input.ReadInt32(),n=input.ReadInt32(),first=input.ReadInt32();
                if(finish<0 || finish>7 || n<=0 || n>600000 || n%3!=0 || first<0 || first>=count)
                    throw new InvalidDataException($"Invalid {name} finish or triangles");
                surfaces[i]=finish==7?tail:finish==6?head:FreightCase.Palette[finish];
                var indices=new ushort[n];
                Buffer.BlockCopy(input.ReadBytes(n*2),0,indices,0,n*2);
                mesh.SetIndices(indices,MeshTopology.Triangles,i,false,first);
            }
            mesh.RecalculateBounds();
            return mesh;
        }

        // One rear corner. The arm turns on the frame, the damper leans to
        // follow its foot, and only the live turns of the coil are squeezed.
        readonly struct Corner
        {
            internal readonly Transform Arm,Lower,Upper,Coil;
            readonly Vector3 foot,eye;

            internal Corner(Transform body,int side)
            {
                string hand=side<0?"Port":"Starboard";
                foot=new(side*Foot.x,Foot.y,Foot.z);
                eye=new(side*Eye.x,Eye.y,Eye.z);
                Arm=Node(body,hand+" arm",Pivot);
                Lower=Node(body,hand+" damper",foot);
                Upper=Node(body,hand+" damper rod",eye);
                Coil=Node(Lower,hand+" spring",new(0,ShockSeat,0));
            }

            internal void Pose(float rise)
            {
                float angle=Mathf.Asin((SwingRise+rise)/SwingReach)-Mathf.Asin(SwingRise/SwingReach);
                var swing=Quaternion.Euler(angle*Mathf.Rad2Deg,0,0);
                Arm.localRotation=swing;
                var at=Pivot+swing*(foot-Pivot);
                var strut=eye-at;
                var lean=Quaternion.FromToRotation(Vector3.up,strut);
                Lower.SetLocalPositionAndRotation(at,lean);
                Upper.localRotation=lean;
                Coil.localScale=new(1,1+(strut.magnitude-Vector3.Distance(Eye,Foot))/ShockCoil,1);
            }

            // Banjo at the caliper, moving with the arm.
            internal Vector3 Line(int side) => Pivot+Arm.localRotation*(new Vector3(side*.161f,.376f,-.673f)-Pivot);
        }

        // Advance the springs over a new contact plane, in the ship's frame.
        internal void Suspend(Vector3 up,float gravity,Vector3 rampTip,float dt) =>
            Springs.Follow(Root.localPosition,Root.localRotation,up,gravity,CargoTrike.Soil(Root.localPosition,Root.localRotation,rampTip),dt);

        // Hang the model on the springs, once per frame.
        internal void Pose()
        {
            if(posed && !Springs.Moving) return;
            posed=true;
            Body.SetLocalPositionAndRotation(new(0,Springs.Heave,0),
                Quaternion.Euler(-Springs.Pitch*Mathf.Rad2Deg,0,Springs.Roll*Mathf.Rad2Deg));
            float rise=Springs.Front.Offset;
            foot.localPosition=new(0,rise,0);
            coils.localScale=new(1,1-rise/ForkCoil,1);
            port.Pose(Springs.Left.Offset);
            starboard.Pose(Springs.Right.Offset);
            for(int i=0;i<2;i++)
            {
                int s=2*i-1;
                lines.Span(i,new(s*.178f,.745f-Radius,.031f),new(s*.170f,.482f-Radius+rise,-.009f),new(s*.45f,0,.9f));
                brakes.Span(i,new(s*.172f,.536f,-.560f),(i==0?port:starboard).Line(s),new(-s*.12f,0,1));
            }
            lines.Upload();
            brakes.Upload();
            var up=Root.up;
            front.Press(Springs.Front.Squash,up);
            left.Press(Springs.Left.Squash,up);
            right.Press(Springs.Right.Squash,up);
        }

        public void Drive(float steerDegrees,float travelMetres)
        {
            fork.localRotation=Quaternion.Euler(0,steerDegrees,0);
            if(travelMetres!=0)
            {
                float roll=travelMetres*Mathf.Rad2Deg/Radius;
                float turn=steerDegrees*Mathf.Deg2Rad;
                float delta=Mathf.Tan(turn)*HalfTrack/(2*HalfBase);
                front.Roll(roll/Mathf.Cos(turn));
                left.Roll(roll*(1+delta));
                right.Roll(roll*(1-delta));
            }
        }

        public void SetPower(bool powered,bool headlamp)
        {
            bool light=powered && headlamp;
            if(beam.enabled!=light)
            {
                beam.enabled=light;
                head.SetColor("_EmissionColor",light?new Color(3.4f,4f,4.2f):Color.black);
            }
            if(markers==powered) return;
            markers=powered;
            tail.SetColor("_EmissionColor",powered?new Color(2.1f,.04f,.01f):Color.black);
        }

        internal static void Release(Object item)
        {
            if(!item) return;
            if(Application.isPlaying) Object.Destroy(item);
            else Object.DestroyImmediate(item);
        }

        public void Dispose()
        {
            service?.Dispose();
            lines?.Dispose();
            brakes?.Dispose();
            if(Root) Release(Root.gameObject);
            Release(head);
            Release(tail);
            foreach(var mesh in meshes) Release(mesh);
        }
    }
}
