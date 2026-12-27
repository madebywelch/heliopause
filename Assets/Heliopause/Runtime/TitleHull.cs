using System;
using System.IO;
using System.Runtime.InteropServices;
using Unity.Collections;
using UnityEngine;
using UnityEngine.Rendering;

namespace Heliopause
{
    // The light copy of a ship that TitleBaker makes from the real one: a single
    // mesh whose corners carry paint, contact shade and the cabin's lamp light.
    public sealed class TitleHull : IDisposable
    {
        public const uint Magic=0x314c5454;
        [StructLayout(LayoutKind.Sequential,Pack=4)]
        struct Header
        {
            public uint Magic;
            public int Corners, Solid, Glass;
            public Vector3 Centre, Extents, Neck;
            public float Lamp;
        }
        const int Stride=24;
        static readonly VertexAttributeDescriptor[] Layout={
            new(VertexAttribute.Position,VertexAttributeFormat.SNorm16,4),new(VertexAttribute.Normal,VertexAttributeFormat.SNorm8,4),
            new(VertexAttribute.TexCoord0,VertexAttributeFormat.UNorm8,4),new(VertexAttribute.TexCoord1,VertexAttributeFormat.UNorm8,4),
            new(VertexAttribute.TexCoord2,VertexAttributeFormat.UNorm8,4)
        };

        public readonly ShipType Ship;
        internal readonly Mesh Mesh;
        internal readonly Vector4 Centre, Reach;
        internal readonly Vector3 Neck;

        // Nothing here draws a ship by hand, so a missing file is a build fault.
        internal static ResourceRequest Request(ShipType ship) => Resources.LoadAsync<TextAsset>("Title/"+ship.Name);

        internal TitleHull(ShipType ship,TextAsset file)
        {
            if(!file) throw new FileNotFoundException($"Missing Resources/Title/{ship.Name}.bytes. Run Tools/Title/bake.sh.");
            Ship=ship;
            var data=file.GetData<byte>();
            int size=Marshal.SizeOf<Header>();
            if(data.Length<size) throw new InvalidDataException($"Damaged title model of {ship.Name}");
            var head=data.GetSubArray(0,size).Reinterpret<Header>(1)[0];
            long whole=size+(long)head.Corners*Stride+4L*(head.Solid+head.Glass);
            if(head.Magic!=Magic || head.Corners<=0 || head.Solid<0 || head.Glass<0 || whole!=data.Length)
                throw new InvalidDataException($"Damaged title model of {ship.Name}");
            Centre=head.Centre;
            Reach=new Vector4(head.Extents.x,head.Extents.y,head.Extents.z,head.Lamp);
            Neck=head.Neck;
            const MeshUpdateFlags quiet=MeshUpdateFlags.DontValidateIndices|MeshUpdateFlags.DontRecalculateBounds|MeshUpdateFlags.DontNotifyMeshUsers;
            Mesh=new Mesh{name="Title "+ship.Name,hideFlags=HideFlags.HideAndDontSave};
            Mesh.SetVertexBufferParams(head.Corners,Layout);
            Mesh.SetVertexBufferData(data,size,0,head.Corners*Stride,0,quiet);
            Mesh.SetIndexBufferParams(head.Solid+head.Glass,IndexFormat.UInt32);
            Mesh.SetIndexBufferData(data,size+head.Corners*Stride,0,4*(head.Solid+head.Glass),quiet);
            Mesh.SetSubMeshes(new[]{new SubMeshDescriptor(0,head.Solid),new SubMeshDescriptor(head.Solid,head.Glass)},quiet);
            Mesh.UploadMeshData(true);
            Resources.UnloadAsset(file);
        }

        public void Dispose()
        {
            if(Mesh) UnityEngine.Object.Destroy(Mesh);
        }
    }
}
