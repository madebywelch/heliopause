using System;
using System.Collections.Generic;
using System.IO;
using System.IO.Compression;
using UnityEngine;
using static UnityEngine.Mathf;
using Object=UnityEngine.Object;

namespace Heliopause
{
    // The pressure glove of the suit, with a joint wherever a hand has one.
    // Tools/Blender/glove.py makes the right hand and its shapes. In metres about
    // the wrist: X out of the back of the hand, Y to the thumb, Z along the fingers.
    // The left hand is the same one in a mirror.
    internal static class Glove
    {
        // Spread is made here: flat fingers and the thumb out of the way of a bar.
        internal enum Shape { Relaxed, Flat, Handle, Rope, Reach, Spread }
        internal static readonly string[] Layers={"SuitShell","SuitFlex","GlovePad","Black","Bone","DarkSteel","Orange"};
        const int Digits=5, Joints=3*Digits, Bones=3+2*Joints, Shapes=5;
        struct Bone { internal Quaternion Turn; internal Vector3 From, To; }

        static Vector3[] points, normals;
        static BoneWeight[] weights;
        static readonly int[][] faces=new int[Layers.Length][];
        static readonly Vector3[] joints=new Vector3[Joints];
        static readonly Quaternion[][] bends=new Quaternion[Shapes+1][];
        static readonly Pose[] grips=new Pose[Shapes+1];
        static readonly Mesh[] skins=new Mesh[2];
        static readonly Bone[] bones=new Bone[Bones];
        static readonly Quaternion[] mixed=new Quaternion[Joints];

        // The joint of the wrist, and what a hand in this shape is closed on.
        internal static Vector3 Wrist { get; private set; }
        internal static Pose Grip(Shape shape) { Load(); return grips[(int)shape]; }

        static void Load()
        {
            if(points!=null) return;
            var asset=Resources.Load<TextAsset>("Glove");
            if(!asset) throw new FileNotFoundException("Missing Resources/Glove.bytes. Run Tools/Blender/glove.py");
            using var packed=new MemoryStream(asset.bytes,false);
            using var gzip=new GZipStream(packed,CompressionMode.Decompress);
            using var input=new BinaryReader(new BufferedStream(gzip,1<<16));
            Vector3 Point() => new(input.ReadSingle(),input.ReadSingle(),input.ReadSingle());
            Quaternion Turn() => new(input.ReadSingle(),input.ReadSingle(),input.ReadSingle(),input.ReadSingle());
            if(input.ReadUInt32()!=0x31564c47) throw new InvalidDataException("Expected GLV1 glove");
            int count=input.ReadInt32();
            if(count is <=0 or >ushort.MaxValue || input.ReadInt32()!=Bones || input.ReadInt32()!=Shapes) throw new InvalidDataException("Unexpected glove geometry");
            var at=new Vector3[count];
            normals=new Vector3[count];
            weights=new BoneWeight[count];
            for(int i=0;i<count;i++)
            {
                at[i]=Point();
                normals[i]=Point();
                var w=new BoneWeight { boneIndex0=input.ReadByte(), boneIndex1=input.ReadByte(), weight0=input.ReadSingle() };
                w.weight1=1-w.weight0;
                weights[i]=w;
            }
            for(int i=0;i<faces.Length;i++)
            {
                faces[i]=new int[input.ReadInt32()];
                for(int k=0;k<faces[i].Length;k++) faces[i][k]=input.ReadUInt16();
            }
            for(int i=0;i<Joints;i++) joints[i]=Point();
            Wrist=Point();
            for(int s=0;s<Shapes;s++)
            {
                grips[s]=new Pose(Point(),Turn());
                bends[s]=new Quaternion[Joints];
                for(int i=0;i<Joints;i++) bends[s][i]=Turn();
            }
            grips[(int)Shape.Spread]=grips[(int)Shape.Handle];
            bends[(int)Shape.Spread]=Spread(bends);
            Resources.UnloadAsset(asset);
            points=at;
        }

        // The bare hand has joints of its own and opens for a bar the same way.
        internal static Quaternion[] Spread(Quaternion[][] bends)
        {
            var open=(Quaternion[])bends[(int)Shape.Flat].Clone();
            Array.Copy(bends[(int)Shape.Reach],Joints-3,open,Joints-3,3);
            return open;
        }

