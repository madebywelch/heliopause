using System;
using System.IO;
using UnityEngine;
using Object=UnityEngine.Object;

namespace Heliopause
{
    public static partial class HomeChecks
    {
        public static void RobotBump()
        {
            var game=new GameObject("Pilot").AddComponent<Expedition>();
            game.transform.position=new Vector3(3,0,3);
            game.weather=new GameObject("Hull").AddComponent<Weather>();
            using var home=new HomeField(game);
            var saved=OceanWorld.FloorProbe;
            try
            {
                OceanWorld.FloorProbe=(double east,double north,out float y)=>{ y=20+.08f*(float)north; return true; };
                home.TestBump(Quiet);
                home.CrawlerChecks(Quiet);
            }
            finally
            {
                OceanWorld.FloorProbe=saved;
                Object.DestroyImmediate(game.weather.gameObject);
                Object.DestroyImmediate(game.gameObject);
                home.ClearTestRoot();
            }
            Debug.Log("PASS builder push completed");
        }
    }

    internal sealed partial class HomeField
    {
        internal void TestBump(Action<bool,string> check)
        {
            var site=new HomeSite { Anchor=new HomeAnchor { World=OceanWorld.World, Level=20 } };
            var charger=new HomeFitting { Id=1,Kind=HomeKind.Charger,X=13,Z=-1 };
            site.Fittings[1]=charger;
            var home=new GameObject("Home").transform;
            home.SetParent(Root,false);
            var v=new View { Site=site,Root=home,Awake=true,Yard=new RobotYard(home) };
            order.Add(v);
            var start=RobotPlan.Bay(charger,0);
            var body=new GameObject("Robot body").AddComponent<BoxCollider>();
            body.transform.SetParent(home,false);
            body.transform.localPosition=new(start.x,0,start.y);
            body.center=new Vector3(0,RobotModel.Size.y/2+.03f,.02f);
            body.size=new Vector3(RobotModel.Size.x,RobotModel.Size.y-.06f,RobotModel.Size.z);
            v.Yard.Solid[1]=new Collider[]{body,null};
            var nose=default(Bounds);
            var ship=ShipType.Swift;
            foreach(var b in ship.Form.Hull) if(b.max.z>nose.max.z) nose=b;
            foreach(var b in ship.Form.Fairings) if(b.max.z>nose.max.z) nose=b;
            var trike=VehicleSpec.Trike.Shape;
            var centre=body.transform.position+new Vector3(0,trike.Lift,-1.8f);
            var bow=body.transform.position+new Vector3(-nose.center.x,.34f-nose.center.y,-nose.max.z-.7f);
            Physics.SyncTransforms();
            // The front face presses in 40 mm. Parallel motion still separates the
            // boxes, but only the closing component can knock the builder over.
            void Hit(string name,bool hull,Vector3 velocity,bool laden=false,bool clear=false,bool blocked=false)
            {
                var crew=site.Crews[1]=new RobotCrew(1);
                var u=crew.Units[0];
                u.From=start;
                u.Task=laden?RobotTask.Plate:RobotTask.Parked;
                (u.Order,u.Time,u.Charge,u.Pace,u.Laden,u.Charging)=(3,.5f,.72f,1,laden,!laden);
                crew.Stand(0,charger);
                v.Yard.Seen[(1,0)]=(start,Vector2.zero);
                var shift=clear?Vector3.back*.25f:Vector3.zero;
                if(hull) HullContact(v,ship,bow+shift,Quaternion.identity,velocity);
                else if(velocity!=Vector3.zero) Bump(body,centre+shift,Quaternion.identity,trike.Half,velocity);
                else Brush(v,centre,Quaternion.identity,trike.Half,velocity);
                if(clear || blocked || velocity.z<0 || velocity==Vector3.zero)
                {
                    check(!Shove(v,crew,0,0) && crew.Revision==0 && u.Slip==Vector2.zero && u.Stands && u.Charging,name);
                    return;
                }
                Work(v,crew,charger,0,1f/60,false);
                var state=Pose(v,crew,charger,0,default,null,1f/60);
                check(u.Slip.y>.04f && u.Slip.y<=.4f && Mathf.Abs(u.Slip.x)<.001f && u.Stands==(velocity.z<Rush),name);
                check(crew.At[0]==start+u.Slip && Mathf.Abs(state.Position.z-crew.At[0].y)<.001f &&
                    Mathf.Abs(state.Position.y-crew.At[0].y*.08f)<.001f,name+" stays on the slope");
                check(crew.Revision==1 && !u.Charging && u.Pace==0 && u.Charge==.72f && u.Time==.5f &&
                    u.Task==(laden?RobotTask.Plate:RobotTask.Parked) && u.Order==3 && u.Laden==laden,name+" keeps the order and battery");
                using var reader=new BinaryReader(new MemoryStream(crew.Write()));
                check(RobotCrew.Read(reader,out var copy),name+" readable crew");
                copy.Stand(0,charger);
                var guest=copy.Units[0];
                check(copy.At[0]==crew.At[0] && guest.Fallen==u.Fallen && guest.Order==3 && guest.Laden==laden &&
                    guest.Task==u.Task && guest.Charge==u.Charge && !guest.Charging,name+" same on a guest");
                Debug.Log($"HOME {name} slide {u.Slip.y:F3} rise {state.Position.y:F4} tip {u.Fallen} guest {guest.Slip.y:F3}");
            }
            foreach(bool hull in new[]{false,true})
            {
                string label=hull?"Swift":"trike";
                Hit(label+" near miss",hull,Vector3.forward*4,clear:true);
                Hit(label+" stationary",hull,Vector3.zero);
                Hit(label+" departing",hull,Vector3.back);
                Hit(label+" parked nudge",hull,Vector3.forward*.5f);
                Hit(label+" glance",hull,Vector3.right*4,true);
                Hit(label+" hard strike",hull,Vector3.forward*4,true);
            }
            // A driver can continue to press. Each new contact starts where the last
            // one left the builder, all the way to the limit of a crew report.
            var rolling=site.Crews[1]=new RobotCrew(1);
            rolling.Stand(0,charger);
            for(int step=0;step<32;step++)
            {
                var state=Pose(v,rolling,charger,0,default,null,1f/60);
                body.transform.localPosition=state.Position;
                Brush(v,state.Position+new Vector3(0,trike.Lift,-1.8f),Quaternion.identity,trike.Half,Vector3.forward*.5f);
                bool moved=Shove(v,rolling,0,state.Position.y);
                check(moved==(step<30) && Mathf.Abs(rolling.Units[0].Slip.y-Mathf.Min(2.4f,(step+1)*.08f))<.001f,"continued push stays in bounds");
            }
            check(rolling.Revision==30,"a stationary builder stops sending updates");
            Debug.Log($"HOME continuous push {rolling.Units[0].Slip.y:F3} m in {rolling.Revision} reports");
            body.transform.localPosition=new(start.x,0,start.y);
            var wall=new GameObject("Wall").AddComponent<BoxCollider>();
            wall.transform.SetParent(home,false);
            wall.transform.localPosition=new(0,.5f,1.31f);
            Physics.SyncTransforms();
            Hit("wall behind the robot",false,Vector3.forward*.5f,blocked:true);
            var stopped=site.Crews[1]=new RobotCrew(1);
            stopped.Units[0].Slip=new Vector2(0,.273f);
            stopped.Stand(0,charger);
            var extra=Vector3.forward*.273f;
            body.transform.localPosition+=extra;
            wall.transform.localPosition+=extra;
            Physics.SyncTransforms();
            Bump(body,centre+extra,Quaternion.identity,trike.Half,Vector3.forward*.5f);
            check(!Shove(v,stopped,0,.273f*.08f) && stopped.Units[0].Slip.y==.273f,"blocked halfway through recovery");
            body.transform.localPosition-=extra;
            Object.DestroyImmediate(wall.gameObject);
            // Exercise ship detection from the pilot's velocity and deck frame.
            nose=default;
            foreach(var b in HullSweep.Hull) if(b.max.z>nose.max.z) nose=b;
            foreach(var b in HullSweep.Fairings) if(b.max.z>nose.max.z) nose=b;
            home.position=new Vector3(nose.center.x-start.x,nose.center.y-.34f,nose.max.z+.7f);
            game.Local.ManualEntry(0,0,20,Vector3.forward*.5f);
            game.StopTurn(Quaternion.identity);
            var local=site.Crews[1]=new RobotCrew(1);
            Watchful(v);
            check(Shove(v,local,0,0) && local.Units[0].Stands && local.At[0].y>.04f,"pilot hull direct contact");
            home.position=Vector3.zero;
            OceanWorld.FloorProbe=(double east,double north,out float y)=>{ y=north>.03?18:20; return true; };
            Hit("cliff behind the robot",true,Vector3.forward*.5f,blocked:true);
            game.Local.ManualEntry(0,0,24,Vector3.zero);
            var blast=site.Crews[1]=new RobotCrew(1);
            check(Shove(v,blast,0,0) && !blast.Units[0].Stands,"jet wash without hull contact");
        }
    }
}
