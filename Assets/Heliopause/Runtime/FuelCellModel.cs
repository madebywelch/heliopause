using System;
using System.IO;
using System.IO.Compression;
using UnityEngine;
using UnityEngine.Rendering;
using Kind=Heliopause.HullFinish.Kind;
using Object=UnityEngine.Object;

namespace Heliopause
{
    // Meshes and finishes shared by every cell, trike bay and dock. Origin at
    // the centre of the cell, charge window towards -Z, connector towards +Z.
    [Unity.Scripting.LifecycleManagement.NoAutoStaticsCleanup] // Loaded once and shared by every ship.
    internal static class FuelCellKit
    {
        internal enum Part { Cell, Bail, Lever, Segments, Receiver, Dock }
        internal enum Glow { Ready, Low, Flat, Dark, Part }
        internal const int Segments=5;
        internal static readonly Vector3 Half=new(.171f,.076f,.055f);
        internal static readonly Vector3 Trunnion=new(0,.052f,0), Hinge=new(.121f,.051f,-.049f), Readout=new(.067f,.033f,-.0452f);
        // Grip of the raised bail, straight above the centre of mass.
        internal static readonly Vector3 Handle=new(0,Trunnion.y+.1061f,0);
        // Lip of the locking lever, under the fingers.
        internal static Vector3 Tip(float lever) => Hinge+Quaternion.Euler(lever,0,0)*new Vector3(0,-.057f,-.012f);
        internal static Vector3 Grip(float bail) => Trunnion+Quaternion.Euler(bail,0,0)*new Vector3(0,-.097f,-.043f);
        internal const float Raised=157.6f, Drawn=67.6f, Unlatched=74, Stroke=.135f;

        static readonly Mesh[] meshes=new Mesh[6];
        static readonly Material[][] finishes=new Material[6][];
        static Material[] extra;
        static readonly Material[][] windows=new Material[6*(Segments+1)][];

        static Material Lamp(string name,uint hex,float glow)
        {
            var m=new Material(Shader.Find("Universal Render Pipeline/Lit")){name=name};
            var color=HullFinish.Rgb(hex);
            m.SetColor("_BaseColor",color.gamma);
            m.SetFloat("_Smoothness",.62f);
            if(glow>0)
            {
                m.EnableKeyword("_EMISSION");
                m.SetColor("_EmissionColor",color*glow);
            }
            return m;
        }

        static void Load()
        {
            var asset=Resources.Load<TextAsset>("FuelCell");
            if(!asset) throw new FileNotFoundException("Missing Resources/FuelCell.bytes. Run Tools/Blender/fuel_cell.py");
            extra=new[]{
                HullFinish.Create("Contact gold",Kind.Metal,HullFinish.Place.Cabin,HullFinish.Rgb(0xe0b054),HullFinish.Rgb(0xe0b054),0,.24f,0),
                HullFinish.Create("Bus enclosure",Kind.Paint,HullFinish.Place.Hold,HullFinish.Rgb(0x31525a),HullFinish.Rgb(0x31525a),0,.34f,.35f),
                Lamp("Charge ready",0x38dcae,1.9f),Lamp("Charge low",0xff9a28,2),Lamp("Charge flat",0xff4422,2.2f),
                Lamp("Charge window",0x16282b,0),Lamp("Charge part",0x1f5f52,.34f),
                // Hard anodising tells the cartridge from the bright drawer it
                // rides in, and stays calm under a lamp at arm's length.
                HullFinish.Create("Hard anodise",Kind.Oxide,HullFinish.Place.Case,HullFinish.Rgb(0x46525a),HullFinish.Rgb(0x46525a),0,.36f,0)
            };
            try
            {
                using var packed=new MemoryStream(asset.bytes,false);
                using var gzip=new GZipStream(packed,CompressionMode.Decompress);
                using var input=new BinaryReader(gzip);
                if(input.ReadUInt32()!=0x31434648) throw new InvalidDataException("Expected HFC1 fuel cell");
                for(int i=0;i<meshes.Length;i++) Read(input,(Part)i);
                if(gzip.ReadByte()!=-1) throw new InvalidDataException("Unexpected trailing fuel cell geometry");
            }
            finally { Resources.UnloadAsset(asset); }
        }

