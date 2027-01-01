using System;
using System.Collections.Generic;
using System.IO;
using System.IO.Compression;
using UnityEngine;
using UnityEngine.Rendering;
using static UnityEngine.Mathf;
using Object=UnityEngine.Object;

namespace Heliopause
{
    // The man under the suit as Tools/Blender/man.py made him: his meshes, his
    // joints, and how his fingers close in each shape of the glove. Metres, X to
    // his right, Z ahead, soles at zero, arms held away from the body.
    internal sealed class ManModel
    {
        internal const int Bones=5+2*Side, Side=24, Digits=5;
        // Of the trunk, then of either side counted from its own first bone.
        internal const int Pelvis=0, Loin=1, Chest=2, Neck=3, Head=4;
        internal const int Collar=0, Upper=1, Fore=2, Roll=3, Hand=4, Finger=5, Thigh=20, Shin=21, Foot=22, Toes=23;
        internal static int Of(int side,int bone) => 5+(side<0?0:Side)+bone;

        internal sealed class Part
        {
            internal string Name;
            internal Vector3[] At, Normal;
            internal Vector4[] Lean, Place, Rest, RestNormal;
            internal BoneWeight[] Weights;
            internal int[] Faces;
        }

        static ManModel shared;
        internal readonly Vector3[] Pivot=new Vector3[Bones];
        // The hand of the right side: its axes as it was modelled, and its wrist, in the frame of the glove.
        internal readonly Quaternion Palm;
        internal readonly Vector3 Wrist;
        // The three joints of each finger in that frame, thumb last.
        internal readonly Vector3[] Joints=new Vector3[3*Digits];
        readonly Quaternion[][] bends;
        // First as seen close by, then from some way off. Head and body, because no eye sees its own head.
        readonly Part[][] heads=new Part[2][], bodies=new Part[2][];
        readonly Mesh[] headMesh=new Mesh[2], bodyMesh=new Mesh[2], armMesh=new Mesh[2], handMesh=new Mesh[2];
        readonly Material[] paints;

        internal static ManModel Get() => shared??=new ManModel();

