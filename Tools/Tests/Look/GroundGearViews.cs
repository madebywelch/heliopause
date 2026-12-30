using System;
using System.Collections;
using System.Collections.Generic;
using UnityEngine;
using Kit=Heliopause.GroundKit.Part;

namespace Heliopause
{
    // The portable pump and drill: folded, in the hand of somebody in a suit, and set up,
    // each close up and from ten metres. HELIOPAUSE_LOOK_VIEWS=kit-pump or kit-drill. Not ground-, that name belongs to the ground itself.
    public static partial class LookViews
    {
        static Quaternion Daylight()
        {
            var sun=SolarSystem.Observe(game).Direction;
            return Quaternion.Euler(0,Mathf.Atan2(-sun.x,-sun.z)*Mathf.Rad2Deg+40,0);
        }

        static void Tell(string label,Transform root)
        {
            long all=0;
            foreach(var f in root.GetComponentsInChildren<MeshFilter>(false)) for(int i=0;i<f.sharedMesh.subMeshCount;i++) all+=f.sharedMesh.GetIndexCount(i)/3;
            foreach(var f in root.GetComponentsInChildren<SkinnedMeshRenderer>(false)) for(int i=0;i<f.sharedMesh.subMeshCount;i++) all+=f.sharedMesh.GetIndexCount(i)/3;
            Debug.Log($"LOOK {label} triangles {all}");
        }

        // Somebody walks along with it. The hand is the one that holds a freight case.
        static IEnumerator Borne(string label,Transform load,Vector3 grip,Quaternion turned,Vector3 at,Quaternion facing,Quaternion flat)
        {
            using var crew=new CrewSuit(game,3);
            var job=Shipment.EmptyBox();
            for(int i=0;i<12;i++)
            {
                crew.Show(at,facing,0,Vector3.zero,false,false,1/30f,outside:true);
                crew.CarryLoad(job,null,false);
                yield return Frames(1);
            }
            Transform parcel=null;
            foreach(var t in GameObject.Find("Crew 3").GetComponentsInChildren<Transform>()) if(t.name=="Cargo grip") parcel=t.parent;
            foreach(var r in parcel.GetComponentsInChildren<MeshRenderer>()) if(r.name!="Cargo grip" && !r.transform.IsChildOf(parcel.Find("Cargo grip"))) r.enabled=false;
            load.SetParent(parcel,false);
            load.SetLocalPositionAndRotation(FreightCase.Handle-turned*grip,turned);
            var middle=at+Vector3.up*.85f;
            yield return Still(label+"-near",middle+facing*new Vector3(1.75f,.35f,1.35f),middle,Vector3.up,42);
            yield return Still(label+"-hand",parcel.TransformPoint(FreightCase.Handle)+facing*new Vector3(.62f,.28f,.42f),parcel.TransformPoint(FreightCase.Handle),Vector3.up,34);
            yield return Still(label+"-far",middle+facing*new Vector3(8,.9f,6),middle,Vector3.up,24);
            load.SetParent(null,true);
        }

        [LookView("oil-pillow")]
        static IEnumerator PillowRun(Vector3 spot,Vector3 light)
        {
            yield return Home();
            Helmet(false);
            var flat=Daylight();
            Place(spot-flat*Vector3.forward*8,flat.eulerAngles.y);
            yield return Frames(45);
            var stand=Ground(spot);
            var site=Perch.Capture(game,stand,flat);
            var drill=game.Drill;
            var bed=new Pool { Kind=Pool.Oil,East=(int)Math.Round(site.East),North=(int)Math.Round(site.North),Seep=true };
            drill.Finder.First=bed;
            var kit=new Heliopause.GroundPump { Set=true,Plugged=true,Site=site,Bed=bed,Intake=new(1.7f,0,.65f) };
            var shaft=new GroundChange(GroundKind.Dig,kit.East,site.Level+1,kit.North,
                new Unity.Mathematics.float3(0,-22,0),.42f,0,world:0);
            if(!GroundLedger.Submit(shaft)) throw new InvalidOperationException("Shaft refused");
            yield return Frames(60);
            var deep=new Pool { Kind=Pool.Oil };
            while(deep.Depth<=WellState.Reach && deep.East<1000) deep.East++;
            drill.Portable=kit;
            drill.Portable.Bed=deep;
            game.Cutter.PumpStep(2);
            Debug.Log($"LOOK pump deep {deep.Depth} m shake {drill.Shake} g {drill.Portable.Grams}");
            drill.Portable=kit;
            int before=drill.Store.Used(bed);
            for(int i=0;i<220;i++) game.Cutter.PumpStep(2);
            var saved=JsonUtility.FromJson<WellRecord>(JsonUtility.ToJson(drill.Capture()));
            var copy=new Drilling();
            copy.Open(LandingSite.Current,saved);
            Debug.Log($"LOOK pump lift {kit.Lift} limit {Heliopause.GroundPump.Limit(site.Level,0)} drop {drill.Drop} g {drill.Portable.Grams} restored {copy.Portable.Grams} bed debit {copy.Store.Used(bed)-before} valid {saved.Valid(game.Hull)}");
            yield return Frames(4);
            var middle=stand+flat*new Vector3(-.5f,.17f,.55f);
            yield return Still("oil-pillow",middle+flat*new Vector3(1.35f,1.48f,-3.15f),middle,Vector3.up,44);
        }

