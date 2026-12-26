using System;
using System.IO;
using System.IO.Compression;
using UnityEngine;
using UnityEngine.Rendering;
using Object = UnityEngine.Object;

namespace Heliopause
{
    // Only the steering head and three axles move relative to the chassis.
    // The two rear motors share geometry but roll independently around turns.
    internal sealed class TrikeModel : IDisposable
    {
        internal const float HalfBase=.795f, HalfTrack=.389f;
        internal const float Berth=-13.45f, Deck=.02f, ParkX=-1.15f;
        internal const float Radius=.29f;
        readonly Mesh[] meshes=new Mesh[4];
        readonly Material head,tail;
        readonly Transform fork,front,left,right;
        readonly Light beam;
        readonly TrikeService service;
        bool markers;
        public Transform Root { get; }
        internal Transform Fork => fork;
        public Transform AirPort { get; }
        public Transform CargoMount { get; }
        internal bool CanService => InRange(Root.localPosition,Root.localRotation);

        internal static bool InRange(Vector3 position,Quaternion rotation) =>
            CargoTrike.InBay(position,rotation) && TrikeService.Reaches(position,rotation);

        internal void Service(bool connected) => service.Show(connected,Root);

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
                if(input.ReadUInt32()!=0x314b5254) throw new InvalidDataException("Expected TRK1 cargo trike");
                head=Lens("Driving lights",new Color32(191,220,227,255));
                tail=Lens("Rear markers",new Color32(229,59,24,255));
                Root=Node(parent,"Cargo trike",Vector3.zero);
                Load(input,Root,0);
                fork=Node(Root,"Steering head",new(0,Radius,HalfBase));
                Load(input,fork,1);
                front=Node(fork,"Front wheel",Vector3.zero);
                Load(input,front,2);
                left=Node(Root,"Port motor",new(-HalfTrack,Radius,-HalfBase));
                right=Node(Root,"Starboard motor",new(HalfTrack,Radius,-HalfBase));
                Load(input,left,3);
                right.gameObject.AddComponent<MeshFilter>().sharedMesh=meshes[3];
                right.gameObject.AddComponent<MeshRenderer>().sharedMaterials=left.GetComponent<MeshRenderer>().sharedMaterials;
                if(gzip.ReadByte()!=-1) throw new InvalidDataException("Unexpected trailing trike geometry");
                AirPort=Node(Root,"Air swivel",new(.24f,1.117f,-.419f));
                AirPort.localRotation=Quaternion.Euler(-90,0,0);
                CargoMount=Node(Root,"Case receiver",new(0,.716f+FreightCase.Size.y*.5f,-.765f));
                beam=Node(fork,"Driving beam",new(0,.617f,.245f)).gameObject.AddComponent<Light>();
                beam.enabled=false;
                beam.type=LightType.Spot;
                beam.transform.localRotation=Quaternion.Euler(8,0,0);
                beam.innerSpotAngle=29;
                beam.spotAngle=61;
                beam.intensity=24;
                beam.range=22;
                beam.color=head.GetColor("_BaseColor");
                service=new TrikeService(parent,Root);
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
        // and one 16-bit index buffer per finish. No runtime modelling pass.
        void Load(BinaryReader input,Transform part,int index)
        {
            int count=input.ReadInt32(),slots=input.ReadInt32();
            if(count<=0 || count>ushort.MaxValue || slots<=0 || slots>8)
                throw new InvalidDataException($"Invalid {part.name} geometry");
            var mesh=meshes[index]=new Mesh{name=part.name};
            var surfaces=new Material[slots];
            mesh.SetVertexBufferParams(count,new VertexAttributeDescriptor(VertexAttribute.Position),
                new VertexAttributeDescriptor(VertexAttribute.Normal));
            var vertices=input.ReadBytes(count*24);
            if(vertices.Length!=count*24) throw new EndOfStreamException();
            mesh.SetVertexBufferData(vertices,0,0,vertices.Length);
            mesh.subMeshCount=slots;
            for(int i=0;i<slots;i++)
            {
                int finish=input.ReadInt32(),n=input.ReadInt32();
                if(finish<0 || finish>7 || n<=0 || n>500000 || n%3!=0)
                    throw new InvalidDataException($"Invalid {part.name} finish or triangles");
                surfaces[i]=finish==7?tail:finish==6?head:FreightCase.Palette[finish];
                var indices=new ushort[n];
                Buffer.BlockCopy(input.ReadBytes(n*2),0,indices,0,n*2);
                mesh.SetIndices(indices,MeshTopology.Triangles,i,false);
            }
            mesh.RecalculateBounds();
            mesh.UploadMeshData(true);
            part.gameObject.AddComponent<MeshFilter>().sharedMesh=mesh;
            part.gameObject.AddComponent<MeshRenderer>().sharedMaterials=surfaces;
        }

        public void Drive(float steerDegrees,float travelMetres)
        {
            fork.localRotation=Quaternion.Euler(0,steerDegrees,0);
            if(travelMetres!=0)
            {
                float roll=travelMetres*Mathf.Rad2Deg/Radius;
                float turn=steerDegrees*Mathf.Deg2Rad;
                float delta=Mathf.Tan(turn)*HalfTrack/(2*HalfBase);
                front.Rotate(roll/Mathf.Cos(turn),0,0);
                left.Rotate(roll*(1+delta),0,0);
                right.Rotate(roll*(1-delta),0,0);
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

        static void Release(Object item)
        {
            if(!item) return;
            if(Application.isPlaying) Object.Destroy(item);
            else Object.DestroyImmediate(item);
        }

        public void Dispose()
        {
            service?.Dispose();
            if(Root) Release(Root.gameObject);
            Release(head);
            Release(tail);
            foreach(var mesh in meshes) Release(mesh);
        }
    }
}
