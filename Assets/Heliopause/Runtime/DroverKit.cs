using System;
using System.Collections.Generic;
using System.IO;
using System.IO.Compression;
using UnityEngine;
using UnityEngine.Rendering;
using Kind=Heliopause.HullFinish.Kind;

namespace Heliopause
{
    // Meshes, finishes and hard points of the Drover, loaded once, shared by
    // every one of them and kept for the next voyage. Tools/Blender/drover.py owns all of the numbers here.
    [Unity.Scripting.LifecycleManagement.NoAutoStaticsCleanup]
    internal static class DroverKit
    {
        internal enum Part
        {
            Frame, Cockpit, Bed, Wheel, Shaft, Go, Stop, Lower, Upper, Upright, Mudguard, Damper, Rod, Coil, Tie, Rack, Gaiter, Clamps, Straps, Loose, Worn, Tyre
        }

        internal const int Head=6, Tail=7, Reverse=11, Parts=22;
        const int Shared=6, Finishes=12, Fine=45;

        // Metres on right, up and forward. A corner is measured about its axle.
        // Three of them are packed figures. Travel is droop, bump and the end of
        // the rack housing. Coil is the gaiter's length, then the seat and length
        // of the live turns. Ball is the gaiter's end and the damper's length.
        internal struct Points
        {
            internal Vector3 Hub,LowIn,LowOut,UpIn,UpOut,ShockLow,ShockTop,Tie,Rack,Pigtail,Gland,Wheel,Column,Pinion,Heel,Ankle,Clamp,Travel,Coil,Ball,Swivel;
        }
        internal static Points At;
        internal static float Lock,Rear,Ratio,Pitch,Stroke;
        internal static TrikeRelief Relief { get; private set; }
        internal static FreightCase.Stamp Union { get; private set; }
        internal static float[] Slack; // How far each level of detail strays, in millimetres.

        // One pose of the drawn corner, for the checks to hold ours against.
        internal struct Proof { internal float Rise,Steer; internal Vector3 Hub,Tie,Rack,Foot,Up,Ahead; }
        internal static Proof[] Proofs;

        // Everything that moves but the tyres is one skinned mesh, a bone to a
        // part. Forty eight parts then cost no more batches than one does. A
        // reflected part is wound the other way, so it still faces outward.
        internal static readonly (Part part,bool flip)[] Bones=Skeleton();
        const int Gear=Parts;

        static (Part,bool)[] Skeleton()
        {
            var bones=new List<(Part,bool)>();
            foreach(int end in new[]{1,-1})
                foreach(int side in new[]{-1,1})
                    for(var part=Part.Lower;part<=Part.Gaiter;part++) bones.Add((part,part==Part.Mudguard?side<0:side*end<0));
            for(int i=0;i<4;i++) bones.Add((Part.Clamps,i%2==0));
            foreach(var part in new[]{Part.Wheel,Part.Shaft,Part.Stop,Part.Go}) bones.Add((part,false));
            return bones.ToArray();
        }

        // A moving part as it was read, until it joins the others.
        struct Raw { internal byte[] Vertices; internal (int finish,int first,ushort[] indices)[] Runs; }

        // The last row is the joined running gear.
        static Mesh[,] meshes;
        internal static Mesh[] Belts { get; private set; }
        static int[,][] used;
        static Material[] own;
        static readonly float[] turns=new float[Fine+1];