        [LookView("kit-pump")]
        static IEnumerator GroundPump(Vector3 spot,Vector3 light)
        {
            yield return Home();
            Helmet(false);
            var flat=Daylight();
            Place(spot-flat*Vector3.forward*9,flat.eulerAngles.y);
            yield return Frames(60);
            var all=new GameObject("Pump and tank").transform;
            var pump=GroundGear.Build(Kit.Pump,all);
            var caps=GroundGear.Build(Kit.Caps,pump);
            var coil=GroundGear.Build(Kit.Coil,all);
            var roll=GroundGear.Build(Kit.Roll,all);
            void Down(Transform t,Vector3 beside,float yaw) => t.SetPositionAndRotation(Ground(spot+flat*beside),flat*Quaternion.Euler(0,yaw,0));
            Down(pump,new(0,0,0),205);
            Down(coil,new(.75f,0,.15f),30);
            Down(roll,new(-.85f,0,.1f),20);
            foreach(var t in new[]{pump,coil,roll}) Tell("kit-pump "+t.name,t);
            var seen=pump.position+Vector3.up*.22f;
            yield return Still("kit-pump-folded",seen+flat*new Vector3(.25f,.85f,-2.0f),seen,Vector3.up,46);
            yield return Still("kit-pump-close",seen+flat*new Vector3(-.5f,.42f,-.85f),seen,Vector3.up,38);
            coil.gameObject.SetActive(false);
            roll.gameObject.SetActive(false);
            var stand=Ground(spot);
            yield return Borne("kit-pump-carried",pump,GroundKit.PumpGrip.At,Quaternion.identity,stand,flat*Quaternion.Euler(0,150,0),flat);
            pump.SetParent(all,true);
            roll.gameObject.SetActive(true);
            pump.gameObject.SetActive(false);
            yield return Borne("kit-tank-carried",roll,GroundKit.RollGrip.At,Quaternion.identity,stand,flat*Quaternion.Euler(0,150,0),flat);
            roll.gameObject.SetActive(false);
            pump.gameObject.SetActive(true);
            caps.gameObject.SetActive(false);

            Down(pump,new(1.2f,0,-.7f),-90);
            var tank=GroundGear.Tank(all);
            var middle=Ground(spot+flat*new Vector3(-1.9f,0,.9f));
            // It lies as the ground lies.
            var ahead=Ground(middle+flat*new Vector3(0,0,1))-Ground(middle-flat*new Vector3(0,0,1));
            var aside=Ground(middle+flat*new Vector3(.7f,0,0))-Ground(middle-flat*new Vector3(.7f,0,0));
            tank.transform.SetPositionAndRotation(middle+Vector3.up*.02f,Quaternion.LookRotation(ahead,Vector3.Cross(ahead,aside))*Quaternion.Euler(0,180,0));
            Tell("kit-pump tank",tank.transform);
            using var push=new GroundHose("Pressure hose",null,GroundKit.HoseRadius,true);
            using var suck=new GroundHose("Suction hose",null,GroundKit.HoseRadius,true);
            var strainer=GroundGear.Build(Kit.Strainer,all);
            var path=new List<Vector3>();
            float Floor(Vector3 p) => Ground(p).y+.012f;
            void Lay(float fill)
            {
                GroundGear.Fill(tank,fill);
                var from=GroundKit.Outlet.From(pump.position,pump.rotation);
                var to=GroundKit.TankPort(fill).From(tank.transform.position,tank.transform.rotation);
                HomeCord.Haul(path,new List<Vector3>{from.At,to.At},from.Out,to.Out,GroundKit.HoseRadius,.12f,0,0,Floor);
                push.Lay(path);
            }
            var inlet=GroundKit.Suction.From(pump.position,pump.rotation);
            var pool=Ground(spot+flat*new Vector3(3.6f,0,1.9f))+Vector3.up*.05f;
            HomeCord.Haul(path,new List<Vector3>{inlet.At,pool},inlet.Out,Vector3.zero,GroundKit.HoseRadius,.2f,0,0,Floor);
            suck.Lay(path);
            strainer.SetPositionAndRotation(path[^1],Quaternion.LookRotation(path[^1]-path[^3]));
            var whole=Ground(spot)+Vector3.up*.2f;
            foreach(var (name,fill) in new[]{("empty",0f),("full",1f)})
            {
                Lay(fill);
                yield return Frames(3);
                yield return Still("kit-pump-work-"+name,whole+flat*new Vector3(1.9f,1.75f,-3.5f),whole+flat*new Vector3(-.5f,-.1f,0),Vector3.up,48);
            }
            yield return Still("kit-tank-port",tank.transform.TransformPoint(GroundKit.TankPort(1).At)+flat*new Vector3(.75f,.5f,-.9f),tank.transform.TransformPoint(GroundKit.TankPort(1).At),Vector3.up,38);
            yield return Still("kit-pump-work-far",whole+flat*new Vector3(4,1.7f,-9),whole,Vector3.up,30);
            UnityEngine.Object.Destroy(all.gameObject);
        }

