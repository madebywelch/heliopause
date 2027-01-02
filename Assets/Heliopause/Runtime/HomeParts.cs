using System;
using System.IO;
using System.IO.Compression;
using UnityEngine;
using UnityEngine.Rendering;
using Kind=Heliopause.HullFinish.Kind;
using Object=UnityEngine.Object;

namespace Heliopause
{
    // Meshes and finishes shared by every home. Tools/Blender/home.py writes
    // the parts in this order, each at three levels of detail.
    [Unity.Scripting.LifecycleManagement.NoAutoStaticsCleanup] // Loaded once and shared by every home.
    internal static class HomeParts
    {
        internal enum Part
        {
            Deck, Wall, Window, Door, Leaf, Roof, FieldFloor, FieldWall, FieldRoof, FieldDoor, FieldLeaf,
            Rim, Node, Post, FieldRim, FieldPost, Leg, Pad, Step, Stringer, Handrail, Stanchion,
            Lamp, Locker, AirUnit, Panel, Pane, LeafGlass, FieldGlow, Lens,
            Solar, SolarFace, Turbine, Rotor, Battery, Light, PowerPost, Lever, Plug, Dock,
            Press, Ram, Bale, Bunk, Table, Chair, Shelf, Eave, EaveCorner, Downpipe, Cowl, Hatch,
            // The large solar array, in the order of HomeArray.
            ArrayBase, ArrayMid, ArrayInner, ArrayHead, ArrayCollar, ArrayStay, ArrayRod, ArrayLeg, ArrayJack,
            ArrayHalf, ArrayRow, ArrayNear, ArrayOver, ArrayOuter, ArraySpar, ArrayTip,
            // Outside a door that leads into the open.
            DoorRim,
            // Light steel, made by HomeSteel when the parts are loaded.
            FrameDeck, FrameWall, FrameWindow, FrameDoor, FrameRoof, FrameRim,
            // Its likeness, for the wheel and the place it is to stand on.
            Furnace, Printer,
            // For the wheel and the preview. SuitCloset draws the real one.
            Closet,
            // The posts that two robots back up to, the left one alone, and one plate of a pad.
            Charger, OneBay, Slab,
            // Its outline alone, for the preview.
            Robot, Bin, Litter, Humus, OilTank, SandBed, PeatBed, Rip,
            // Rods and Rime are drawn over the heater and the cooler while they run.
            Heater, Rods, Cooler, Rime, Outlet, Thermometer, FieldSkirt, ToolRack, SuitStand,
            Digit0, Digit1, Digit2, Digit3, Digit4, Digit5, Digit6, Digit7, Digit8, Digit9
        }
        internal const int Count=(int)Part.Digit9+1, Sculpted=(int)Part.DoorRim+1, Levels=3;
        static readonly uint[] Coats={ 0xc9bea6, 0x8c5d42, 0x555f63, 0x5d6345 };
        internal const bool BootPath=true;
        const int Gasket=0, Tread=7;
        const int Laminate=8, Glow=10, Glass=11, Entrance=18, Finishes=20;
        internal static readonly Color Warm=new(1,.81f,.58f);

        // One submesh in all opaque finishes. The number of each finish lies in
        // the second texture coordinate and the shader looks it up.
        static readonly Mesh[] models=new Mesh[Count*Levels];
        // The middle level again, one submesh for each finish, to draw pictures from.
        static readonly (Mesh mesh,Material[] finish)[] drawings=new (Mesh,Material[])[Count];
        // Plain leaves, or one submesh of the coarsest level, cast the shadow.
        static readonly Mesh[] casters=new Mesh[Count];
        static Material[] finishes;
        internal static Material Solid { get; private set; }
        internal static Material Pane => finishes[Glass];
        static Texture2D frost;
        internal static void PrepareFrost()
        {
            if(frost) return;
            frost=FrostPicture(1,11);
            Pane.SetTexture("_HomeFrost",frost);
        }