        ManModel()
        {
            var asset=Resources.Load<TextAsset>("Man");
            if(!asset) throw new FileNotFoundException("Missing Resources/Man.bytes. Run Tools/Blender/man.py");
            using var gzip=new GZipStream(new MemoryStream(asset.bytes,false),CompressionMode.Decompress);
            using var input=new BinaryReader(new BufferedStream(gzip,1<<16));
            Resources.UnloadAsset(asset);
            string Name() => System.Text.Encoding.ASCII.GetString(input.ReadBytes(input.ReadByte()));
            Vector3 Point() => new(input.ReadSingle(),input.ReadSingle(),input.ReadSingle());
            Vector4 Four() => new(input.ReadSingle(),input.ReadSingle(),input.ReadSingle(),input.ReadSingle());
            Quaternion Turn() => new(input.ReadSingle(),input.ReadSingle(),input.ReadSingle(),input.ReadSingle());
            if(input.ReadUInt32()!=0x314e414d || input.ReadInt32()!=Bones) throw new InvalidDataException("Expected MAN1 man");
            for(int i=0;i<Bones;i++) { Name(); Pivot[i]=Point(); }
            for(int i=0;i<12;i++) Point();
            Palm=Turn();
            Wrist=Point();
            var back=Quaternion.Inverse(Palm);
            for(int i=0;i<Joints.Length;i++) Joints[i]=back*(Pivot[Of(1,Finger+i)]-Pivot[Of(1,Hand)])+Wrist;
            int shapes=input.ReadInt32();
            bends=new Quaternion[shapes+1][];
            for(int s=0;s<shapes;s++)
            {
                bends[s]=new Quaternion[Joints.Length];
                for(int i=0;i<Joints.Length;i++) bends[s][i]=Turn();
            }
            bends[(int)Glove.Shape.Spread]=Glove.Spread(bends);
            for(int level=input.ReadInt32()-1, l=0;l<=level;l++)
                for(int k=0;k<2;k++)
                {
                    bool head=Name()=="Head";
                    var parts=new Part[input.ReadInt32()];
                    for(int p=0;p<parts.Length;p++) parts[p]=Read();
                    (head?heads:bodies)[l]=parts;
                }

            Part Read()
            {
                var part=new Part { Name=Name() };
                int count=input.ReadInt32(), corners=input.ReadInt32(), size=input.ReadInt32();
                if(count is <=0 or >200000 || corners is <=0 or >600000 || size is not (2 or 4)) throw new InvalidDataException("Unexpected geometry of the man");
                part.At=new Vector3[count];
                part.Normal=new Vector3[count];
                part.Lean=new Vector4[count];
                part.Place=new Vector4[count];
                part.Rest=new Vector4[count];
                part.RestNormal=new Vector4[count];
                part.Weights=new BoneWeight[count];
                part.Faces=new int[corners];
                for(int i=0;i<count;i++)
                {
                    part.At[i]=Point();
                    part.Normal[i]=Point();
                    part.Lean[i]=Four();
                    float u=input.ReadSingle(), v=input.ReadSingle();
                    var more=Four();
                    part.Place[i]=new Vector4(u,v,more.x,more.y);
                    part.Rest[i]=new Vector4(part.At[i].x,part.At[i].y,part.At[i].z,more.z);
                    part.RestNormal[i]=new Vector4(part.Normal[i].x,part.Normal[i].y,part.Normal[i].z,more.w);
                    var w=new BoneWeight { boneIndex0=input.ReadByte(), boneIndex1=input.ReadByte(), boneIndex2=input.ReadByte(), boneIndex3=input.ReadByte() };
                    (w.weight0,w.weight1,w.weight2,w.weight3)=(input.ReadSingle(),input.ReadSingle(),input.ReadSingle(),input.ReadSingle());
                    part.Weights[i]=w;
                }
                for(int i=0;i<corners;i++) part.Faces[i]=size==2?input.ReadUInt16():input.ReadInt32();
                return part;
            }

            var shader=Resources.Load<Shader>("Man");
            Texture skin=Resources.Load<Texture2D>("ManSkin"), fringe=Resources.Load<Texture2D>("ManLashes");
            Material Paint(string name,int layer,Color32 color,float smooth)
            {
                var paint=new Material(shader) { name=name, hideFlags=HideFlags.HideAndDontSave };
                paint.SetFloat("_Layer",layer);
                paint.SetFloat("_Kind",layer is 1 or 2?0:4);
                paint.SetColor("_BaseColor",color);
                paint.SetFloat("_Smoothness",smooth);
                paint.SetTexture("_Skin",skin);
                paint.SetTexture("_Fringe",fringe);
                if(layer is 4 or 5) paint.renderQueue=(int)RenderQueue.AlphaTest;
                return paint;
            }
            paints=new[]
            {
                Paint("Body",0,new Color32(176,128,104,255),.40f), Paint("Shirt",1,new Color32(112,116,120,255),.16f),
                Paint("Shorts",1,new Color32(62,66,71,255),.18f), Paint("Socks",2,new Color32(46,49,54,255),.12f),
                Paint("Eyes",3,new Color32(92,58,34,255),.90f), Paint("Hair",4,new Color32(34,26,21,255),.38f), Paint("Fringe",5,new Color32(24,18,15,255),.3f)
            };
        }

        Material Coat(Part part) => Array.Find(paints,m=>m.name==part.Name);
        internal Material[] Coats(bool head) => Array.ConvertAll((head?heads:bodies)[0],Coat);
        internal Material[] Skin => skinned??=new[]{paints[0]};
        Material[] skinned;

        internal Mesh Shape(bool head,int level)
        {
            ref var mesh=ref (head?headMesh:bodyMesh)[level];
            return mesh?mesh:mesh=Sew(head?"Head of the man":"The man",(head?heads:bodies)[level],Matrix4x4.identity,true);
        }