        // Still pauses Expedition.LateUpdate. The port and plug last one frame.
        sealed class CablePainter : MonoBehaviour
        {
            void LateUpdate() { if(!game.enabled) game.Home.Draw(); }
        }

        [LookView("kit-cable")]
        static IEnumerator TripodCable(Vector3 spot,Vector3 light)
        {
            yield return Home();
            Helmet(false);
            var port=game.Hull.Port;
            var outwards=port.Facing*Vector3.forward;
            var side=port.Facing*Vector3.right;
            var hole=Ground(port.Contact+outwards*6);
            Place(hole+outwards*5,0);
            yield return Frames(45);
            const int slot=Inventory.BeltSize-1;
            var prior=game.Pack.Store.Slots[slot];
            game.Pack.Store.Slots[slot]=ItemStack.Of(Inventory.Tool.Tripod);
            var turn=Quaternion.LookRotation(outwards);
            game.Cutter.Deploy(Perch.Capture(game,hole,turn));
            var tripod=game.Cutter.Tripod;
            tripod.Bore.AddRod();
            tripod.Cable();
            yield return Frames(60);
            if(!tripod.Connected) throw new InvalidOperationException("No ship cable");
            var eye=hole+outwards*2.1f+side*3.3f+Vector3.up*1.45f;
            var painter=game.gameObject.AddComponent<CablePainter>();
            yield return Still("kit-cable",eye,hole-outwards*1.5f+Vector3.up*.93f,Vector3.up,42);
            UnityEngine.Object.Destroy(painter);
            game.Pack.Store.Slots[slot]=prior;
        }

        [LookView("kit-chute")]
        static IEnumerator TripodChute(Vector3 spot,Vector3 light)
        {
            yield return Home();
            Helmet(false);
            var flat=Daylight();
            Place(spot-flat*Vector3.forward*9,flat.eulerAngles.y);
            yield return Frames(60);
            var hole=Ground(spot);
            var turn=flat*Quaternion.Euler(0,150,0);
            using var drill=new GroundDrill(null);
            drill.Root.SetPositionAndRotation(hole,turn);
            drill.Pose(1,.64f,35,true,false);
            var box=FreightCase.Build(null);
            box.SetPositionAndRotation(Ground(hole+turn*GroundKit.BoxSpot)+Vector3.up*LeftCases.Stoop,turn);
            FreightCase.Condition(box,.22f,FreightKind.Ore,Matter.Quartz);
            drill.Drop(game.Tools,Matter.Quartz,drill.Root.InverseTransformPoint(box.position),.67f);
            yield return Still("kit-chute",hole+flat*new Vector3(1.35f,.95f,-1.7f),hole+turn*new Vector3(0,.48f,.79f),Vector3.up,38);
            UnityEngine.Object.Destroy(box.gameObject);
        }