        // Ferns of ice that grow in from the frame, and a breath of white between them.
        internal static Texture2D FrostPicture(float cover,int seed)
        {
            const int n=1024;
            var ice=new float[n*n];
            var random=new System.Random(seed);
            float R(float a,float b) => Mathf.Lerp(a,b,(float)random.NextDouble());
            void Dab(float x,float y,float wide,float much)
            {
                int r=Mathf.CeilToInt(wide+1);
                for(int j=-r;j<=r;j++) for(int i=-r;i<=r;i++)
                {
                    int u=(int)x+i,v=(int)y+j;
                    if(u<0 || v<0 || u>=n || v>=n) continue;
                    float d=new Vector2(u-x,v-y).magnitude;
                    ice[v*n+u]=Mathf.Max(ice[v*n+u],much*Mathf.Clamp01(wide+.7f-d));
                }
            }
            void Grow(Vector2 p,float a,float length,int order)
            {
                float next=R(4,12),bend=R(-.008f,.008f);
                int hand=random.Next(2)*2-1;
                for(float t=0;t<length;t+=1.5f)
                {
                    float left=1-t/length;
                    a+=R(-.03f,.03f)+bend;
                    p+=new Vector2(Mathf.Cos(a),Mathf.Sin(a))*1.5f;
                    Dab(p.x,p.y,.2f+1.1f*left/(order+1),.25f+.5f*left);
                    if(order>=2 || t<next) continue;
                    next=t+R(5,13)*(order==0?1.2f:.8f);
                    hand=-hand;
                    Grow(p,a+hand*R(.7f,1.15f),length*R(.18f,.42f)*left,order+1);
                }
            }
            for(int i=0;i<150;i++)
            {
                float along=R(0,n);
                int side=random.Next(4);
                // More of it below, where the cold air lies.
                if(side==1 && random.Next(3)>0) side=0;
                var p=side switch {0=>new Vector2(along,0),1=>new(along,n),2=>new(0,along),_=>new(n,along)};
                float a=side switch {0=>Mathf.PI/2,1=>-Mathf.PI/2,2=>0,_=>Mathf.PI}+R(-.6f,.6f);
                // Thick in the corners, thin in the middle of each side.
                float corner=Mathf.Abs(along/n*2-1);
                Grow(p,a,R(60,330)*cover*(.22f+.95f*corner*corner),0);
            }
            var pixels=new Color32[n*n];
            for(int y=0;y<n;y++) for(int x=0;x<n;x++)
            {
                float u=Mathf.Min(x,n-1-x)/(float)n,v=Mathf.Min(y*.8f,n-1-y)/n,edge=Mathf.Min(Mathf.Min(u,v)*2.6f,(u+v)*.62f);
                float haze=Mathf.Clamp01(1-edge/(.20f*cover)+.8f*(Mathf.PerlinNoise(x*.012f,y*.012f)-.5f));
                float a=Mathf.Clamp01(.40f*haze*haze+ice[y*n+x]*.8f);
                pixels[y*n+x]=new Color32(232,243,250,(byte)(a*255));
            }
            var picture=new Texture2D(n,n,TextureFormat.RGBA32,true){wrapMode=TextureWrapMode.Clamp,anisoLevel=4};
            picture.SetPixels32(pixels);
            picture.Apply(true,true);
            return picture;
        }
        internal static Material[] Finish => finishes;
        internal static Material Ghost { get; private set; }
        internal static Material Caster { get; private set; }
        // Lies on the bars of a steel floor and takes over where they are too fine for the screen.
        internal static Material Grating { get; private set; }
        internal static Mesh Plate { get; private set; }

        internal static Mesh Of(Part part,int level) => models[(int)part*Levels+level];
        internal static (Mesh mesh,Material[] finish) Drawing(Part part) => drawings[(int)part];
        internal static Mesh Shade(Part part) => casters[(int)part];
        internal static bool IsDigit(Part part) => part>=Part.Digit0 && part<=Part.Digit9;
        internal static bool Lit(Part part) => part is Part.FieldGlow or Part.Lens;
        // Shown only while the machine that carries it runs.
        internal static bool Running(Part part) => part is Part.Rods or Part.Rime;
        internal static bool Clear(Part part) => part is Part.Pane or Part.LeafGlass;