        internal static void Load()
        {
            if(meshes!=null && meshes[0,0]) return;
            var asset=Resources.Load<TextAsset>("Drover");
            if(!asset) throw new FileNotFoundException("Missing Resources/Drover.bytes. Run Tools/Blender/drover.py");
            try
            {
                using var packed=new MemoryStream(asset.bytes,false);
                using var gzip=new GZipStream(packed,CompressionMode.Decompress);
                using var input=new BinaryReader(gzip);
                if(input.ReadUInt32()!=0x33565244) throw new InvalidDataException("Expected DRV3 Drover");
                Vector3 Point() => new(input.ReadSingle(),input.ReadSingle(),input.ReadSingle());
                At=new Points
                {
                    Hub=Point(),LowIn=Point(),LowOut=Point(),UpIn=Point(),UpOut=Point(),ShockLow=Point(),ShockTop=Point(),Tie=Point(),Rack=Point(),
                    Pigtail=Point(),Gland=Point(),Wheel=Point(),Column=Point(),Pinion=Point(),Heel=Point(),Ankle=Point(),Clamp=Point(),
                    Travel=Point(),Coil=Point(),Ball=Point(),Swivel=Point()
                };
                (Lock,Rear,Ratio,Pitch,Stroke)=(input.ReadSingle(),input.ReadSingle(),input.ReadSingle(),input.ReadSingle(),input.ReadSingle());
                Slack=new float[4];
                for(int i=0;i<Slack.Length;i++) Slack[i]=input.ReadSingle();
                meshes=new Mesh[Parts+1,Slack.Length];
                used=new int[Parts+1,Slack.Length][];
                Belts=new Mesh[Slack.Length];
                var raw=new Raw[Parts,Slack.Length];
                Relief=new(76,132,-1.32f,1.7f);
                for(int part=0;part<Parts;part++)
                    for(int level=0;level<Slack.Length;level++) raw[part,level]=Read(input,(Part)part,level);
                // The guards turn with the wheels, but only by a hand's width.
                foreach(int end in new[]{1,-1})
                    foreach(int side in new[]{-1,1}) Relief.Add(raw[(int)Part.Mudguard,0].Vertices,new(side*At.Hub.x,At.Hub.y,end*At.Hub.z),side);
                for(int level=0;level<Slack.Length;level++) Join(raw,level);
                Proofs=new Proof[input.ReadInt32()];
                for(int i=0;i<Proofs.Length;i++)
                {
                    var head=Point();
                    Proofs[i]=new Proof{Rise=head.x,Steer=head.y,Hub=Point(),Tie=Point(),Rack=Point(),Foot=Point(),Up=Point(),Ahead=Point()};
                }
                if(gzip.ReadByte()!=-1) throw new InvalidDataException("Unexpected trailing Drover geometry");
            }
            finally { Resources.UnloadAsset(asset); }
            for(int i=0;i<=Fine;i++) turns[i]=Search(Mathf.Lerp(-At.Travel.x,At.Travel.y,(float)i/Fine));
            Material Coat(string name,Kind kind,uint hex,float roughness,float coat=0) =>
                HullFinish.Create(name,kind,HullFinish.Place.Case,HullFinish.Rgb(hex),HullFinish.Rgb(hex),0,roughness,coat);
            own=new[]{Coat("Frame lacquer",Kind.Paint,0x31525a,.44f),Coat("Strap webbing",Kind.Cloth,0xd8661f,.85f),Coat("Seat cloth",Kind.Cloth,0x2b3136,.9f)};
            // The union on top of the life pack. The hose comes down into it.
            var casting=new FreightCasting();
            casting.Body(FreightCase.Alloy,new(0,0,-37),58,58,22,29,4);
            casting.Body(FreightCase.Steel,new(0,0,-22),47,47,12,23.5f,3);
            casting.Body(FreightCase.Lock,new(0,0,-10),52,52,15,26,4);
            casting.Body(FreightCase.Boot,new(0,0,2),39,39,14,19.5f,4);
            Union=new FreightCase.Stamp("Drover air union",casting);
            // The shader takes a slim tube for one long edge. Spare it.
            own[0].SetFloat("_Wear",.62f);
        }

        // The trike's packing, with a mesh for each level of detail. A part too
        // small to see from that far away has none.
        static Raw Read(BinaryReader input,Part part,int level)
        {
            int count=input.ReadInt32(),slots=input.ReadInt32();
            if(count==0 && slots==0 && level>0) return default;
            if(count<=0 || count>8*ushort.MaxValue || slots<=0 || slots>Finishes) throw new InvalidDataException($"Invalid {part} geometry");
            var raw=new Raw{Vertices=input.ReadBytes(count*Vertex),Runs=new (int,int,ushort[])[slots]};
            if(raw.Vertices.Length!=count*Vertex) throw new EndOfStreamException();
            for(int i=0;i<slots;i++)
            {
                int finish=input.ReadInt32(),n=input.ReadInt32(),first=input.ReadInt32();
                if(finish<0 || finish>=Finishes || n<=0 || n>600000 || n%3!=0 || first<0 || first>=count)
                    throw new InvalidDataException($"Invalid {part} finish or triangles");
                var indices=new ushort[n];
                Buffer.BlockCopy(input.ReadBytes(n*2),0,indices,0,n*2);
                raw.Runs[i]=(finish,first,indices);
            }
            // Foam needs the wishbones in their own axes as well as in the joined skin.
            bool moving=part is >Part.Bed and <Part.Straps;
            if(moving && (level!=0 || part is not (Part.Lower or Part.Upper))) return raw;
            if(part<=Part.Bed && level==0) Relief.Add(raw.Vertices,Vector3.zero);
            var mesh=Blank((int)part,level,raw.Vertices,slots);
            for(int i=0;i<slots;i++)
            {
                used[(int)part,level][i]=raw.Runs[i].finish;
                mesh.SetIndices(raw.Runs[i].indices,MeshTopology.Triangles,i,false,raw.Runs[i].first);
            }
            mesh.RecalculateBounds();
            if(part==Part.Tyre) VehicleTyre.Ready(mesh,.190f,.252f);
            else mesh.UploadMeshData(level>0);
            if(part==Part.Straps) Belts[level]=Span(raw);
            return moving ? raw : default;
        }

