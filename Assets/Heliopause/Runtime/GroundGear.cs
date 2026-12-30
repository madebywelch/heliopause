using System;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.Rendering;
using Object=UnityEngine.Object;
using Part=Heliopause.GroundKit.Part;
using Stamp=Heliopause.FreightCase.Stamp;

namespace Heliopause
{
    // The portable pump, tank and drill as things in the scene. Every mesh is drawn once, when
    // it is first needed, and shared. How they work is not decided here.
    [Unity.Scripting.LifecycleManagement.AutoStaticsCleanup]
    static partial class GroundGear
    {
        static readonly Dictionary<Part,Stamp> stamps=new();
        static Material[] finishes;
        static readonly int[] Metals={FreightCase.Alloy,FreightCase.Steel}, Own={FreightCase.Alloy,FreightCase.Steel,HeldTools.Cloth,HeldTools.Web};
        internal static SkinnedMeshRenderer Pillow { get; private set; }
        static Mesh tank;
        static Material[] tankFinish;

        // The palette of the freight cases, and two woven goods after it. Its metals are brushed
        // across, which makes a screw of every long tube, so tubes here are drawn smooth.
        internal static Material[] Palette
        {
            get
            {
                if(finishes!=null && finishes[0] && finishes[HeldTools.Cloth]) return finishes;
                Material Woven(string name,uint low,uint high) => HullFinish.Create(name,HullFinish.Kind.Cloth,HullFinish.Place.Case,HullFinish.Rgb(low),HullFinish.Rgb(high),0,.7f,0);
                finishes=new Material[HeldTools.Web+1];
                Array.Copy(FreightCase.Palette,finishes,HeldTools.Cloth);
                foreach(int metal in Metals)
                {
                    var drawn=finishes[metal]=new Material(finishes[metal]);
                    drawn.SetFloat("_Grain",0);
                    drawn.SetFloat("_Relief",.03f);
                }
                finishes[HeldTools.Cloth]=Woven("Tank cloth",0x4c5a55,0x586661);
                finishes[HeldTools.Web]=Woven("Tank webbing",0x9b5017,0xc47724);
                return finishes;
            }
        }

        internal static Transform Build(Part part,Transform parent)
        {
            if(!stamps.TryGetValue(part,out var stamp) || !stamp.Mesh)
                stamps[part]=stamp=new Stamp("Ground kit "+part,HeldTools.Draw(part),Palette);
            return stamp.Instance(parent);
        }

        // Full as drawn, with one shape that lets all of the liquid out.
        internal static SkinnedMeshRenderer Tank(Transform parent)
        {
            if(!tank)
            {
                tank=HeldTools.DrawTank(1).Finish("Pillow tank",Palette,out tankFinish);
                var empty=HeldTools.DrawTank(0).Finish("Pillow tank, empty",Palette,out _);
                Vector3[] at=tank.vertices, to=empty.vertices, normal=tank.normals, toNormal=empty.normals;
                if(at.Length!=to.Length) throw new InvalidOperationException("The full and the empty tank are not the same sheet");
                for(int i=0;i<at.Length;i++) { to[i]-=at[i]; toNormal[i]-=normal[i]; }
                tank.AddBlendShapeFrame("Empty",100,to,toNormal,null);
                var bounds=tank.bounds;
                bounds.Encapsulate(empty.bounds);
                tank.bounds=bounds;
                Object.Destroy(empty);
                tank.UploadMeshData(true);
            }
            var body=new GameObject(tank.name).AddComponent<SkinnedMeshRenderer>();
            body.transform.SetParent(parent,false);
            body.sharedMesh=tank;
            body.sharedMaterials=tankFinish;
            body.localBounds=tank.bounds;
            Fill(body,0);
            Pillow=body;
            return body;
        }

        internal static void Fill(SkinnedMeshRenderer tank,float fill) => tank.SetBlendShapeWeight(0,100*(1-Mathf.Clamp01(fill)));

        internal static void Dispose()
        {
            foreach(var stamp in stamps.Values) stamp.Dispose();
            stamps.Clear();
            if(tank) Object.Destroy(tank);
            tank=null;
            Pillow=null;
            tankFinish=null;
            // The others belong to the freight cases.
            if(finishes!=null) foreach(int i in Own) if(finishes[i]) Object.Destroy(finishes[i]);
            finishes=null;
        }
    }

    // A hose or a cable that is drawn again when its line has changed.
    sealed class GroundHose : IDisposable
    {
        readonly MeshFilter filter;
        readonly MeshRenderer skin;
        readonly float radius;
        readonly bool ribbed;

        internal GroundHose(string name,Transform parent,float radius,bool ribbed)
        {
            (this.radius,this.ribbed)=(radius,ribbed);
            var body=new GameObject(name);
            body.transform.SetParent(parent,false);
            filter=body.AddComponent<MeshFilter>();
            skin=body.AddComponent<MeshRenderer>();
            skin.shadowCastingMode=ShadowCastingMode.On;
        }

        // In the frame of its parent, in metres.
        internal void Lay(List<Vector3> path)
        {
            if(filter.sharedMesh) Object.Destroy(filter.sharedMesh);
            filter.sharedMesh=HeldTools.DrawHose(path,radius,ribbed).Finish(filter.name,GroundGear.Palette,out var used);
            skin.sharedMaterials=used;
        }