        internal static Part Of(HomeKind kind) => kind switch
        {
            HomeKind.Deck=>Part.Deck, HomeKind.Wall=>Part.Wall, HomeKind.Window=>Part.Window, HomeKind.Door=>Part.Door,
            HomeKind.Roof=>Part.Roof, HomeKind.Steps=>Part.Step, HomeKind.FieldFloor=>Part.FieldFloor, HomeKind.FieldWall=>Part.FieldWall,
            HomeKind.FieldRoof=>Part.FieldRoof, HomeKind.FieldDoor=>Part.FieldDoor, HomeKind.Lamp=>Part.Lamp,
            HomeKind.SandBed=>Part.SandBed, HomeKind.PeatBed=>Part.PeatBed,
            HomeKind.Compost=>Part.Bin, HomeKind.OilTank=>Part.OilTank, HomeKind.Locker=>Part.Locker, HomeKind.AirUnit=>Part.AirUnit, HomeKind.Panel=>Part.Panel,
            HomeKind.Heater=>Part.Heater, HomeKind.Cooler=>Part.Cooler, HomeKind.Thermometer=>Part.Thermometer,
            HomeKind.SolarArray=>Part.ArrayBase, HomeKind.Solar=>Part.Solar, HomeKind.Turbine=>Part.Turbine, HomeKind.Battery=>Part.Battery, HomeKind.PowerPost=>Part.PowerPost,
            HomeKind.Dock=>Part.Dock, HomeKind.Press=>Part.Press, HomeKind.Bunk=>Part.Bunk, HomeKind.Table=>Part.Table,
            HomeKind.Chair=>Part.Chair, HomeKind.Shelf=>Part.Shelf, HomeKind.Furnace=>Part.Furnace, HomeKind.Printer=>Part.Printer, HomeKind.Closet=>Part.Closet, HomeKind.SuitStand=>Part.SuitStand, HomeKind.Charger=>Part.Charger, HomeKind.Greenhouse=>Part.Window, HomeKind.Pad=>Part.Slab,
            _=>throw new ArgumentOutOfRangeException(nameof(kind))
        };

        internal static Part Of(in HomeFitting f) => f.Solo?Part.OneBay:Of(f.Kind);
        internal static Part Of(in HomePart part) => !part.Framed?Of(part.Kind):part.Kind switch
        {
            HomeKind.Deck=>Part.FrameDeck, HomeKind.Wall=>Part.FrameWall, HomeKind.Window=>Part.FrameWindow, HomeKind.Door=>Part.FrameDoor, _=>Part.FrameRoof
        };

        // Layers of blocks that stand for the stock of a home.
        internal static int Heap(int kg) => Mathf.Clamp((kg+79)/80,0,12);

        static Material Surface(string name,Kind kind,uint low,uint high,float rough)
        {
            var m=HullFinish.Create(name,kind,HullFinish.Place.Home,HullFinish.Rgb(low),HullFinish.Rgb(high),0,rough,0);
            // Even low wear can chip through the paint where the grunge map peaks.
            m.SetFloat("_Wear",0);
            m.enableInstancing=true;
            return m;
        }

        static void WriteFinish(Vector4[] table,int i,Material m,float glow,float cloth)
        {
            Vector4 low=m.GetColor("_BaseColor").linear, high=m.GetColor("_Tint").linear;
            low.w=m.GetFloat("_Metallic");
            high.w=m.GetFloat("_Smoothness");
            table[4*i]=low;
            table[4*i+1]=high;
            table[4*i+2]=new Vector4(m.GetFloat("_Grain"),m.GetFloat("_Pitch"),m.GetFloat("_Relief"),m.GetFloat("_Wear"));
            table[4*i+3]=new Vector4(m.GetFloat("_Soil"),m.GetFloat("_Deck"),glow,cloth);
        }

