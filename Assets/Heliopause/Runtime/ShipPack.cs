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
            internal bool Small, Veneer, Empty;
            internal Vector2[] Grain;
            internal Bounds Bounds;
            internal Mesh Made;
        }

        const int Tile=128;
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

        internal ShipPack(byte[] packed,byte[] worn,DrayBinnacle binnacle=null)
        {
            data=Unpack(packed);
            uint magic=(uint)Int();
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
                Strip(piece);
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

        // What the exports still have of the stairs that a ladder has replaced: the mast
        // and the screw beside the Dray's door and the hinge under the Turnstone's. The
        // stairs themselves are bodies of their own, which KestrelModel leaves out. Take
        // this away with the parts in Tools/Blender.
        void Strip(Piece piece)
        {
            Bounds box=default;
            if(piece.Path.StartsWith("Dray/",StringComparison.Ordinal)) box.SetMinMax(new(-2.72f,-.31f,7.13f),
                new(piece.Finish.StartsWith("Dray chassis",StringComparison.Ordinal) ? -2.5f : -2.512f,2.42f,7.46f));
            else if(piece.Path.StartsWith("Turnstone/",StringComparison.Ordinal) && piece.Finish.StartsWith("Turnstone steel",StringComparison.Ordinal))
                box.SetMinMax(new(2.80f,-.09f,4.58f),new(2.91f,.01f,5.52f));
            else return;
            if(piece.Parent!="") return;
            var corners=Corners(piece);
            var faces=MemoryMarshal.Cast<byte,uint>(data.AsSpan(piece.Faces,piece.Indices*4));
            bool Gone(uint i,ReadOnlySpan<Vector3> at) => i<piece.Vertices && box.Contains(at[(int)i*2]);
            piece.Empty=true;
            for(int i=0;i<faces.Length;i+=3)
                if(Gone(faces[i],corners) && Gone(faces[i+1],corners) && Gone(faces[i+2],corners)) faces[i+1]=faces[i+2]=faces[i];
                else piece.Empty=false;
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

        // Every piece in one mesh, glass after the rest in a part of its own. Each corner
        // carries its batch and the finish and body that the caller numbers.
        internal static Mesh Gather(string name,IEnumerable<(ShipPack pack,Piece piece)> pieces,Func<Piece,(byte finish,byte body,bool clear,ChannelPlan.Leg leg)> number)
        {
            var points=new List<Vector3>();
            var tags=new List<Color32>();
            var faces=new[]{ new List<int>(),new List<int>() };
            foreach(var (pack,piece) in pieces)
            {
                if(piece.Empty) continue;
                var (finish,body,clear,leg)=number(piece);
                int first=tags.Count;
                foreach(var v in pack.Corners(piece)) points.Add(v);
                if(leg!=null)
                {
                    // At 150 m and 60 degrees one 1080p pixel spans 16 cm. The tapered arm
                    // narrows to 10 cm. Give its silhouette some overlap between pixel rows
                    // without moving the joints or changing the normals paired with each point.
                    var axis=leg.ankle-leg.socket;
                    for(int i=2*first;i<points.Count;i+=2)
                    {
                        var radial=Vector3.ProjectOnPlane(points[i]-leg.socket,axis);
                        points[i]+=radial.normalized*.055f;
                    }
                }
                var tag=new Color32(Batch(piece.Path,piece.Name),finish,body,0);
                for(int i=0;i<piece.Vertices;i++) tags.Add(tag);
                var own=pack.data.AsSpan(piece.Faces,piece.Indices*(piece.Small ? 2 : 4));
                var to=faces[clear ? 1 : 0];
                if(piece.Small) foreach(ushort index in MemoryMarshal.Cast<byte,ushort>(own)) to.Add(first+index);
                else foreach(int index in MemoryMarshal.Cast<byte,int>(own)) to.Add(first+index);
            }
            var mesh=new Mesh{name=name,indexFormat=tags.Count<=ushort.MaxValue ? IndexFormat.UInt16 : IndexFormat.UInt32,hideFlags=HideFlags.HideAndDontSave};
            mesh.SetVertexBufferParams(tags.Count,numbered);
            mesh.SetVertexBufferData(points,0,0,points.Count,0,quiet);
            mesh.SetVertexBufferData(tags,0,0,tags.Count,1,quiet);
            mesh.subMeshCount=2;
            for(int i=0;i<2;i++) mesh.SetTriangles(faces[i],i,false);
            mesh.RecalculateBounds();
            mesh.UploadMeshData(true);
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

        // Ships read ahead of their scenes. What was read for one stays while the
        // player looks at others, until a flight begins or the room runs out.
        [AutoStaticsCleanup]
        internal static partial class Ahead
        {
            // Bytes to hold at once, in memory and again as meshes on the GPU.
            const long Room=1536L<<20;

            sealed class Reading
            {
                internal ResourceRequest Model, Wear;
                internal Task<ShipPack> Pack;
                // The last look at a ship that needs it.
                internal int Look;

                // The worker reads out of the asset itself, so only a finished one may go.
                internal void Close()
                {
                    foreach(var request in new[]{Model,Wear})
                    {
                        if(request==null) continue;
                        if(!request.isDone) request.completed+=done=>Unload(((ResourceRequest)done).asset);
                        else Unload(request.asset);
                    }
                    Model=Wear=null;
                }
                static void Unload(UnityEngine.Object asset) { if(asset) Resources.UnloadAsset(asset); }
            }

            static readonly Dictionary<string,Reading> files=new();
            static readonly Dictionary<string,ResourceRequest> plans=new();
            static ShipType ship;
            // The meshes this ship needs, once every file of hers is open.
            static List<(ShipPack pack,Piece piece)> parts;
            static int made, looks;

            internal static float Progress => parts==null ? 0 : made/(float)parts.Count;

            // One slice of the work. True when the whole ship waits on the GPU.
            internal static bool Fetch(ShipType wanted,double until,bool hurry=true)
            {
                if(ship!=wanted) Look(wanted);
                if(parts==null && !Opened(hurry)) return false;
                for(;made<parts.Count;made++)
                {
                    var (pack,piece)=parts[made];
                    if(piece.Made) continue;
                    if(Time.realtimeSinceStartupAsDouble>=until) return false;
                    piece.Made=pack.Make(piece);
                }
                return true;
            }

            static void Look(ShipType wanted)
            {
                (ship,parts,made)=(wanted,null,0);
                looks++;
                if(wanted.Plan!=null && !ShipPlan.Known(wanted.Plan) && !plans.ContainsKey(wanted.Plan))
                    plans[wanted.Plan]=Resources.LoadAsync<TextAsset>(wanted.Plan);
                foreach(string name in Files(wanted)) if(files.TryGetValue(name,out var file)) file.Look=looks;
            }

            static Reading Ask(string name) => files[name]=new()
                {Model=Resources.LoadAsync<TextAsset>(name),Wear=Resources.LoadAsync<TextAsset>(name+"Wear"),Look=looks};

            static IEnumerable<string> Files(ShipType wanted)
            {
                yield return wanted.Model;
                if(wanted.Fitout!=null) yield return wanted.Fitout;
                foreach(string level in wanted.Coarser) yield return level;
            }

            // Asks for one more file, or opens what has arrived. True once all of it is there and the meshes are listed.
            static bool Opened(bool hurry)
            {
                foreach(string name in Files(ship))
                {
                    if(files.ContainsKey(name)) continue;
                    Ask(name);
                    if(!hurry) return false;
                }
                if(plans.TryGetValue(ship.Plan??"",out var plan))
                {
                    if(!plan.isDone) return false;
                    plans.Remove(ship.Plan);
                    ShipPlan.Read(ship.Plan,(TextAsset)plan.asset);
                }
                bool all=true;
                foreach(string name in Files(ship))
                {
                    var file=files[name];
                    if(file.Pack==null)
                    {
                        all=false;
                        if(!file.Model.isDone || !file.Wear.isDone) continue;
                        file.Pack=Open(name,(TextAsset)file.Model.asset,(TextAsset)file.Wear.asset);
                    }
                    else if(!file.Pack.IsCompleted) { all=false; continue; }
                    else if(file.Model!=null) file.Close();
                    else continue;
                    // One file is enough for a frame while nobody waits for the ship.
                    if(!hurry) return false;
                }
                if(!all) return false;
                MakeRoom();
                parts=new();
                foreach(string name in Files(ship))
                {
                    var pack=files[name].Pack.Result;
                    foreach(var piece in pack.Pieces)
                        parts.Add((pack,piece));
                }
                return true;
            }

            // The ship looked at longest ago goes first, and the one on screen never.
            static void MakeRoom()
            {
                long held=0;
                var known=new List<(int look,string name,long bytes)>();
                foreach(var (name,file) in files)
                {
                    if(file.Pack?.IsCompletedSuccessfully!=true) continue;
                    var pack=file.Pack.Result;
                    long bytes=2L*(pack.data.Length+(pack.wear?.Length??0));
                    held+=bytes;
                    if(file.Look!=looks) known.Add((file.Look,name,bytes));
                }
                known.Sort((a,b)=>a.look.CompareTo(b.look));
                foreach(var (_,name,bytes) in known)
                {
                    if(held<=Room) return;
                    held-=bytes;
                    Forget(name);
                }
            }

            static Task<ShipPack> Open(string name,TextAsset asset,TextAsset map)
            {
                if(!asset) throw new FileNotFoundException($"Missing playable ship Resources/{name}.bytes");
                // Both stay loaded until the worker is through with them.
                var bytes=asset.GetData<byte>();
                var worn=map ? map.GetData<byte>() : default;
                var plan=Fitted(name);
                return Task.Run(async()=>new ShipPack(bytes.ToArray(),worn.IsCreated ? worn.ToArray() : null,plan==null ? null : (await plan).Binnacle));
            }

            // Whose rooms these are.
            static Task<ShipPlan> Fitted(string name) =>
                name.StartsWith(ShipType.Dray.Fitout,StringComparison.Ordinal) ? ShipPlan.Reading(ShipType.Dray.Plan) : null;

            static byte[] Map(TextAsset map)
            {
                if(!map) return null;
                var bytes=map.bytes;
                Resources.UnloadAsset(map);
                return bytes;
            }

            // What was read ahead for this file, or the file itself.
            internal static ShipPack Take(string name)
            {
                if(files.Remove(name,out var file))
                {
                    (ship,parts,made)=(null,null,0);
                    var ready=file.Pack?.Result;
                    file.Close();
                    if(ready!=null) return ready;
                }
                var asset=Resources.Load<TextAsset>(name);
                if(!asset) throw new FileNotFoundException($"Missing playable ship Resources/{name}.bytes");
                try { return new ShipPack(asset.bytes,Map(Resources.Load<TextAsset>(name+"Wear")),Fitted(name)?.GetAwaiter().GetResult().Binnacle); }
                finally { Resources.UnloadAsset(asset); }
            }

            // A flight begins in this ship, or in the one that stands there already.
            internal static void Keep(ShipType wanted)
            {
                var kept=new HashSet<string>(wanted?.Model==null ? Array.Empty<string>() : Files(wanted));
                foreach(string name in new List<string>(files.Keys)) if(!kept.Contains(name)) Forget(name);
                if(ship!=wanted) (ship,parts,made)=(null,null,0);
            }

            static void Forget(string name)
            {
                files.Remove(name,out var file);
                if(file.Pack==null) { file.Close(); return; }
                file.Pack.ContinueWith(done=>
                {
                    file.Close();
                    if(done.IsCompletedSuccessfully) done.Result.Dispose();
                },TaskScheduler.FromCurrentSynchronizationContext());
            }
        }
    }
}