        // The same packing as the trike. The window's five light guides use
        // the finish number for their position instead.
        static void Read(BinaryReader input,Part part)
        {
            int count=input.ReadInt32(),slots=input.ReadInt32();
            if(count<=0 || count>8*ushort.MaxValue || slots<=0 || slots>8)
                throw new InvalidDataException($"Invalid {part} geometry");
            var mesh=meshes[(int)part]=new Mesh{name="Fuel cell "+part};
            var used=finishes[(int)part]=new Material[slots];
            mesh.SetVertexBufferParams(count,new VertexAttributeDescriptor(VertexAttribute.Position),
                new VertexAttributeDescriptor(VertexAttribute.Normal));
            var vertices=input.ReadBytes(count*24);
            if(vertices.Length!=count*24) throw new EndOfStreamException();
            mesh.SetVertexBufferData(vertices,0,0,vertices.Length);
            mesh.subMeshCount=slots;
            for(int i=0;i<slots;i++)
            {
                int finish=input.ReadInt32(),n=input.ReadInt32(),first=input.ReadInt32();
                if(finish<0 || finish>7 || n<=0 || n>500000 || n%3!=0 || first<0 || first>=count)
                    throw new InvalidDataException($"Invalid {part} finish or triangles");
                used[i]=finish==FreightCase.Alloy && part<Part.Segments ? extra[^1] :
                    finish<6?FreightCase.Palette[finish]:extra[finish-6];
                var indices=new ushort[n];
                Buffer.BlockCopy(input.ReadBytes(n*2),0,indices,0,n*2);
                mesh.SetIndices(indices,MeshTopology.Triangles,i,false,first);
            }
            mesh.RecalculateBounds();
            // The foam scene cooks these six shared meshes on demand.
            mesh.UploadMeshData(false);
        }

        internal static bool IsCell(Mesh mesh) => mesh==meshes[(int)Part.Cell];

        internal static (Mesh,Material[]) Receiver()
        {
            if(!meshes[0]) Load();
            return (meshes[(int)Part.Receiver],finishes[(int)Part.Receiver]);
        }

        internal static Transform Build(Part part,Transform parent)
        {
            if(!meshes[0]) Load();
            var t=new GameObject(meshes[(int)part].name).transform;
            t.SetParent(parent,false);
            t.gameObject.AddComponent<MeshFilter>().sharedMesh=meshes[(int)part];
            var renderer=t.gameObject.AddComponent<MeshRenderer>();
            renderer.sharedMaterials=finishes[(int)part];
            if(part==Part.Segments) renderer.shadowCastingMode=ShadowCastingMode.Off;
            return t;
        }

        // Shared arrays, so a hold full of cells never allocates to blink.
        // Part dims the segment after the last whole one.
        internal static Material[] Window(int lit,Glow glow,bool part)
        {
            ref var set=ref windows[((int)glow*2+(part?1:0))*(Segments+1)+lit];
            if(set!=null) return set;
            set=new Material[Segments];
            for(int i=0;i<Segments;i++) set[i]=extra[2+(int)(i<lit?glow:part && i==lit?Glow.Part:Glow.Dark)];
            return set;
        }

        // Only what the cell truly holds counts as a whole segment. Any charge
        // at all shows one, and five mean full.
        internal static int Whole(FuelCell cell) => cell.Charge<=0?0:cell.Percent>=99?Segments:
            Mathf.Clamp(Mathf.FloorToInt(cell.Level*Segments),1,Segments-1);