        // Freight castings have a separate material per submesh. UV.y is zero,
        // so give each copy its own row zero without touching the global table.
        internal static Material Hardware(Material source,bool clean)
        {
            var m=new Material(source) { enableInstancing=true };
            if(!m.HasProperty("_Grain")) return m; // URP Lit lens.
            if(clean) m.SetFloat("_Wear",0);
            var table=new Vector4[4*Finishes];
            WriteFinish(table,0,m,0,-1);
            m.SetVectorArray("_HomeFinish",table);
            return m;
        }

        internal static void Load()
        {
            if(finishes!=null) return;
            var asset=Resources.Load<TextAsset>("Home");
            if(!asset) throw new FileNotFoundException("Missing Resources/Home.bytes. Run Tools/Blender/home.py");
            Material Lamp(string name,float glow)
            {
                var m=Surface(name,Kind.Glaze,0xf4e4c6,0xf4e4c6,.5f);
                m.SetColor("_EmissionColor",Warm*glow);
                return m;
            }
            Solid=Surface("Home",Kind.Paint,0xffffff,0xffffff,.5f);
            // Only the far side casts, a finger's breadth behind the lit skin.
            Caster=Surface("Home shadow",Kind.Rubber,0,0,1);
            Caster.SetFloat("_Cull",1);
            Ghost=new Material(Resources.Load<Shader>("HomeGhost")){name="Home preview",enableInstancing=true};
            Grating=new Material(Resources.Load<Shader>("HomeGrating")){name="Home grating",enableInstancing=true};
            finishes=new Material[Finishes]{
                Surface("Home gasket",Kind.Rubber,0x24282a,0x24282a,.6f),
                Surface("Home frame",Kind.Metal,0x86857f,0x86857f,.5f),
                Surface("Home cassette",Kind.Paint,0xc9bea6,0xc9bea6,.56f),
                Surface("Home latch",Kind.Paint,0xc9642a,0xc9642a,.5f),
                Surface("Home fastener",Kind.Metal,0xa9b0b2,0xa9b0b2,.46f),
                Surface("Home core",Kind.Rubber,0x1a1f22,0x1a1f22,.7f),
                Surface("Home liner",Kind.Paint,0xb9b09d,0xb9b09d,.62f),
                Surface("Home tread",Kind.Grit,0x565b5b,0x565b5b,.7f),
                Surface("Shelter laminate",Kind.Cloth,0xb8a883,0xd6c9aa,.8f),
                Surface("Shelter lining",Kind.Cloth,0xa38f69,0xbfae8a,.84f),
                Lamp("Home lamp",7),
                new Material(Resources.Load<Shader>("HomeGlass")){name="Home glazing",enableInstancing=true},
                Surface("Home screen",Kind.Glaze,0x0b1316,0x0b1316,.3f),
                // Deep blue solar cells over the dark backsheet.
                Surface("Home cells",Kind.Rubber,0x1c4895,0x1c4895,.42f),
                Surface("Sand",Kind.Grit,0xb87f4c,0xd7a773,.9f),
                Surface("Peat",Kind.Grit,0x2b211a,0x58432d,.9f),
                Surface("Rime",Kind.Grit,0xe6eef2,0xf4f8fa,.8f),
                Surface("Power post orange",Kind.Paint,0xff9028,0xff9028,.5f),
                Surface("Shelter entrance",Kind.Cloth,0xd95618,0xff822e,.8f),
                Surface("Home door rim",Kind.Paint,0xeceae2,0xeceae2,.36f)
            };
            // Lamps need no dirt of their own.
            finishes[Glow].SetFloat("_Soil",0);
            finishes[14].SetFloat("_Relief",.32f);
            finishes[15].SetFloat("_Relief",.7f);
            var table=new Vector4[4*Finishes];
            for(int i=0;i<Finishes;i++)
            {
                if(i==Glass) continue;
                WriteFinish(table,i,finishes[i],i==Glow?7:0,i==Laminate || i==Entrance?1:0);
            }
            Shader.SetGlobalVectorArray("_HomeFinish",table);
            // Sand is the cassette's own colour. The others are as dull as earth and stone.
            var paint=new Vector4[HomePart.Paints];
            for(int i=0;i<paint.Length;i++) paint[i]=HullFinish.Rgb(Coats[i]);
            Shader.SetGlobalVectorArray("_HomePaint",paint);
            try
            {
                using var packed=new MemoryStream(asset.bytes,false);
                using var gzip=new GZipStream(packed,CompressionMode.Decompress);
                using var input=new BinaryReader(gzip);
                if(input.ReadUInt32()!=0x31424848) throw new InvalidDataException("Expected HHB1 home parts");
                for(int i=0;i<Sculpted;i++)
                    for(int level=0;level<Levels;level++) Read(input,(Part)i,level);
                if(gzip.ReadByte()!=-1) throw new InvalidDataException("Unexpected trailing home geometry");
            }
            finally { Resources.UnloadAsset(asset); }
            for(int i=Sculpted;i<Count;i++) if(i!=(int)Part.Furnace && i!=(int)Part.Printer) for(int level=0;level<Levels;level++) Forge((Part)i,level);
            Found(Part.Furnace,MakerFurnace.Likeness(out var stove),stove);
            Found(Part.Printer,MakerPrinter.Likeness(finishes,out var printer),printer);
            const float half=1.5f, lie=-.0006f;
            Plate=new Mesh { name="Home grating", vertices=new Vector3[]{new(-half,lie,-half),new(-half,lie,half),new(half,lie,half),new(half,lie,-half)}, triangles=new[]{0,1,2,0,2,3} };
            Plate.UploadMeshData(true);
        }