        const int Vertex=24; // Position and normal.
        const int Webbing=9;

        // The outer belts of both receivers, let out over the taller bed case.
        // Hooks keep their holes in the rail. Webbing lengthens, a ratchet rides up whole.
        static Mesh Span(Raw raw)
        {
            const float hook=.052f, lid=.295f, rise=.084f, ratchet=.198f;
            float apart=.5f*Mathf.Abs(VehicleSpec.Drover.Cargo[0].Z-VehicleSpec.Drover.Cargo[1].Z);
            var points=new Vector3[raw.Vertices.Length/Vertex];
            var normals=new Vector3[points.Length];
            for(int i=0;i<points.Length;i++)
            {
                Vector3 Read(int at) => new(BitConverter.ToSingle(raw.Vertices,at),BitConverter.ToSingle(raw.Vertices,at+4),BitConverter.ToSingle(raw.Vertices,at+8));
                (points[i],normals[i])=(Read(i*Vertex),Read(i*Vertex+12));
                points[i].z+=Mathf.Sign(points[i].z)*apart;
            }
            var lifted=new bool[points.Length];
            foreach(var (finish,first,indices) in raw.Runs)
                foreach(int index in indices)
                {
                    int i=first+index;
                    if(lifted[i]) continue;
                    lifted[i]=true;
                    float y=points[i].y;
                    points[i].y+=rise*Mathf.InverseLerp(hook,lid,finish==Webbing?y:y>.12f?ratchet:hook);
                }
            var mesh=new Mesh {name="Drover bed straps",vertices=points,normals=normals,subMeshCount=raw.Runs.Length};
            for(int i=0;i<raw.Runs.Length;i++) mesh.SetIndices(raw.Runs[i].indices,MeshTopology.Triangles,i,false,raw.Runs[i].first);
            mesh.RecalculateBounds();
            mesh.UploadMeshData(true);
            return mesh;
        }

        static Mesh Blank(int row,int level,byte[] vertices,int slots)
        {
            var mesh=meshes[row,level]=new Mesh{name=row==Gear?$"Drover running gear {level}":$"Drover {(Part)row} {level}"};
            used[row,level]=new int[slots];
            mesh.SetVertexBufferParams(vertices.Length/Vertex,new VertexAttributeDescriptor(VertexAttribute.Position),new VertexAttributeDescriptor(VertexAttribute.Normal));
            mesh.SetVertexBufferData(vertices,0,0,vertices.Length);
            if(row==Gear) mesh.indexFormat=IndexFormat.UInt32;
            mesh.subMeshCount=slots;
            return mesh;
        }

        static void Join(Raw[,] raw,int level)
        {
            int size=0;
            foreach(var (part,_) in Bones) size+=raw[(int)part,level].Vertices?.Length??0;
            var vertices=new byte[size];
            var weights=new BoneWeight[size/Vertex];
            var runs=new List<int>[Finishes];
            int at=0;
            for(int bone=0;bone<Bones.Length;bone++)
            {
                var (part,flip)=Bones[bone];
                var one=raw[(int)part,level];
                if(one.Vertices==null) continue;
                Buffer.BlockCopy(one.Vertices,0,vertices,at*Vertex,one.Vertices.Length);
                for(int i=0;i<one.Vertices.Length/Vertex;i++) weights[at+i]=new BoneWeight{boneIndex0=bone,weight0=1};
                foreach(var (finish,first,indices) in one.Runs)
                {
                    var run=runs[finish]??=new List<int>();
                    for(int i=0;i<indices.Length;i+=3)
                    {
                        int a=flip?2:1;
                        run.Add(at+first+indices[i]);
                        run.Add(at+first+indices[i+a]);
                        run.Add(at+first+indices[i+3-a]);
                    }
                }
                at+=one.Vertices.Length/Vertex;
            }
            var mesh=Blank(Gear,level,vertices,Array.FindAll(runs,run=>run!=null).Length);
            int slot=0;
            for(int finish=0;finish<Finishes;finish++)
            {
                if(runs[finish]==null) continue;
                used[Gear,level][slot]=finish;
                mesh.SetIndices(runs[finish],MeshTopology.Triangles,slot++,false);
            }
            // Vertices stay in the frame of their own bone.
            mesh.boneWeights=weights;
            var binds=new Matrix4x4[Bones.Length];
            Array.Fill(binds,Matrix4x4.identity);
            mesh.bindposes=binds;
            mesh.UploadMeshData(true);
        }

