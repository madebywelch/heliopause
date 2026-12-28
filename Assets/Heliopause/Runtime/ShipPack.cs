using System;
using System.Collections.Generic;
using System.IO;
using System.IO.Compression;
using System.Runtime.InteropServices;
using System.Text;
using System.Threading.Tasks;
using Unity.Scripting.LifecycleManagement;
using UnityEngine;
using UnityEngine.Rendering;

namespace Heliopause
{
    // One exported ship file. Reading a hundred megabytes of geometry takes most
    // of a second, so a worker does it while the picture keeps moving, and the
    // meshes go to the GPU a few at a time before the ship's scene needs them.
    internal sealed partial class ShipPack
    {
        internal struct Paint
        {
            public string Name;
            public Color Low, High;
            public float Metal, Roughness, Coat, Glow;
            public Vector3 Grain;
            public bool Glass;
        }

        internal sealed class Piece
        {
            public string Path, Name, Parent, Finish;
            public Vector3 Pivot;
            public int Vertices, Indices;
            internal int Start, Faces, Wear;
            internal bool Small, Veneer;
            internal Vector2[] Grain;
            internal Bounds Bounds;
            internal Mesh Made;
        }

        const int Tile=128;
        internal readonly List<(string path,string name,string finish)> Replaced=new();
        internal readonly List<Paint> Paints=new();
        internal readonly List<Piece> Pieces=new();
        readonly byte[] data, wear;
        int at;
        // Whether its meshes know how each spot was used.
        internal bool Worn => wear!=null;

        static readonly VertexAttributeDescriptor position=new(VertexAttribute.Position), normal=new(VertexAttribute.Normal);
        static readonly VertexAttributeDescriptor[] mapped={position,normal,new(VertexAttribute.TexCoord0,VertexAttributeFormat.Float32,2,1)};
        static readonly VertexAttributeDescriptor[] numbered={position,normal,new(VertexAttribute.TexCoord0,VertexAttributeFormat.UNorm8,4,1)};
        static readonly VertexAttributeDescriptor rubbed=new(VertexAttribute.TexCoord5,VertexAttributeFormat.UNorm8,4,2);
        static readonly VertexAttributeDescriptor[] mappedWear={position,normal,mapped[2],rubbed}, numberedWear={position,normal,numbered[2],rubbed};
        VertexAttributeDescriptor[] Layout(bool veneer) => Worn ? veneer ? mappedWear : numberedWear : veneer ? mapped : numbered;

        // Touches no engine object. overlay names a file that lists what it takes
        // the place of in its donor. worn is the wear map beside it, or null.
        internal ShipPack(byte[] packed,byte[] worn,bool overlay,DrayBinnacle binnacle=null)
        {
            data=Unpack(packed);
            uint magic=(uint)Int();
            if(overlay)
            {
                // A legacy additive layer would leave the original transom across the new hold.
                if(magic!=0x31444e53) throw new InvalidDataException("Expected SND1. Rebuild Sounder.bytes");
                int removed=Count(4096);
                for(int i=0;i<removed;i++) Replaced.Add((Tag(),Tag(),Tag()));
                magic=(uint)Int();
            }
            if(magic!=0x3154534b) throw new InvalidDataException("Expected KST1 ship geometry");
            int paints=Count(1024);
            var grain=new Dictionary<string,Vector3>(paints);
            for(int i=0;i<paints;i++)
            {
                var paint=new Paint{Name=Tag(),Low=Shade(),High=Shade(),Metal=Float(),Roughness=Float(),Coat=Float(),Glow=Float(),
                    Grain=new Vector3(Float(),Float(),Float()),Glass=Float()>.5f};
                Paints.Add(paint);
                bool veneer=!paint.Glass && paint.Glow==0 && paint.Name!=KestrelModel.Silver && HullFinish.Classify(paint.Name)==HullFinish.Kind.Veneer;
                grain[paint.Name]=veneer ? paint.Grain : Vector3.zero;
            }
            int pieces=Count(4096);
            for(int i=0;i<pieces;i++)
            {
                var piece=new Piece{Path=Tag(),Name=Tag(),Parent=Tag(),Finish=Tag(),Pivot=new Vector3(Float(),Float(),Float()),
                    Vertices=Count(1000000),Indices=Count(6000000)};
                if(piece.Indices%3!=0) throw new InvalidDataException($"Incomplete triangles for {piece.Name}");
                piece.Start=Skip(piece.Vertices*24);
                piece.Faces=Skip(piece.Indices*4);
                piece.Veneer=grain[piece.Finish].sqrMagnitude>0;
                if(piece.Veneer) piece.Grain=Map(grain[piece.Finish],piece);
                if(piece.Parent=="Cab") binnacle?.Move(MemoryMarshal.Cast<byte,Vector3>(data.AsSpan(piece.Start,piece.Vertices*24)));
                Narrow(piece);
                Measure(piece);
                Pieces.Add(piece);
            }
            if(at!=data.Length) throw new InvalidDataException("Unexpected trailing Kestrel data");
            if(worn==null) return;
            // Four bytes for every vertex, in the same order: rubbed, heated, stained, sheltered.
            wear=Unpack(worn);
            if(wear.Length<8 || BitConverter.ToUInt32(wear,0)!=0x31575244 || BitConverter.ToInt32(wear,4)!=pieces)
                throw new InvalidDataException("Expected DRW1 wear for every mesh");
            int next=8;
            foreach(var piece in Pieces)
            {
                if(next>wear.Length-4 || BitConverter.ToInt32(wear,next)!=piece.Vertices || (piece.Wear=next+4)>wear.Length-piece.Vertices*4)
                    throw new InvalidDataException($"Wear of {piece.Name} does not fit its mesh");
                next=piece.Wear+piece.Vertices*4;
            }
        }