        static Quaternion Half(Quaternion q) => Quaternion.Slerp(Quaternion.identity,q,.5f);

        // Part of the way from one shape to another. The little finger closes
        // first, as it does on a real rope. cuff is the sleeve seen from the palm.
        static void Bend(Shape a,Shape b,float t,Quaternion cuff)
        {
            Load();
            for(int d=0;d<Digits;d++)
            {
                float late=d==4?.22f:.05f*(3-d), part=a==b?0:Clamp01((t-late*(1-t))/(1-late*(1-t)));
                for(int j=3*d;j<3*d+3;j++) mixed[j]=Quaternion.Slerp(bends[(int)a][j],bends[(int)b][j],part);
            }
            bones[0]=new Bone { Turn=cuff, From=Wrist, To=Wrist };
            bones[1]=new Bone { Turn=Half(cuff), From=Wrist, To=Wrist };
            bones[2]=new Bone { Turn=Quaternion.identity, From=Wrist, To=Wrist };
            for(int d=0;d<Digits;d++)
            {
                var turn=Quaternion.identity;
                var to=joints[3*d];
                for(int j=3*d;j<3*d+3;j++)
                {
                    bones[3+2*j]=new Bone { Turn=turn*Half(mixed[j]), From=joints[j], To=to };
                    turn*=mixed[j];
                    bones[4+2*j]=new Bone { Turn=turn, From=joints[j], To=to };
                    if(j<3*d+2) to+=turn*(joints[j+1]-joints[j]);
                }
            }
        }

        // Where the skin of a hand in this shape lies, seen from a point of its frame.
        internal static Vector3[] Points(Shape shape,Vector3 from) => Points(shape,from,Quaternion.identity);
        static Vector3[] Points(Shape shape,Vector3 from,Quaternion cuff)
        {
            Bend(shape,shape,0,cuff);
            var at=new Vector3[points.Length];
            for(int i=0;i<at.Length;i++)
            {
                var w=weights[i];
                ref var a=ref bones[w.boneIndex0];
                ref var b=ref bones[w.boneIndex1];
                at[i]=Vector3.LerpUnclamped(b.Turn*(points[i]-b.From)+b.To,a.Turn*(points[i]-a.From)+a.To,w.weight0)-from;
            }
            return at;
        }

        // A still copy for a tool, a stick or an arm that hangs. place moves it
        // out of the frame of the wrist, and may mirror it.
        internal static Mesh Cast(Shape shape,Quaternion cuff,Matrix4x4 place)
        {
            var (at,normal)=CastPoints(shape,cuff,place);
            var mesh=Surface("Pressure glove "+(int)shape,at,normal,1,place.determinant<0);
            mesh.UploadMeshData(true);
            return mesh;
        }

        static (Vector3[],Vector3[]) CastPoints(Shape shape,Quaternion cuff,Matrix4x4 place)
        {
            var at=Points(shape,default,cuff);
            var normal=new Vector3[points.Length];
            for(int i=0;i<at.Length;i++)
            {
                var w=weights[i];
                ref var a=ref bones[w.boneIndex0];
                ref var b=ref bones[w.boneIndex1];
                var n=Vector3.LerpUnclamped(b.Turn*normals[i],a.Turn*normals[i],w.weight0);
                at[i]=place.MultiplyPoint3x4(at[i]);
                normal[i]=place.MultiplyVector(n).normalized;
            }
            return (at,normal);
        }

        // What a cast is closed on, for the bare hand that may take its place.
        internal static Shape ShapeOf(Mesh cast) => cast && cast.name.Length>0 && cast.name[^1]-'0' is >=0 and <Shapes and var shape ? (Shape)shape : Shape.Handle;

        // Cloth and rubber are drawn from where a point lies on the open glove, so
        // nothing swims when a finger bends. SuitSurface knows it by the 2.
        static Mesh Surface(string name,Vector3[] at,Vector3[] normal,float side,bool flip)
        {
            var rest=new Vector4[points.Length];
            var out_=new Vector3[points.Length];
            for(int i=0;i<rest.Length;i++)
            {
                rest[i]=new Vector4(side*points[i].x,points[i].y,points[i].z,2);
                out_[i]=new Vector3(side*normals[i].x,normals[i].y,normals[i].z);
            }
            var mesh=new Mesh { name=name, subMeshCount=faces.Length };
            mesh.SetVertices(at);
            mesh.SetNormals(normal);
            mesh.SetUVs(0,rest);
            mesh.SetUVs(1,out_);
            for(int s=0;s<faces.Length;s++)
            {
                var face=faces[s];
                if(flip)
                {
                    face=(int[])face.Clone();
                    for(int k=0;k<face.Length;k+=3) (face[k],face[k+1])=(face[k+1],face[k]);
                }
                mesh.SetTriangles(face,s,false);
            }
            mesh.RecalculateBounds();
            return mesh;
        }