        internal static void Dispose()
        {
            DrawnFaces.Halt();
            foreach(var mesh in meshes) if(mesh) Object.Destroy(mesh);
            if(extra!=null) foreach(var m in extra) Object.Destroy(m);
            Array.Clear(meshes,0,meshes.Length);
            Array.Clear(finishes,0,finishes.Length);
            Array.Clear(windows,0,windows.Length);
            extra=null;
        }
    }

    // One visible cartridge. The ledger decides where it is and this only
    // draws it, with its bail, lever, charge window and readout.
    internal sealed class FuelCellBody : IDisposable
    {
        static readonly Color Teal=CabinLight.Sounding,Amber=CabinLight.Cabin,Red=CabinLight.Flare;
        readonly FuelCells owner;
        readonly Transform bail,lever;
        readonly MeshRenderer window;
        readonly Panel readout;
        Material[] lit;
        int percent=-1,atlas=-1;
        float seated;
        internal Transform Root { get; }

        internal FuelCellBody(FuelCells owner,Transform parent,bool held=false)
        {
            this.owner=owner;
            Root=FuelCellKit.Build(FuelCellKit.Part.Cell,parent);
            bail=FuelCellKit.Build(FuelCellKit.Part.Bail,Root);
            bail.localPosition=FuelCellKit.Trunnion;
            lever=FuelCellKit.Build(FuelCellKit.Part.Lever,Root);
            lever.localPosition=FuelCellKit.Hinge;
            window=FuelCellKit.Build(FuelCellKit.Part.Segments,Root).GetComponent<MeshRenderer>();
            var face=new GameObject("Charge readout").transform;
            face.SetParent(Root,false);
            face.localPosition=FuelCellKit.Readout;
            readout=new Panel(face,owner.Typeface,owner.Ink);
            if(held)
                foreach(var part in Root.GetComponentsInChildren<MeshRenderer>(true)) part.shadowCastingMode=ShadowCastingMode.Off;
        }

        internal bool Visible
        {
            get => Root.gameObject.activeSelf;
            set { if(Root.gameObject.activeSelf!=value) Root.gameObject.SetActive(value); }
        }

        // Degrees from the folded bail and the closed lever.
        internal void Pose(float bailAngle,float leverAngle)
        {
            bail.localRotation=Quaternion.Euler(bailAngle,0,0);
            lever.localRotation=Quaternion.Euler(leverAngle,0,0);
        }

        // The contacts wake the window with one sweep across the segments.
        internal void Wake() => seated=Time.time;

        internal void Show(FuelCell cell,bool charging)
        {
            float level=cell.Level;
            int count=FuelCellKit.Whole(cell);
            bool part=level*FuelCellKit.Segments>count+.02f;
            var glow=level<=.05f?FuelCellKit.Glow.Flat:level<=.2f?FuelCellKit.Glow.Low:FuelCellKit.Glow.Ready;
            // The cell feeds its own window, so an empty one stays dark until
            // the contacts have put charge in. The hand prompt still says 0%.
            // A charging one pulses the segment it is filling.
            if(charging && count is >0 and <FuelCellKit.Segments && Mathf.Repeat(Time.time,1.1f)<.55f) { count++; part=false; }
            float sweep=(Time.time-seated)*9;
            if(sweep<count) { count=Mathf.FloorToInt(sweep); part=false; }
            var next=FuelCellKit.Window(count,glow,part);
            if(lit!=next) window.sharedMaterials=lit=next;
            if(percent==cell.Percent && atlas==owner.Atlas) return;
            percent=cell.Percent;
            atlas=owner.Atlas;
            var tint=glow==FuelCellKit.Glow.Ready?Teal:glow==FuelCellKit.Glow.Low?Amber:Red;
            if(percent>0)
            {
                readout.Text(-1.5f,-2,percent.ToString(),19,tint,true,30);
                readout.Text(0,-10.5f,"%",7,tint,true);
            }
            readout.Present();
        }

        public void Dispose()
        {
            readout.Dispose();
            if(Root) Object.Destroy(Root.gameObject);
        }
    }
}