        static byte[] Unpack(byte[] packed)
        {
            // The last four bytes of a gzip file hold its size.
            var data=new byte[BitConverter.ToInt32(packed,packed.Length-4)];
            using var stream=new GZipStream(new MemoryStream(packed,false),CompressionMode.Decompress);
            for(int n=0;n<data.Length;)
            {
                int read=stream.Read(data,n,data.Length-n);
                if(read==0) throw new EndOfStreamException("Truncated Kestrel mesh buffer");
                n+=read;
            }
            if(stream.ReadByte()!=-1) throw new InvalidDataException("Unexpected trailing Kestrel data");
            return data;
        }

        int Skip(int bytes)
        {
            if(bytes<0 || at>data.Length-bytes) throw new EndOfStreamException("Truncated Kestrel mesh buffer");
            int start=at;
            at+=bytes;
            return start;
        }
        int Int() => BitConverter.ToInt32(data,Skip(4));
        float Float() => BitConverter.ToSingle(data,Skip(4));
        Color Shade() => new(Float(),Float(),Float());

        int Count(int max)
        {
            int n=Int();
            if(n<=0 || n>max) throw new InvalidDataException($"Invalid Kestrel geometry count {n}");
            return n;
        }

        string Tag()
        {
            int size=Int();
            if(size<0 || size>4096) throw new InvalidDataException("Invalid Kestrel part name");
            return Encoding.UTF8.GetString(data,Skip(size),size);
        }

        ReadOnlySpan<Vector3> Corners(Piece piece) => MemoryMarshal.Cast<byte,Vector3>(data.AsSpan(piece.Start,piece.Vertices*24));

        // Preserve the Blender noise scale along all three deck axes. A 60°
        // projection gives equal density on the floor, bulkheads and ceiling.
        // Bake once in rest space so the grain follows rigging and hull dents.
        Vector2[] Map(Vector3 grain,Piece piece)
        {
            var corners=Corners(piece);
            var uv=new Vector2[piece.Vertices];
            grain/=Tile;
            for(int i=0;i<uv.Length;i++)
            {
                var p=Vector3.Scale(corners[i*2],grain);
                uv[i]=new Vector2(p.x+.5f*(p.y-p.z),.8660254f*(p.y+p.z));
            }
            return uv;
        }

        // Keep one export format. Narrow the 32-bit file indices in place
        // whenever the mesh fits, saving both CPU and GPU buffer space.
        void Narrow(Piece piece)
        {
            var bytes=data.AsSpan(piece.Faces,piece.Indices*4);
            var wide=MemoryMarshal.Cast<byte,uint>(bytes);
            foreach(uint index in wide) if(index>=piece.Vertices) throw new InvalidDataException($"Invalid triangle in {piece.Name}");
            if(!(piece.Small=piece.Vertices<=ushort.MaxValue)) return;
            var narrow=MemoryMarshal.Cast<byte,ushort>(bytes);
            for(int i=0;i<wide.Length;i++) narrow[i]=(ushort)wide[i];
        }