        [LookView("kit-drill")]
        static IEnumerator GroundDrillView(Vector3 spot,Vector3 light)
        {
            yield return Home();
            Helmet(false);
            var flat=Daylight();
            Place(spot-flat*Vector3.forward*9,flat.eulerAngles.y);
            yield return Frames(60);
            using var drill=new GroundDrill(null);
            var rack=GroundGear.Build(Kit.Rack,null);
            var hole=Ground(spot);
            drill.Root.SetPositionAndRotation(hole,flat*Quaternion.Euler(0,150,0));
            rack.SetPositionAndRotation(Ground(spot+flat*new Vector3(-.85f,0,-.75f)),flat*Quaternion.Euler(0,15,0));
            Tell("kit-drill folded",drill.Root);
            Tell("kit-drill rack",rack);
            var seen=hole+Vector3.up*.75f;
            yield return Still("kit-drill-folded",seen+flat*new Vector3(.5f,.45f,-2.6f),seen-flat*Vector3.right*.25f-Vector3.up*.05f,Vector3.up,42);
            rack.gameObject.SetActive(false);
            yield return Borne("kit-drill-carried",drill.Root,GroundKit.DrillGrip().At,GroundKit.DrillCarried,hole,flat*Quaternion.Euler(0,150,0),flat);
            rack.gameObject.SetActive(true);

            // Each leg reaches the ground where it is.
            var turn=flat*Quaternion.Euler(0,150,0);
            drill.Root.SetPositionAndRotation(hole,turn);
            var reach=Vector3.zero;
            for(int k=0;k<4;k++) for(int i=0;i<3;i++)
            {
                var foot=hole+turn*GroundKit.LegFoot(i,1,reach[i]);
                reach[i]+=(foot.y-Ground(foot).y)/Mathf.Cos(GroundKit.Lean*Mathf.Deg2Rad);
            }
            var box=FreightCase.Build(null);
            var under=hole+turn*GroundKit.BoxSpot;
            box.SetPositionAndRotation(Ground(under)+Vector3.up*GroundKit.BoxSpot.y,turn);
            FreightCase.Condition(box,.55f,FreightKind.Ore,Matter.Iron);
            using var crew=new CrewSuit(game,3);
            foreach(var (name,sunk,first) in new[]{("start",.03f,true),("deep",.86f,false)})
            {
                drill.Pose(1,sunk,35,true,first,reach);
                for(int i=0;i<8;i++) { crew.Show(Ground(hole+flat*new Vector3(1.55f,0,1.1f)),flat*Quaternion.Euler(0,235,0),12,Vector3.zero,false,false,1/30f,outside:true); yield return Frames(1); }
                yield return Still("kit-drill-"+name,seen+flat*new Vector3(-1.1f,.7f,-3.9f),seen+Vector3.up*.2f,Vector3.up,46);
                if(first) Tell("kit-drill standing",drill.Root);
            }
            drill.Pose(1,.35f,35,true,false,reach);
            yield return Still("kit-drill-chute",hole+flat*new Vector3(1.35f,.95f,-1.7f),hole+turn*new Vector3(0,.52f,.65f),Vector3.up,40);
            yield return Still("kit-drill-head",hole+flat*new Vector3(-.75f,1.65f,-1.15f),hole+Vector3.up*1.3f,Vector3.up,40);
            yield return Still("kit-drill-table",hole+flat*new Vector3(-.5f,.55f,-.75f),hole+Vector3.up*.12f,Vector3.up,38);
            yield return Still("kit-drill-far",seen+flat*new Vector3(-4,1.2f,-9),seen,Vector3.up,26);
            UnityEngine.Object.Destroy(box.gameObject);
            UnityEngine.Object.Destroy(rack.gameObject);
        }
    }
}