        // One forearm with its hand, for the moments when only that much of the suit is off.
        // Out of a sleeve comes the hand with the end of the forearm, clear of the cloth at the elbow.
        internal Mesh Arm(int side,bool cuffed=false)
        {
            ref var mesh=ref (cuffed?handMesh:armMesh)[side<0?0:1];
            if(mesh) return mesh;
            var skin=bodies[0][0];
            int low=Of(side,Fore), high=Of(side,Finger+14);
            var elbow=Pivot[low];
            var along=(Pivot[Of(side,Hand)]-elbow).normalized;
            bool Out(int i) => !cuffed || Vector3.Dot(skin.At[i]-elbow,along)>.15f;
            var faces=new List<int>();
            for(int i=0;i<skin.Faces.Length;i+=3)
            {
                var w=skin.Weights[skin.Faces[i]];
                if(w.boneIndex0>=low && w.boneIndex0<=high && Out(skin.Faces[i]) && Out(skin.Faces[i+1]) && Out(skin.Faces[i+2])) for(int k=0;k<3;k++) faces.Add(skin.Faces[i+k]);
            }
            return mesh=Sew("Arm of the man",new[]{new Part { Name="Body", At=skin.At, Normal=skin.Normal, Lean=skin.Lean, Place=skin.Place,
                Rest=skin.Rest, RestNormal=skin.RestNormal, Weights=skin.Weights, Faces=faces.ToArray() }},Matrix4x4.identity,true);
        }

        // The neck on the suit sits lower than the one on the bare figure.
        internal static readonly Vector3 Fitted=new(0,-.062f,-.034f);
        internal Mesh Face(Matrix4x4 to,out Material[] coats)
        {
            coats=Coats(true);
            return Sew("Face",heads[0],to*Matrix4x4.Translate(Fitted),false);
        }

        // One cap instead of the close-up hair shells. Keep the lash cutout.
        Part[] CrowdHead() => new[]{heads[1][0],heads[1][1],heads[1][2],heads[0][3]};
        internal Mesh CrowdFace(Matrix4x4 to) =>
            Sew("Crowd face",CrowdHead(),to*Matrix4x4.Translate(Fitted),false);

        static Mesh Sew(string name,Part[] parts,Matrix4x4 place,bool jointed)
        {
            int count=0;
            foreach(var part in parts) count+=part.At.Length;
            var at=new List<Vector3>(count);
            var normal=new List<Vector3>(count);
            var lean=new List<Vector4>(count);
            var uv=new List<Vector4>(count);
            var rest=new List<Vector4>(count);
            var restNormal=new List<Vector4>(count);
            var weights=new List<BoneWeight>(count);
            foreach(var part in parts)
            {
                for(int i=0;i<part.At.Length;i++)
                {
                    var point=part.At[i];
                    // The fitted face includes the top of the shoulders. Tuck
                    // that flare into the neck seal so a nod clears its rim.
                    if(!jointed)
                    {
                        float taper=SmoothStep(.77f,1,InverseLerp(1.43f,1.49f,point.y+Fitted.y));
                        point.x*=taper;
                        point.z=(point.z+Fitted.z)*taper-Fitted.z;
                    }
                    at.Add(place.MultiplyPoint3x4(point));
                    normal.Add(place.MultiplyVector(part.Normal[i]).normalized);
                    var l=place.MultiplyVector(part.Lean[i]).normalized;
                    lean.Add(new Vector4(l.x,l.y,l.z,part.Lean[i].w));
                }
                uv.AddRange(part.Place);
                rest.AddRange(part.Rest);
                restNormal.AddRange(part.RestNormal);
                weights.AddRange(part.Weights);
            }
            var mesh=new Mesh { name=name, hideFlags=HideFlags.HideAndDontSave, subMeshCount=parts.Length,
                indexFormat=count>ushort.MaxValue?IndexFormat.UInt32:IndexFormat.UInt16 };
            mesh.SetVertices(at);
            mesh.SetNormals(normal);
            mesh.SetTangents(lean);
            mesh.SetUVs(0,uv);
            mesh.SetUVs(1,rest);
            mesh.SetUVs(2,restNormal);
            bool flip=place.determinant<0;
            for(int s=0, first=0;s<parts.Length;first+=parts[s].At.Length,s++)
            {
                var faces=parts[s].Faces;
                if(flip)
                {
                    faces=(int[])faces.Clone();
                    for(int k=0;k<faces.Length;k+=3) (faces[k],faces[k+1])=(faces[k+1],faces[k]);
                }
                mesh.SetTriangles(faces,s,false,first);
            }
            if(jointed)
            {
                mesh.boneWeights=weights.ToArray();
                mesh.bindposes=Array.ConvertAll(Get().Pivot,p=>Matrix4x4.Translate(-p));
            }
            mesh.RecalculateBounds();
            mesh.UploadMeshData(true);
            return mesh;
        }