        void Measure(Piece piece)
        {
            var corners=Corners(piece);
            Vector3 low=corners[0], high=low;
            for(int i=2;i<corners.Length;i+=2)
            {
                low=Vector3.Min(low,corners[i]);
                high=Vector3.Max(high,corners[i]);
            }
            piece.Bounds.SetMinMax(low,high);
        }

        [NoAutoStaticsCleanup]
        static Color32[] batch=Array.Empty<Color32>();

        const MeshUpdateFlags quiet=MeshUpdateFlags.DontValidateIndices|MeshUpdateFlags.DontRecalculateBounds;

        // Transfer whole interleaved buffers. No vertex-by-vertex marshalling.
        void Fill(Mesh mesh,Piece piece,int first)
        {
            mesh.SetVertexBufferData(data,piece.Start,first*24,piece.Vertices*24,0,quiet);
            if(Worn) mesh.SetVertexBufferData(wear,piece.Wear,first*4,piece.Vertices*4,2,quiet);
            if(piece.Veneer) { mesh.SetVertexBufferData(piece.Grain,0,first,piece.Vertices,1,quiet); return; }
            if(batch.Length<piece.Vertices) batch=new Color32[Mathf.NextPowerOfTwo(piece.Vertices)];
            byte number=Batch(piece.Path,piece.Name);
            Array.Fill(batch,new Color32(number,number,number,number),0,piece.Vertices);
            mesh.SetVertexBufferData(batch,0,first,piece.Vertices,1,quiet);
        }

        // One mesh for several pieces in one finish, in the order given.
        internal Mesh Join(string name,List<Piece> all)
        {
            int vertices=0,indices=0;
            foreach(var piece in all) (vertices,indices)=(vertices+piece.Vertices,indices+piece.Indices);
            var mesh=new Mesh{name=name,indexFormat=vertices<=ushort.MaxValue ? IndexFormat.UInt16 : IndexFormat.UInt32};
            mesh.SetVertexBufferParams(vertices,Layout(all[0].Veneer));
            var faces=new int[indices];
            int first=0,next=0;
            foreach(var piece in all)
            {
                Fill(mesh,piece,first);
                var own=data.AsSpan(piece.Faces,piece.Indices*(piece.Small ? 2 : 4));
                if(piece.Small) foreach(ushort index in MemoryMarshal.Cast<byte,ushort>(own)) faces[next++]=first+index;
                else foreach(int index in MemoryMarshal.Cast<byte,int>(own)) faces[next++]=first+index;
                first+=piece.Vertices;
            }
            mesh.SetIndices(faces,MeshTopology.Triangles,0);
            mesh.RecalculateBounds();
            return mesh;
        }

        Mesh Make(Piece piece)
        {
            // A change of scene drops what nothing in a scene holds on to.
            var mesh=new Mesh{name=piece.Name,hideFlags=HideFlags.DontUnloadUnusedAsset};
            mesh.SetVertexBufferParams(piece.Vertices,Layout(piece.Veneer));
            Fill(mesh,piece,0);
            mesh.SetIndexBufferParams(piece.Indices,piece.Small ? IndexFormat.UInt16 : IndexFormat.UInt32);
            mesh.SetIndexBufferData(data,piece.Faces,0,piece.Indices*(piece.Small ? 2 : 4),quiet);
            mesh.subMeshCount=1;
            mesh.SetSubMesh(0,new SubMeshDescriptor(0,piece.Indices){bounds=piece.Bounds,vertexCount=piece.Vertices},quiet);
            mesh.bounds=piece.Bounds;
            return mesh;
        }

        // Hand the mesh of a part over to whoever builds the ship.
        internal Mesh Take(Piece piece)
        {
            var mesh=piece.Made ? piece.Made : Make(piece);
            piece.Made=null;
            mesh.hideFlags=HideFlags.None;
            return mesh;
        }

        // One batch number per part, stable between crews and sessions.
        static byte Batch(string path,string name)
        {
            uint h=2166136261;
            foreach(char c in path) h=(h^c)*16777619;
            foreach(char c in name) h=(h^c)*16777619;
            return (byte)(1+(h^(h>>15))%255);
        }