        // One submesh. Split shared edges only where the paint changes.
        // A grip is already curled. A moving finger keeps both its weights.
        internal static Mesh Crowd(byte[] paints,bool moving,bool left)
        {
            Load();
            var (at,ns)=moving?(points,normals):CastPoints(Shape.Handle,Quaternion.identity,Matrix4x4.Translate(-Grip(Shape.Handle).position));
            float side=moving && left?-1:1; // the grip's transform already mirrors it
            Vector3 Mine(Vector3 v) => new(side*v.x,v.y,v.z);
            var p=new List<Vector3>();
            var n=new List<Vector3>();
            var rest=new List<Vector3>();
            var laid=new List<Vector3>();
            var tags=new List<Vector4>();
            var triangles=new List<int>();
            var map=new int[points.Length];
            for(int layer=0;layer<faces.Length;layer++)
            {
                Array.Fill(map,-1);
                foreach(int v in faces[layer])
                {
                    if(map[v]<0)
                    {
                        map[v]=p.Count;
                        p.Add(Mine(at[v]));
                        n.Add(Mine(ns[v]));
                        rest.Add(Mine(points[v]));
                        laid.Add(Mine(normals[v]));
                        var w=weights[v];
                        tags.Add(new Vector4(w.boneIndex0,w.boneIndex1,w.weight0,paints[layer]));
                    }
                    triangles.Add(map[v]);
                }
            }
            if(left) triangles.Reverse();
            var mesh=new Mesh{name="Crowd glove",hideFlags=HideFlags.HideAndDontSave};
            mesh.SetVertices(p);
            mesh.SetNormals(n);
            mesh.SetUVs(0,tags);
            mesh.SetUVs(1,rest);
            mesh.SetUVs(2,laid);
            mesh.SetTriangles(triangles,0);
            mesh.UploadMeshData(true);
            return mesh;
        }

        // Same cuff and finger bends as Hand.Show, written straight into
        // the crowd buffer without creating a hierarchy for each glove.
        internal static void Rows(Vector4[] rows,int at,bool left,Vector3 wrist,Quaternion palm,Vector3 fore,bool bar,float shut)
        {
            float side=left?-1:1;
            var cuff=Quaternion.Inverse(palm)*fore;
            cuff.x*=side;
            Bend(bar?Shape.Spread:Shape.Reach,bar?Shape.Handle:Shape.Rope,shut,Quaternion.FromToRotation(Vector3.forward,cuff));
            Vector3 Mirror(Vector3 v) => new(side*v.x,v.y,v.z);
            var origin=wrist+fore*Wrist.z-palm*Mirror(Wrist);
            foreach(var bone in bones)
            {
                var q=bone.Turn;
                var turn=palm*(left?new Quaternion(q.x,-q.y,-q.z,q.w):q);
                var m=Matrix4x4.TRS(origin+palm*Mirror(bone.To)-turn*Mirror(bone.From),turn,Vector3.one);
                for(int k=0;k<3;k++) rows[at++]=m.GetRow(k);
            }
        }

        internal static Mesh Skin(bool left)
        {
            Load();
            ref var skin=ref skins[left?1:0];
            if(skin) return skin;
            float side=left?-1:1;
            Vector3 Mine(Vector3 p) => new(side*p.x,p.y,p.z);
            skin=Surface(left?"Left hand":"Right hand",Array.ConvertAll(points,Mine),Array.ConvertAll(normals,Mine),side,left);
            skin.hideFlags=HideFlags.HideAndDontSave;
            skin.boneWeights=weights;
            var bind=new Matrix4x4[Bones];
            Bend(Shape.Flat,Shape.Flat,0,Quaternion.identity);
            for(int i=0;i<Bones;i++) bind[i]=Matrix4x4.Translate(-Mine(bones[i].From));
            skin.bindposes=bind;
            return skin;
        }