        // A machine by finish for the wheel and in one piece for placement.
        static void Found(Part part,Mesh mesh,Material[] used)
        {
            drawings[(int)part]=(mesh,used);
            var all=new System.Collections.Generic.List<int>();
            for(int i=0;i<used.Length;i++) all.AddRange(mesh.GetTriangles(i));
            var whole=new Mesh { name="Home "+part, indexFormat=mesh.indexFormat, vertices=mesh.vertices, normals=mesh.normals };
            whole.SetTriangles(all,0);
            whole.UploadMeshData(true);
            for(int level=0;level<Levels;level++) models[(int)part*Levels+level]=whole;
            casters[(int)part]=whole;
        }

        static void Forge(Part part,int level)
        {
            var steel=new HomeSteel(part,level);
            var used=new System.Collections.Generic.List<int>();
            foreach(var n in steel.Numbers) if(!used.Contains((int)n.y)) used.Add((int)n.y);
            Mesh Cast(string name,bool numbered)
            {
                var mesh=new Mesh { name=name };
                mesh.SetVertices(steel.Points);
                mesh.SetNormals(steel.Normals);
                if(numbered) { mesh.SetUVs(0,steel.Numbers); mesh.SetTriangles(steel.Triangles,0); }
                else
                {
                    mesh.subMeshCount=used.Count;
                    for(int k=0;k<used.Count;k++)
                    {
                        var own=new System.Collections.Generic.List<int>();
                        for(int i=0;i<steel.Triangles.Count;i+=3) if((int)steel.Numbers[steel.Triangles[i]].y==used[k]) own.AddRange(steel.Triangles.GetRange(i,3));
                        mesh.SetTriangles(own,k);
                    }
                }
                mesh.UploadMeshData(numbered);
                return mesh;
            }
            models[(int)part*Levels+level]=Cast($"Home {part} {level}",true);
            if(level==1) drawings[(int)part]=(Cast($"Home {part} drawing",false),used.ConvertAll(n=>finishes[n]).ToArray());
            // Thin bars throw their own shadow from the coarsest level.
            if(level==Levels-1) casters[(int)part]=Cast($"Home {part} shadow",true);
        }