        public void Dispose()
        {
            if(!filter) return;
            if(filter.sharedMesh) Object.Destroy(filter.sharedMesh);
            Object.Destroy(filter.gameObject);
        }
    }

    // The drill as one thing that folds, sinks and turns.
    sealed class GroundDrill : IDisposable
    {
        internal readonly Transform Root;
        readonly Transform[] legs=new Transform[3], feet=new Transform[3];
        readonly Transform drum, chute, head, spindle, rod, bit;
        readonly GroundHose feed, lead;
        readonly List<Vector3> path=new();
        float laidOpen=-1, laidFeed=-1;
        Transform lump;
        Matter mineral;

        // A receipt from the box drives the picture. Never pay again on landing.
        internal void Drop(HeldTools tools,Matter ore,Vector3 landing,float t)
        {
            if(t>=1)
            {
                if(lump && lump.gameObject.activeSelf) lump.gameObject.SetActive(false);
                return;
            }
            if(!lump)
            {
                lump=new GameObject("Chute ore",typeof(MeshFilter),typeof(MeshRenderer)).transform;
                lump.SetParent(Root,false);
                lump.localScale=Vector3.one*.46f;
            }
            if(ore!=mineral)
            {
                mineral=ore;
                var (mesh,finish)=tools.Real(Stuff.Item(ore));
                lump.GetComponent<MeshFilter>().sharedMesh=mesh;
                lump.GetComponent<MeshRenderer>().sharedMaterials=finish;
            }
            lump.gameObject.SetActive(true);
            var at=Vector3.Lerp(GroundKit.ChutePin(1),GroundKit.ChuteLip,t/.7f)+Vector3.up*.05f;
            if(t>.7f) at=Vector3.Lerp(at,landing+Vector3.up*.10f,(t-.7f)/.3f);
            lump.SetLocalPositionAndRotation(at,Quaternion.Euler(t*540,25,0));
        }

        internal GroundDrill(Transform parent)
        {
            Root=new GameObject("Portable drill").transform;
            Root.SetParent(parent,false);
            GroundGear.Build(Part.Table,Root);
            GroundGear.Build(Part.Crown,Root).localPosition=Vector3.up*GroundKit.Hinge;
            for(int i=0;i<3;i++)
            {
                legs[i]=GroundGear.Build(i==0?Part.ChuteLeg:Part.HandledLeg,Root);
                feet[i]=GroundGear.Build(Part.Foot,Root);
                legs[i].localPosition=GroundKit.LegTop(i);
            }
            drum=GroundGear.Build(Part.Drum,Root);
            chute=GroundGear.Build(Part.Chute,Root);
            head=GroundGear.Build(Part.Head,Root);
            spindle=GroundGear.Build(Part.Spindle,head);
            rod=GroundGear.Build(Part.Rod,spindle);
            rod.localPosition=Vector3.down*GroundKit.ChuckEnd;
            bit=GroundGear.Build(Part.Bit,rod);
            bit.localPosition=Vector3.down*GroundKit.RodLength;
            feed=new GroundHose("Ore hose",Root,GroundKit.FeedRadius,true);
            lead=new GroundHose("Motor lead",Root,GroundKit.LeadRadius,false);
            Pose(0,0,0,false,false);
        }

        // Open runs from folded to standing, sunk is how much of the rod in the chuck has gone
        // down, turn is in degrees. Reach lengthens single legs on uneven ground.
        internal void Pose(float open,float sunk,float turn,bool rodded,bool first,Vector3 reach=default)
        {
            open=Mathf.Clamp01(open);
            for(int i=0;i<3;i++)
            {
                var q=GroundKit.LegTurn(i,open);
                legs[i].localRotation=q;
                feet[i].SetLocalPositionAndRotation(GroundKit.LegFoot(i,open,reach[i]),q);
            }
            drum.localPosition=GroundKit.DrumPin(open);
            chute.SetLocalPositionAndRotation(GroundKit.ChutePin(open),GroundKit.ChuteTurn(open));
            head.localPosition=Vector3.up*GroundKit.HeadHeight(open,sunk);
            spindle.localRotation=Quaternion.Euler(0,turn,0);
            if(rod.gameObject.activeSelf!=rodded) rod.gameObject.SetActive(rodded);
            if(bit.gameObject.activeSelf!=first) bit.gameObject.SetActive(first);
            if(Mathf.Abs(open-laidOpen)<.002f && Mathf.Abs(sunk-laidFeed)<.002f) return;
            (laidOpen,laidFeed)=(open,sunk);
            GroundKit.Hang(path,GroundKit.HeadOutlet(open,sunk),GroundKit.DrumInlet(open),GroundKit.FeedLength,48,1-open);
            feed.Lay(path);
            GroundKit.Hang(path,GroundKit.LeadTop,GroundKit.LeadHead(open,sunk),GroundKit.LeadLength,48);
            lead.Lay(path);
        }

        public void Dispose()
        {
            feed.Dispose();
            lead.Dispose();
            if(Root) Object.Destroy(Root.gameObject);
        }
    }
}