        // Every hand of the suit as it hangs, on the part the model came with. The
        // crowd copies its people from there as well.
        internal static void Fit(Transform suit,Func<string,Material> layer,Matrix4x4 rest,List<Object> owned)
        {
            var coats=Array.ConvertAll(Layers,name=>layer(name));
            foreach(bool left in new[]{true,false})
            {
                var part=suit.Find(left?"LeftGlove":"RightGlove");
                if(!part) continue;
                var hang=Rest(left);
                var fore=new Vector3(left?.018f:-.018f,-.17f,.214f);
                var place=(rest*part.localToWorldMatrix).inverse*Matrix4x4.TRS(new Vector3(left?-.272f:.272f,.893f,.256f),hang,new Vector3(left?-1:1,1,1));
                var cuff=Quaternion.Inverse(hang)*fore;
                if(left) cuff.x=-cuff.x;
                var mesh=Cast(Shape.Relaxed,Quaternion.FromToRotation(Vector3.forward,cuff),place);
                part.GetComponent<MeshFilter>().sharedMesh=mesh;
                part.GetComponent<MeshRenderer>().sharedMaterials=coats;
                owned.Add(mesh);
            }
        }

        // How the palm lies in the axes of the wearer while the arm hangs.
        internal static Quaternion Rest(bool left)
        {
            float side=left?-1:1;
            var fingers=new Vector3(-side*.11f,-.91f,.41f);
            return Quaternion.LookRotation(fingers,Vector3.ProjectOnPlane(new Vector3(-side*.127f,.42f,.90f),fingers));
        }

        // One hand at work. It hides the hanging one for as long as it shows.
        internal sealed class Hand
        {
            const string Name="Working hand";
            readonly MeshRenderer still;
            readonly GameObject root;
            internal readonly Transform[] parts=new Transform[Bones];
            internal readonly SkinnedMeshRenderer skin;
            readonly bool left;
            readonly HeldHand held;

            internal Hand(Transform wrist,bool left)
            {
                this.left=left;
                still=wrist.GetComponentInChildren<MeshRenderer>(true);
                root=new GameObject(Name);
                root.transform.SetParent(wrist,false);
                for(int i=0;i<Bones;i++)
                {
                    parts[i]=new GameObject("Bone").transform;
                    parts[i].SetParent(root.transform,false);
                }
                skin=root.AddComponent<SkinnedMeshRenderer>();
                skin.sharedMesh=Skin(left);
                skin.sharedMaterials=still.sharedMaterials;
                skin.bones=parts;
                skin.rootBone=root.transform;
                skin.localBounds=new Bounds(new Vector3(0,0,.07f),Vector3.one*.36f);
                root.SetActive(false);
                held=HeldHand.On(root,left,true);
            }

            // A suit can be copied while its wearer is at work.
            internal static void Clear(Transform wrist)
            {
                var old=wrist.Find(Name);
                if(old) Object.Destroy(old.gameObject);
            }

            internal static bool Busy(Transform wrist)
            {
                var hand=wrist.Find(Name);
                return hand && hand.gameObject.activeSelf;
            }

            internal void Show(Vector3 joint,Quaternion palm,Vector3 forearm,Shape a,Shape b,float t)
            {
                float side=left?-1:1;
                var cuff=Quaternion.Inverse(palm)*forearm;
                cuff.x*=side;
                Bend(a,b,t,Quaternion.FromToRotation(Vector3.forward,cuff));
                (held.Open,held.Shut,held.Closed)=(a,b,t);
                root.transform.SetPositionAndRotation(joint-palm*new Vector3(side*Wrist.x,Wrist.y,Wrist.z),palm);
                for(int i=0;i<Bones;i++)
                {
                    ref var bone=ref bones[i];
                    var q=bone.Turn;
                    parts[i].SetLocalPositionAndRotation(new Vector3(side*bone.To.x,bone.To.y,bone.To.z),left?new Quaternion(q.x,-q.y,-q.z,q.w):q);
                }
                if(root.activeSelf) return;
                root.SetActive(true);
                still.forceRenderingOff=true;
            }

            internal void Hide()
            {
                if(!root.activeSelf) return;
                root.SetActive(false);
                still.forceRenderingOff=false;
            }
        }
    }
}