        internal void Dispose()
        {
            foreach(var piece in Pieces) if(piece.Made) UnityEngine.Object.Destroy(piece.Made);
        }

        // The next ship, read ahead of its scene.
        [AutoStaticsCleanup]
        internal static partial class Ahead
        {
            static ShipType ship;
            static readonly Dictionary<string,(ResourceRequest model,ResourceRequest wear)> files=new();
            static readonly Dictionary<string,Task<ShipPack>> packs=new();
            static int made, all;

            internal static bool Ready(ShipType wanted) => ship==wanted && all>0 && made==all;
            internal static float Progress => all==0 ? 0 : made/(float)all;

            // One slice of the work. True when the whole ship waits on the GPU.
            internal static bool Fetch(ShipType wanted,double until)
            {
                if(ship!=wanted)
                {
                    Drop();
                    ship=wanted;
                    void Read(string name) => files[name]=(Resources.LoadAsync<TextAsset>(name),Resources.LoadAsync<TextAsset>(name+"Wear"));
                    Read(wanted.Model);
                    if(wanted.Donor!=null) Read(wanted.Donor.Model);
                    if(wanted.Fitout!=null) Read(wanted.Fitout);
                    if(wanted.Plan!=null) foreach(string level in HullLevels.Files) Read(level);
                }
                if(made==all && all>0) return true;
                foreach(var (name,file) in files)
                {
                    if(packs.ContainsKey(name) || !file.model.isDone || !file.wear.isDone) continue;
                    packs[name]=Open(name,(TextAsset)file.model.asset,(TextAsset)file.wear.asset,name==wanted.Model && wanted.Donor!=null);
                    // Copying the file takes this frame's share.
                    return false;
                }
                if(packs.Count<files.Count) return false;
                foreach(var pack in packs.Values) if(!pack.IsCompleted) return false;
                var own=packs[wanted.Model].Result;
                var gone=new HashSet<(string,string,string)>(own.Replaced);
                if(wanted.Donor!=null) foreach(var piece in own.Pieces) gone.Add((piece.Path,piece.Name,piece.Finish));
                all=made=0;
                foreach(var pack in packs.Values)
                foreach(var piece in pack.Result.Pieces)
                {
                    if(pack.Result!=own && gone.Contains((piece.Path,piece.Name,piece.Finish))) continue;
                    all++;
                    if(!piece.Made && Time.realtimeSinceStartupAsDouble<until) piece.Made=pack.Result.Make(piece);
                    if(piece.Made) made++;
                }
                return made==all;
            }

            static Task<ShipPack> Open(string name,TextAsset asset,TextAsset map,bool overlay)
            {
                if(!asset) throw new FileNotFoundException($"Missing playable ship Resources/{name}.bytes");
                var bytes=asset.bytes;
                Resources.UnloadAsset(asset);
                var worn=Map(map);
                var binnacle=Fitted(name);
                return Task.Run(()=>new ShipPack(bytes,worn,overlay,binnacle));
            }

            // Whose rooms these are. The plan loads on the main thread.
            static DrayBinnacle Fitted(string name) =>
                name.StartsWith(ShipType.Dray.Fitout,StringComparison.Ordinal) ? ShipPlan.Load(ShipType.Dray.Plan).Binnacle : null;

            static byte[] Map(TextAsset map)
            {
                if(!map) return null;
                var bytes=map.bytes;
                Resources.UnloadAsset(map);
                return bytes;
            }

            // What was read ahead for this file, or the file itself.
            internal static ShipPack Take(string name,bool overlay)
            {
                if(packs.Remove(name,out var ready))
                {
                    files.Remove(name);
                    if(packs.Count==0) (ship,made,all)=(null,0,0);
                    return ready.Result;
                }
                var asset=Resources.Load<TextAsset>(name);
                if(!asset) throw new FileNotFoundException($"Missing playable ship Resources/{name}.bytes");
                try { return new ShipPack(asset.bytes,Map(Resources.Load<TextAsset>(name+"Wear")),overlay,Fitted(name)); }
                finally { Resources.UnloadAsset(asset); }
            }

            internal static void Drop()
            {
                foreach(var pack in packs.Values) pack.ContinueWith(done=>done.Result.Dispose(),TaskScheduler.FromCurrentSynchronizationContext());
                files.Clear();
                packs.Clear();
                (ship,made,all)=(null,0,0);
            }
        }
    }
}