        // What is put together from several parts, for the wheel. Each is drawn once.
        internal static (Mesh mesh,Material[] finish) Sketch(HomeKind kind)
        {
            var points=new System.Collections.Generic.List<Vector3>();
            var normals=new System.Collections.Generic.List<Vector3>();
            var used=new System.Collections.Generic.List<Material>();
            var faces=new System.Collections.Generic.List<System.Collections.Generic.List<int>>();
            void Put(Part part,Vector3 at,Quaternion turn,float along=1,bool mirrored=false)
            {
                var (mesh,finish)=drawings[(int)part];
                int first=points.Count;
                foreach(var p in mesh.vertices) points.Add(at+turn*new Vector3(mirrored?-p.x:p.x,p.y,p.z*along));
                foreach(var n in mesh.normals) normals.Add(turn*new Vector3(mirrored?-n.x:n.x,n.y,n.z));
                for(int i=0;i<finish.Length;i++)
                {
                    int slot=used.IndexOf(finish[i]);
                    if(slot<0) { slot=used.Count; used.Add(finish[i]); faces.Add(new()); }
                    var corners=mesh.GetTriangles(i);
                    if(mirrored) Array.Reverse(corners);
                    foreach(int corner in corners) faces[slot].Add(first+corner);
                }
            }
            if(kind==HomeKind.SolarArray)
            {
                var parts=new System.Collections.Generic.List<(Part,Matrix4x4)>();
                HomeArray.Pose(1,180,25,default,parts);
                foreach(var (part,pose) in parts) Put(part,pose.MultiplyPoint3x4(Vector3.zero),pose.rotation);
            }
            else if(kind==HomeKind.Steps)
            {
                var run=new Vector3(0,-HomeField.Riser,HomeField.Going)*5;
                Put(Part.Stringer,Vector3.down*.03f,Quaternion.LookRotation(run),run.magnitude);
                for(int i=1;i<=5;i++) Put(Part.Step,run*(i/5f),Quaternion.identity);
            }
            else if(kind==HomeKind.Pad)
                for(int i=0;i<PadWork.Plates;i++) { var at=PadWork.Middle(i); Put(Part.Slab,new Vector3(at.x,0,at.y)*1.05f,Quaternion.identity); }
            else if(kind==HomeKind.Charger)
            {
                // In the middle of the picture, though it stands on the left of its place.
                Put(Part.OneBay,Vector3.right*.66f,Quaternion.identity);
                Put(Part.Robot,Vector3.forward*.05f,Quaternion.identity);
            }
            else if(kind==HomeKind.Greenhouse)
                foreach(var face in Greenhouse.Faces)
                {
                    Put(Of(face.kind),face.at,face.turn);
                    if(face.kind==HomeKind.Window) Put(Part.Pane,face.at,face.turn);
                    if(face.kind!=HomeKind.Door) continue;
                    for(int i=0;i<4;i++)
                    {
                        var leaf=HomeField.Leaf(i,0);
                        Put(i<2?Part.Leaf:Part.LeafGlass,face.at+face.turn*leaf.MultiplyPoint3x4(Vector3.zero),face.turn,1,leaf.m00<0);
                    }
                }
            else
            {
                Put(Part.FrameDeck,Vector3.zero,Quaternion.identity);
                Put(Part.FrameRoof,Vector3.up*HomeShape.Pitch,Quaternion.identity);
                foreach(var (side,at,yaw) in new[]{(Part.FrameDoor,Vector3.back,0f),(Part.FrameWall,Vector3.forward,180),(Part.FrameWindow,Vector3.left,90),(Part.FrameWall,Vector3.right,270)})
                {
                    var turn=Quaternion.Euler(0,yaw,0);
                    Put(side,at*1.5f,turn);
                    Put(Part.FrameRim,at*1.5f,turn);
                }
            }
            var drawn=new Mesh { name=HomeWheel.Name(kind)+" drawing", indexFormat=IndexFormat.UInt32 };
            drawn.SetVertices(points);
            drawn.SetNormals(normals);
            drawn.subMeshCount=faces.Count;
            for(int i=0;i<faces.Count;i++) drawn.SetTriangles(faces[i],i);
            return (drawn,used.ToArray());
        }