        // Every joint of a hand, part of the way from one shape to another. The little finger closes first.
        internal void Close(Glove.Shape a,Glove.Shape b,float t,Quaternion[] to)
        {
            for(int d=0;d<Digits;d++)
            {
                float late=d==4?.22f:.05f*(3-d), part=a==b?0:Clamp01((t-late*(1-t))/(1-late*(1-t)));
                for(int j=3*d;j<3*d+3;j++) to[j]=Quaternion.Slerp(bends[(int)a][j],bends[(int)b][j],part);
            }
        }

        // A relaxed hand with each finger its own part of the way to flat.
        internal void Flatten(float[] part,Quaternion[] to)
        {
            for(int j=0;j<to.Length;j++) to[j]=Quaternion.Slerp(bends[(int)Glove.Shape.Relaxed][j],bends[(int)Glove.Shape.Flat][j],part[j/3]);
        }

        // Far shapes frozen in one pose, a piece for each bone of the crowd.
        internal IEnumerable<(Mesh mesh,int bone,Material[] coats)> Pieces(Pose[] bones,Func<int,int> owner,bool clothes=false)
        {
            var parts=clothes?new List<Part>{bodies[1][0]}:new List<Part>(bodies[1]);
            parts.AddRange(CrowdHead());
            foreach(var part in parts)
            {
                var at=new Vector3[part.At.Length];
                var normal=new Vector3[at.Length];
                for(int i=0;i<at.Length;i++)
                {
                    var w=part.Weights[i];
                    void Add(int b,float share)
                    {
                        if(share<=0) return;
                        at[i]+=share*(bones[b].rotation*(part.At[i]-Pivot[b])+bones[b].position);
                        normal[i]+=share*(bones[b].rotation*part.Normal[i]);
                    }
                    Add(w.boneIndex0,w.weight0);
                    Add(w.boneIndex1,w.weight1);
                    Add(w.boneIndex2,w.weight2);
                    Add(w.boneIndex3,w.weight3);
                    normal[i].Normalize();
                    // Coarse shapes would let the shorts show through the shirt.
                    if(part.Name=="Shirt") at[i]+=.007f*normal[i];
                }
                var pieces=new Dictionary<int,List<int>>();
                for(int i=0;i<part.Faces.Length;i+=3)
                {
                    int joint=part.Weights[part.Faces[i]].boneIndex0;
                    // As in Arm, leave just enough forearm to fill the cuff.
                    if(clothes && part==bodies[1][0])
                    {
                        int low=Of(joint<Of(1,Collar)?-1:1,Fore);
                        if(joint<low || joint>low+Finger+14-Fore) continue;
                        var along=(Pivot[low+Hand-Fore]-Pivot[low]).normalized;
                        bool Inside(int v) => Vector3.Dot(part.At[v]-Pivot[low],along)<=.15f;
                        if(Inside(part.Faces[i]) || Inside(part.Faces[i+1]) || Inside(part.Faces[i+2])) continue;
                    }
                    int bone=owner(joint);
                    if(!pieces.TryGetValue(bone,out var faces)) pieces[bone]=faces=new List<int>();
                    for(int k=0;k<3;k++) faces.Add(part.Faces[i+k]);
                }
                foreach(var (bone,faces) in pieces)
                {
                    var mesh=new Mesh { name=part.Name, hideFlags=HideFlags.HideAndDontSave };
                    mesh.SetVertices(at);
                    mesh.SetNormals(normal);
                    if(bone==SuitPose.Helmet) mesh.SetUVs(0,part.Place);
                    mesh.SetTriangles(faces,0);
                    yield return (mesh,bone,new[]{Coat(part)});
                }
            }
        }
    }
}