        // No part means the joined running gear.
        internal static Mesh Shape(Part? part,int level) => meshes[(int?)part??Gear,level];

        // Lamps light up one vehicle at a time, so each brings its own lenses.
        internal static Material[] Coats(Part? part,int level,Material head,Material tail,Material reverse)
        {
            var finish=used[(int?)part??Gear,level];
            if(finish==null) return null;
            var coats=new Material[finish.Length];
            for(int i=0;i<coats.Length;i++)
                coats[i]=finish[i] switch { <Shared=>FreightCase.Palette[finish[i]], Head=>head, Tail=>tail, Reverse=>reverse, _=>own[finish[i]-8] };
            return coats;
        }

        // Where everything in one corner stands when its hub has risen and its
        // wheel is turned. The arms swing about pins that run fore and aft.
        internal struct Corner
        {
            internal float Lower,Upper; // Degrees from the drawing.
            internal Vector3 Low,Hub,Tie,Rack,Foot;
            internal Quaternion Knuckle;
        }

        static Vector2 Swing(Vector2 arm,float angle)
        {
            float c=Mathf.Cos(angle),s=Mathf.Sin(angle);
            return new(arm.x*c-arm.y*s,arm.x*s+arm.y*c);
        }

        static float Angle(Vector2 v) => Mathf.Atan2(v.y,v.x);

        // Two circles meet at the upper ball.
        static (Vector2 low,Vector2 high,float tilt) Link(float turn)
        {
            Vector2 low=(Vector2)At.LowIn+Swing(At.LowOut-At.LowIn,turn), span=low-(Vector2)At.UpIn;
            float b=Vector2.SqrMagnitude(At.UpOut-At.UpIn), c=Vector2.SqrMagnitude(At.UpOut-At.LowOut), d=span.magnitude, k=(b-c+d*d)/(2*d);
            var axis=span/d;
            var high=(Vector2)At.UpIn+axis*k+new Vector2(-axis.y,axis.x)*Mathf.Sqrt(b-k*k);
            return (low,high,Angle(high-low)-Angle(At.UpOut-At.LowOut));
        }

        static float Search(float rise)
        {
            float lo=-1,hi=1;
            for(int i=0;i<40;i++)
            {
                float mid=(lo+hi)*.5f;
                var (low,_,tilt)=Link(mid);
                if((low+Swing(new Vector2(At.Hub.x,At.Hub.y)-(Vector2)At.LowOut,tilt)).y<At.Hub.y+rise) lo=mid;
                else hi=mid;
            }
            return (lo+hi)*.5f;
        }

        internal static Corner Solve(float rise,float steer)
        {
            float t=Mathf.Clamp(Mathf.InverseLerp(-At.Travel.x,At.Travel.y,rise),0,1)*Fine;
            int i=Mathf.Min((int)t,Fine-1);
            float turn=Mathf.Lerp(turns[i],turns[i+1],t-i);
            var (low,high,tilt)=Link(turn);
            var knuckle=Quaternion.AngleAxis(steer,high-low)*Quaternion.Euler(0,0,tilt*Mathf.Rad2Deg);
            Vector3 Held(Vector3 p) => (Vector3)low+knuckle*(p-At.LowOut);
            var tie=Held(At.Tie);
            // The rack slides until the tie rod has its cut length again.
            float dy=tie.y-At.Rack.y,dz=tie.z-At.Rack.z;
            return new Corner
            {
                Lower=turn*Mathf.Rad2Deg, Upper=(Angle(high-(Vector2)At.UpIn)-Angle(At.UpOut-At.UpIn))*Mathf.Rad2Deg,
                Low=low, Knuckle=knuckle, Hub=Held(new(At.Hub.x,At.Hub.y,0)), Tie=tie, Foot=At.LowIn+(Vector3)Swing(At.ShockLow-At.LowIn,turn),
                Rack=new(tie.x-Mathf.Sqrt((At.Tie-At.Rack).sqrMagnitude-dy*dy-dz*dz),At.Rack.y,At.Rack.z)
            };
        }
    }
}