        static void Read(BinaryReader input,Part part,int level)
        {
            int count=input.ReadInt32(), slots=input.ReadInt32();
            if(count<=0 || count>4*ushort.MaxValue || slots<=0 || slots>Finishes)
                throw new InvalidDataException($"Invalid {part} geometry");
            var vertices=input.ReadBytes(count*24);
            if(vertices.Length!=count*24) throw new EndOfStreamException();
            var layout=new[]{new VertexAttributeDescriptor(VertexAttribute.Position),new VertexAttributeDescriptor(VertexAttribute.Normal)};
            var drawing=level==1?new Mesh{name=$"Home {part} drawing"}:null;
            var used=new Material[slots];
            if(drawing!=null)
            {
                drawing.SetVertexBufferParams(count,layout);
                drawing.SetVertexBufferData(vertices,0,0,vertices.Length);
                drawing.subMeshCount=slots;
            }
            var numbers=new Vector2[count];
            var all=new System.Collections.Generic.List<int>();
            for(int i=0;i<slots;i++)
            {
                int finish=input.ReadInt32(), n=input.ReadInt32(), first=input.ReadInt32();
                if(finish<0 || finish>=Finishes || n<=0 || n>500000 || n%3!=0 || first<0 || first>=count)
                    throw new InvalidDataException($"Invalid {part} finish or triangles");
                if(part==Part.FieldDoor && finish==Laminate) finish=Entrance;
                used[i]=finishes[finish];
                var indices=new ushort[n];
                Buffer.BlockCopy(input.ReadBytes(n*2),0,indices,0,n*2);
                drawing?.SetIndices(indices,MeshTopology.Triangles,i,false,first);
                // Each finish owns a run of vertices, so the number never blends.
                // Only upright shelter panels catch soil. The roof and furniture share their cloth.
                // The door strip shares the lamp finish with the caged room lamp.
                var number=new Vector2(part is Part.FieldWall or Part.FieldDoor or Part.FieldGlow ? 1 : 0,finish);
                for(int k=first;k<count;k++) numbers[k]=number;
                foreach(var index in indices) all.Add(first+index);
            }
            // field_floor in home.py has six strips at 492 mm pitch. The distant
            // mesh is one slab, so it has no seams to separate the middle pair.
            if(BootPath && part==Part.FieldFloor && level<Levels-1)
                for(int k=0;k<count;k++)
                    if(numbers[k].y==Tread && Mathf.Abs(BitConverter.ToSingle(vertices,k*24))<.492f)
                        // Boots sweep away three quarters of the dust here (HullSurface).
                        numbers[k]=new Vector2(-.75f,Gasket);
            if(drawing!=null)
            {
                drawing.RecalculateBounds();
                drawings[(int)part]=(drawing,used);
            }
            var mesh=models[(int)part*Levels+level]=new Mesh{name=$"Home {part} {level}"};
            mesh.SetVertexBufferParams(count,new VertexAttributeDescriptor(VertexAttribute.Position),new VertexAttributeDescriptor(VertexAttribute.Normal),
                new VertexAttributeDescriptor(VertexAttribute.TexCoord0,VertexAttributeFormat.Float32,2,1));
            mesh.SetVertexBufferData(vertices,0,0,vertices.Length);
            mesh.SetVertexBufferData(numbers,0,0,count,1);
            mesh.indexFormat=count>ushort.MaxValue?IndexFormat.UInt32:IndexFormat.UInt16;
            mesh.SetIndices(all,MeshTopology.Triangles,0,false);
            mesh.RecalculateBounds();
            mesh.UploadMeshData(true);
            if(level==Levels-1)
            {
                var caster=casters[(int)part]=new Mesh{name=$"Home {part} shadow"};
                if(Boxes(part) is (Vector3 centre,Vector3 half)[] boxes) Hull(caster,boxes);
                else
                {
                    caster.SetVertexBufferParams(count,layout);
                    caster.SetVertexBufferData(vertices,0,0,vertices.Length);
                    caster.SetIndices(all,MeshTopology.Triangles,0,false);
                    caster.bounds=mesh.bounds;
                }
                caster.UploadMeshData(true);
            }
        }

        // A thin leaf in each panel, nearer to its lining. The skins lie clear of
        // it, and the leaves cross at every joint, so that no light passes there.
        static (Vector3,Vector3)[] Boxes(Part part)
        {
            const float w=1.55f, low=-.16f, top=2.92f, back=.014f, thick=.026f;
            const float jamb=HomeShape.WindowHalf-.03f, sill=HomeShape.WindowLow+.025f, head=HomeShape.WindowHigh-.025f;
            static (Vector3,Vector3) Span(float x0,float x1,float y0,float y1,float z0,float z1) =>
                (new Vector3(x0+x1,y0+y1,z0+z1)*.5f,new Vector3(x1-x0,y1-y0,z1-z0)*.5f);
            return part switch
            {
                Part.Deck or Part.Roof=>new[]{Span(-w,w,-.127f,-.115f,-w,w)},
                Part.FieldFloor=>new[]{Span(-w,w,-.054f,-.042f,-w,w)},
                Part.FieldRoof=>new[]{Span(-w,w,-.226f,-.214f,-w,w)},
                Part.Wall or Part.FieldWall=>new[]{Span(-w,w,low,top,back,thick)},
                Part.Window=>new[]{Span(-w,w,low,sill,back,thick),Span(-w,w,head,top,back,thick),
                    Span(-w,-jamb,sill-.01f,head+.01f,back,thick),Span(jamb,w,sill-.01f,head+.01f,back,thick)},
                Part.Door or Part.FieldDoor=>new[]{Span(-w,-.5f,low,top,back,thick),Span(.5f,w,low,top,back,thick),Span(-.52f,.52f,2.06f,top,back,thick)},
                Part.Leaf or Part.FieldLeaf=>new[]{Span(-.01f,.56f,.01f,2.1f,.086f,.096f)},
                _=>null
            };
        }

        static readonly int[] Sides={0,2,1,1,2,3, 4,5,6,5,7,6, 0,1,4,1,5,4, 2,6,3,3,6,7, 0,4,2,2,4,6, 1,3,5,3,7,5};
        static void Hull(Mesh mesh,(Vector3 centre,Vector3 half)[] boxes)
        {
            var points=new Vector3[boxes.Length*8];
            var normals=new Vector3[points.Length];
            var triangles=new int[boxes.Length*36];
            for(int i=0;i<boxes.Length;i++)
            {
                for(int k=0;k<8;k++)
                {
                    var corner=new Vector3((k&1)==0?-1:1,(k&2)==0?-1:1,(k&4)==0?-1:1);
                    points[i*8+k]=boxes[i].centre+Vector3.Scale(boxes[i].half,corner);
                    normals[i*8+k]=corner.normalized;
                }
                for(int k=0;k<36;k++) triangles[i*36+k]=i*8+Sides[k];
            }
            mesh.vertices=points;
            mesh.normals=normals;
            mesh.triangles=triangles;
            mesh.RecalculateBounds();
        }

        internal static void Dispose()
        {
            HomeOutline.Dispose();
            foreach(var m in models) if(m) Object.Destroy(m);
            foreach(var m in drawings[(int)Part.Furnace].finish ?? Array.Empty<Material>()) if(m) Object.Destroy(m);
            foreach(var m in drawings) if(m.mesh) Object.Destroy(m.mesh);
            foreach(var m in casters) if(m) Object.Destroy(m);
            if(finishes!=null) foreach(var m in finishes) Object.Destroy(m);
            if(Solid) Object.Destroy(Solid);
            if(Caster) Object.Destroy(Caster);
            if(Ghost) Object.Destroy(Ghost);
            if(Grating) Object.Destroy(Grating);
            if(Plate) Object.Destroy(Plate);
            Array.Clear(models,0,models.Length);
            Array.Clear(casters,0,casters.Length);
            Array.Clear(drawings,0,drawings.Length);
            finishes=null;
        }
    }
}
