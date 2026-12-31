#if UNITY_EDITOR
using System;
using System.Collections;
using System.Linq;
using UnityEngine;
using UnityEngine.InputSystem;
using UnityEngine.Rendering;
using Tool=Heliopause.Inventory.Tool;

namespace Heliopause
{
    // Robots lay a pad beside the ship, asked for with real keys and watched
    // from first crate to last plate. home-robots takes the pictures, home-robots-mishaps
    // stands in their way, throws one over and takes the crates away.
    public static partial class HomeViews
    {
        static HomeSite Yard => Ledger.Sites.First(s=>s.Crews.Count>0 || s.Pads.Count>0);

        // Runs the homes alone, thirty steps a second, much faster than the clock.
        static IEnumerator Hurry(float seconds,Func<bool> until=null)
        {
            for(int i=0;i<seconds*30;i++)
            {
                game.Home.Tick(1/30f);
                if(until?.Invoke()==true) break;
                if(i%60==59) yield return frames(1);
            }
            yield return frames(2);
        }

        // The charger just bought becomes one from an older save: two robots, and 240 kg paid.
        const int TwinKg=240;
        static void Twin(HomeSite site)
        {
            var bay=site.Fittings.Values.Last(f=>f.Kind==HomeKind.Charger && f.Solo);
            Ledger.Provision(0,Ledger.Stock(0)-(TwinKg-HomeShape.Kg(bay)));
            bay.State=0;
            site.Fittings[bay.Id]=bay;
            site.Crews[bay.Id]=new RobotCrew(bay.Id);
            if(game.Home.Of(site) is HomeField.View view) view.Stale=true;
        }

        static Vector3 Flat(Vector3 p) => new(p.x,0,p.z);
        // A pair of clear half-metre grid points can straddle the corner
        // of a turned solar fitting. Check the connecting stretch too.
        static void ShortEdges()
        {
            var planner=new RobotWay();
            var path=new System.Collections.Generic.List<Vector2>();
            var goal=new Vector2(2.5f,0);
            bool Free(Vector2 p) => RobotWay.Off(p,new(1.25f,1.15f),45,Vector2.one*.4f)>=RobotWay.Wide;
            Require(planner.Find(Vector2.zero,goal,Free,path),"route past a solar corner");
            var start=Vector2.zero;
            foreach(var point in path)
            {
                int steps=Mathf.Max(1,Mathf.CeilToInt((point-start).magnitude/.02f));
                for(int i=0;i<=steps;i++)
                    if(!Free(Vector2.Lerp(start,point,i/(float)steps)))
                        throw new InvalidOperationException("Builder clips the solar corner");
                start=point;
            }
            Require(start==goal && !planner.Find(Vector2.zero,goal,p=>Mathf.Abs(p.x-1.25f)>.2f,path),
                "short edges clear the fitting and stop at a closed lane");
        }

        // One charger, real home steps and measured gaps. Seed only the
        // approaching routes. The host has to resolve every encounter.
        static IEnumerator RobotPassing()
        {
            ShortEdges();
            Clear();
            BinarySystem.Reset(0);
            yield return frames(10);
            var anchor=Find(4,4,.6f,0,0,24,50);
            anchor.East+=4.5;
            anchor.North+=9;
            HomeSite site=null;
            Must(ref site,anchor,HomeKind.Deck,K(0,0));
            Must(ref site,anchor,HomeKind.Door,K(0,0,0,HomeShape.South));
            var charger=new Vector3(0,0,-9);
            site.Plan(charger,out var e,out var n);
            Require(game.Home.Ground(anchor.World,e,n,out var y),"dry charger below the steps");
            charger.y=y-site.Anchor.Level;
            Fit(site,HomeKind.Charger,charger,0,HomeMount.Ground);
            Twin(site);
            place(World(site,new Vector3(-8.5f,.1f,-8.8f)),0);
            yield return Settle(40);
            var c=site.Crews.Values.Single();
            var bay=site.Fittings[c.Id];
            var boxes=new System.Collections.Generic.List<Collider>();
            void Fence(float x,float z,float width,float length)
            {
                var b=new GameObject("Builder lane");
                b.transform.SetParent(game.Home.Of(site).Root,false);
                b.transform.localPosition=new(x,.2f,z);
                var box=b.AddComponent<BoxCollider>();
                box.size=new(width,4,length);
                boxes.Add(box);
            }
            void Open()
            {
                foreach(var b in boxes) { b.enabled=false; UnityEngine.Object.Destroy(b.gameObject); }
                boxes.Clear();
            }
            void Start(int i,Vector2 from,Vector2 gate,bool outbound=false)
            {
                var u=c.Units[i]=new RobotUnit{ Half=(byte)i };
                u.Begin(outbound?RobotTask.Out:RobotTask.Home);
                (u.From,u.FromYaw)=(from,RobotPlan.Bearing(gate-from));
                var end=outbound?site.Pads[c.Pad].Out(site.Fittings[c.Pad],RobotPlan.Stand(i)):RobotPlan.Bay(bay,i,RobotPlan.Front);
                u.Way=new[] {gate,end};
                c.Stand(i,bay);
            }
            static bool Touch(Collider a,Collider b) =>
                Physics.ComputePenetration(a,a.transform.position,a.transform.rotation,b,b.transform.position,b.transform.rotation,out _,out _);
            float Run(string tag,int seconds,Func<bool> until=null,Vector2? parked=null)
            {
                Physics.SyncTransforms();
                float nearest=float.MaxValue,side=0;
                int ticks=0;
                while(ticks<seconds*20 && until?.Invoke()!=true)
                {
                    game.Home.Tick(.05f);
                    ticks++;
                    nearest=Mathf.Min(nearest,(c.At[0]-c.At[1]).magnitude);
                    if(parked is Vector2 fixedAt && (c.At[1]-fixedAt).sqrMagnitude>1e-6f)
                        throw new InvalidOperationException(tag+" moved the disabled partner");
                    var tracks=game.Home.Of(site).Yard.Solid[c.Id];
                    if(Touch(tracks[0],tracks[1])) throw new InvalidOperationException(tag+" bodies touch "+Tell(site));
                    for(int i=0;i<2;i++)
                    {
                        if(c.At[i].x is >1 and <5) side=Mathf.Max(side,-5-c.At[i].y);
                        foreach(var b in boxes) if(Touch(tracks[i],b)) throw new InvalidOperationException(tag+" hits fence "+Tell(site));
                    }
                }
                int steel=Ledger.Stock(0)+site.Stock+site.StandingKg+(int)PadWork.PlateKg*c.Units.Count(u=>u.Laden);
                Require(steel==HomeLedger.Issued && (until==null || until()),$"{tag} in {ticks*.05f:F2}s, gap {nearest:F2} m, {steel} kg, {Tell(site)}");
                return side;
            }
            game.enabled=false;
            try
            {
                var pushed=c.Units[0];
                var dock=RobotPlan.Bay(bay,0);
                pushed.Slip=Vector2.left*2.35f;
                game.Home.Of(site).Yard.Seen.Remove((c.Id,0));
                Fence(dock.x,dock.y,.4f,.4f);
                Run("occupied socket",5);
                Require(pushed.Help && !pushed.Charging && pushed.Slip.x< -2.3f,"no drift or charging through an obstruction");
                Open();
                Fence(dock.x-1.17f,dock.y+.92f,.16f,.28f);
                Run("return around the fence",24,()=>!pushed.Displaced);
                Require(!pushed.Help && (c.At[0]-dock).magnitude<.02f,"tracks back on the contacts");
                Open();

                Start(0,new(-.66f,-3),new(-.66f,-7.05f));
                Start(1,new(.66f,-3),new(.66f,-7.05f));
                Run("side by side into the charger",30,()=>c.Idle);
                // Recall both when only one reached the loading point.
                // Its partner still has to roll out before reversing.
                for(int i=0;i<2;i++)
                {
                    var front=RobotPlan.Bay(bay,i,RobotPlan.Front);
                    Start(i,front,front);
                    Start(1-i,RobotPlan.Bay(bay,1-i),RobotPlan.Bay(bay,1-i,RobotPlan.Front));
                    Run("recall from adjacent lanes",15,()=>c.Idle);

                    // A newly assigned builder reaches the loading point
                    // as the other starts reversing. Stop before pickup.
                    Start(i,front,front);
                    var order=c.Units[1-i]=new RobotUnit();
                    order.Begin(RobotTask.Frame);
                    order.Frame=new HomePart(K(0,0,0,HomeShape.South),HomeKind.Door,HomePart.Frame);
                    order.From=RobotPlan.Bay(bay,1-i);
                    order.Way=new[]{new Vector2(0,-4)};
                    order.Leg=1;
                    order.Pace=1;
                    Run("turn beside the docking lane",6,()=>order.Leg>1 && !c.Units[i].Out);
                }
                Start(0,new(-3,-5),new(3,-5));
                Start(1,new(3,-5),new(-3,-5));
                Run("opposed returns",30,()=>c.Idle);

                void Stop(float z)
                {
                    Start(0,new(-.66f,-3),new(-.66f,-7.05f));
                    Start(1,new(-.66f,z),new(.66f,-7.05f));
                    c.Units[1].Charge=0;
                    Run("no way through",16);
                    Require(c.Units[0].Held && c.Units[0].Help && c.Units[0].Pace==0,"waits for help without abandoning the trip");
                }
                Stop(-6.4f); // The destination itself is occupied.
                Fence(-1.8f,-5,.2f,34);
                Fence(.45f,-5,.2f,34);
                Stop(-5);
                Open();
                Run("around a stationary disabled partner when the side opens",35,()=>!c.Units[0].Out,c.At[1]);

                Fit(site,HomeKind.Pad,new Vector3(12,0,0),0,HomeMount.Ground);
                c.Pad=site.Pads.Keys.Single();
                var pad=site.Pads[c.Pad];
                pad.Sided=true;
                float Meet(string tag)
                {
                    c.Left=0;
                    Start(0,new(7,-5),new(0,-5));
                    Start(1,new(-1,-5),new(8,-5),true);
                    return Run(tag,35,()=>c.Units[0].Task!=RobotTask.Home && c.Units[1].Task==RobotTask.Plate);
                }
                Meet("outbound meets returning");
                // A single lane from x=-3 to x=6.5 with one recess from x=1 to x=5.
                Fence(0,-3.8f,30,.2f);
                Fence(.65f,-7.4f,.7f,2.6f);
                Fence(5.75f,-7.4f,1.5f,2.6f);
                Fence(3,-8.4f,4,.2f);
                Fence(-8,-7.4f,11,2.6f);
                Fence(-3,-5,.2f,3);
                Require(Meet("single lane")>=RobotWay.Passing,"one pulls into the recess");
                Open();

                var load=c.Units[1];
                if(!load.Laden) Run("take steel",20,()=>load.Laden);
                int plate=RobotPlan.Plate(load.Half,load.Order);
                float battery=load.Charge;
                (load.Fallen,load.Falls,load.Charge,load.Pace)=(90,2,0,0);
                var at=c.At[1];
                Start(0,at+new Vector2(-3,-1),at);
                Run("detour",10,()=>c.Units[0].Way[0]!=at);
                var saved=JsonUtility.FromJson<HomeRecord>(JsonUtility.ToJson(HomeRecord.Capture(Ledger,0)));
                HomeRecord.Restore(saved,Ledger,0,game.Home);
                game.Home.Tick(.05f);
                yield return frames(2);
                site=Yard;
                c=site.Crews.Values.Single();
                pad=site.Pads.Values.Single();
                Require(c.Units[1].Laden && !pad.Has(plate) && c.Units[0].Way[0]!=at,"paid rack and route survive Continue");
                Run("return past the load",40,()=>!c.Units[0].Out);
                Require(!c.Units[1].Stands && c.Units[1].Help,"no powered recovery on an empty battery");
                c.Units[1].Charge=battery;
                c.Raise(1,true);
                Run("place the paid plate",60,()=>pad.Has(plate));
            }
            finally { Open(); game.enabled=true; }
            yield return CrossingDoors();
        }

        // First door needs its second load while the other carries its first.
        // Neither can leave this as an ordinary trip home. A third is paid.
        static IEnumerator CrossingDoors()
        {
            Clear();
            Ledger.Provision(0);
            yield return frames(10);
            var anchor=Find(4,4,.6f,0,0,24,46);
            anchor.East+=6;
            anchor.North+=9;
            HomeSite site=null;
            for(int i=0;i<3;i++) Must(ref site,anchor,HomeKind.Deck,K(-i,0));
            var doors=new[]{-1,-2,0}.Select(x=>K(x,0,0,HomeShape.South)).ToArray();
            var run=doors.Select(k=>new HomeWish(new HomePart(k,HomeKind.Door,HomePart.Frame),default)).ToArray();
            Require(Ledger.Commit(new HomeEdit { Action=HomeAction.Set, Site=site.Id, Revision=site.Revision, Run=run },
                Free,out _)==HomeRefusal.None && doors.All(k=>site.Parts[k].Framed),"three framed doors");
            site.Plan(new Vector3(0,0,-9),out var e,out var n);
            Require(game.Home.Ground(anchor.World,e,n,out var y),"ground for the door crew");
            Fit(site,HomeKind.Charger,new Vector3(0,y-site.Anchor.Level,-9),0,HomeMount.Ground);
            place(World(site,new Vector3(-8.5f,.1f,-8.8f)),0);
            yield return Settle(40);
            var crew=site.Crews.Values.Single();
            int Stock()=>Ledger.Stock(0)+site.Stock;
            int Steel()=>game.Pack.Store.Holds(Tool.Steel)+game.Stores.Holds(Tool.Steel);
            int Wire()=>game.Pack.Store.Holds(Tool.Wire)+game.Stores.Holds(Tool.Wire);
            int initialSteel=Steel(), initialWire=Wire();
            void Paid(int orders,bool expanded)
            {
                int blocks=(expanded?785:885)-30*orders, steel=initialSteel-10*orders-(expanded?15:0);
                int wire=initialWire-(expanded?5:0);
                Require(Stock()==blocks && Steel()==steel && Wire()==wire,
                    $"{orders} door orders, expanded {expanded}: expected {blocks} blocks, {steel} steel, {wire} wire, got {Stock()}, {Steel()}, {Wire()}");
            }
            game.enabled=false;
            try
            {
                int ticks=0;
                bool parallel=false;
                for(;ticks<3600;ticks++)
                {
                    if(ticks==0 || ticks==40 || !parallel && !crew.Solo && site.Queued==null)
                    {
                        int number=ticks==0?0:ticks==40?1:2;
                        if(number==2)
                        {
                            parallel=site.WorkingOn(doors[0])==crew.Units[0] && site.WorkingOn(doors[1])==crew.Units[1];
                            Require(parallel,"two distinct claims on the original charger");
                        }
                        var face=site.Parts[doors[number]];
                        var order=game.Home.Submit(new HomeEdit { Action=HomeAction.Frame, Site=site.Id, Revision=site.Revision,
                            Key=face.Key, Found=face.Kind, FoundState=face.State });
                        Require(order==HomeRefusal.None &&
                            (number==0?site.WorkingOn(face.Key)!=null:site.Queued?.Key==face.Key),$"door order {number+1}, {order}");
                        Paid(number+1,!crew.Solo);
                    }
                    if(crew.Solo && site.Queued.HasValue && crew.Units[0].Laden)
                    {
                        var first=crew.Units[0];
                        var edit=new HomeEdit { Action=HomeAction.Expand, Kind=HomeKind.Charger, Site=site.Id, Revision=site.Revision, Fitting=crew.Id };
                        var no=game.Home.Submit(edit);
                        Require(no==HomeRefusal.None && !crew.Solo && crew.Units[0]==first && first.Laden && site.Queued?.Key==doors[1],
                            $"second dock during delivery, {no}");
                        Paid(2,true);
                        Require(game.Home.Submit(edit)==HomeRefusal.Changed,"reject a repeated second dock");
                        Paid(2,true);
                    }
                    game.Home.Tick(.05f);
                    if(crew.Solo) continue;
                    var tracks=game.Home.Of(site).Yard.Solid[crew.Id];
                    var a=tracks[0];
                    var b=tracks[1];
                    if(Physics.ComputePenetration(a,a.transform.position,a.transform.rotation,b,b.transform.position,b.transform.rotation,out _,out _))
                        throw new InvalidOperationException("Door crew contact "+Tell(site));
                    if(ticks>=80 && crew.Idle && !site.Queued.HasValue) break;
                }
                var charger=site.Fittings[crew.Id];
                Require(parallel && crew.Idle && crew.At[0]==RobotPlan.Bay(charger,0) && crew.At[1]==RobotPlan.Bay(charger,1) &&
                    !site.Queued.HasValue && doors.All(k=>!site.Parts[k].Framed),$"three doors and both builders home in {ticks*.05f:F2}s, {Tell(site)}");
                Paid(3,true);
                Require(Stock()+Steel()+Wire()+site.StandingKg==HomeLedger.Issued+initialSteel+initialWire,"all materials accounted for at dock");
            }
            finally { game.enabled=true; }
        }

        static string Tell(HomeSite site)
        {
            var line=new System.Text.StringBuilder();
            foreach(var crew in site.Crews.Values)
            {
                line.Append(site.Pads.TryGetValue(crew.Pad,out var pad)?$"pad {pad.Count}/{pad.Capacity} piles {pad.Pile[0]}+{pad.Pile[1]} seams {Convert.ToString(pad.Seams,2).Count(c=>c=='1')}  source {crew.Source}":$"no pad  source {crew.Source}");
                for(int i=0;i<crew.Units.Length;i++)
                {
                    var u=crew.Units[i];
                    line.Append(FormattableString.Invariant($" | {i}: {u.Task} half {u.Half} n{u.Order} leg {u.Leg}/{u.Legs.Count} {(u.Leg<u.Legs.Count?u.Legs[u.Leg].Kind.ToString():"-")} t{u.Time:F1} at {crew.At[i].x:F1},{crew.At[i].y:F1} yaw {crew.Yaw[i]:F0} {(u.Held?"HELD ":"")}{(u.Help?"HELP ":"")}{(u.Laden?"laden ":"")}{(u.Charging?"charging ":"")}{100*u.Charge:F0}% wait {u.Waits:F1} fallen {u.Fallen:F0}"));
                }
            }
            return line.ToString();
        }

        static Key RobotBuilderKey()
        {
            int builder=Array.FindIndex(game.Pack.Store.Slots,0,Inventory.BeltSize,s=>s.Item==Tool.Builder);
            Require(builder>=0,"the belt has a Builder");
            return Key.Digit1+builder;
        }

        static IEnumerator DrawRobotDigTool()
        {
            int slot=game.Pack.GripIndex;
            Require(slot>=0,"the belt has a multi-tool");
            yield return Tap(Key.Digit1+slot);
            Require(game.Pack.Holding(slot) && game.Pack.Mode==GripMode.Dig,"the multi-tool is in Dig mode");
        }

        // The tool opens on Shell. Use only the labels and shortcuts that a
        // new player sees. Nothing should be placed by turning a page.
        static IEnumerator FindRobots()
        {
            var hud=game.GetComponent<Instruments>();
            hud.enabled=true;
            press(new[]{Key.Q});
            yield return Pause(.5f);
            var wheel=game.Build.Wheel;
            Require(wheel.Open && wheel.Page==0,"Q opens the first page");
            yield return hold("home-robots-find");
            for(int i=1;i<HomeWheel.Pages.Length && HomeWheel.Pages[wheel.Page].name!="Robots";i++)
                yield return Click();
            Require(HomeWheel.Pages[wheel.Page].name=="Robots" && Ledger.Sites.Count==0,"clicking reaches Robots without building");
            press(new[]{Key.Q,Key.Digit2});
            yield return frames(1);
            press(new[]{Key.Q});
            yield return Pause(.5f);
            Require(wheel.Choice==HomeKind.Charger,"2 selects the robot");
            yield return hold("home-robots-wheel");
            int previous=game.Settings.text;
            try
            {
                game.Settings.text=1;
                yield return hold("home-robots-wheel-large");
                game.Settings.text=2;
                yield return hold("home-robots-wheel-largest");
                press(Array.Empty<Key>());
                yield return frames(2);
                Require(!wheel.Open,"the belt is free after releasing Q");
                yield return hold("home-robots-belt");
            }
            finally { game.Settings.text=previous; }
            hud.enabled=false;
            Require(game.Build.Kind==HomeKind.Charger && game.Pack.Held==Tool.Builder,"releasing Q equips the robot");
        }

        // Dry ground just outside the common-bed tolerance with its high
        // corner in reach of the earth mover.
        static HomeSite Rough()
        {
            var forest=game.weather.GetComponent<FloraField>();
            var bed=new HomeFitting { Kind=HomeKind.Pad, Mount=HomeMount.Ground };
            bed.Set(new Vector3(3,0,3),0);
            int dry=0,steep=0,paved=0,could=0;
            float peak=0;
            // Try the original failing site first, then search if the planet changes.
            for(int probe=0;probe<2400;probe++)
            {
                int i=(1666+probe)%2400;
                float r=21+i%26,a=i*2.399963f;
                var site=new HomeSite { Anchor=new HomeAnchor { World=OceanWorld.World, East=game.Latitude*OceanWorld.Radius+Mathf.Sin(a)*r-3,
                    North=game.SurfaceAngle*OceanWorld.Radius+Mathf.Cos(a)*r-3 } };
                var anchor=site.Anchor;
                if(!game.Home.Ground(anchor.World,anchor.East,anchor.North,out site.Anchor.Level) || site.Anchor.Level<1) continue;
                float low=1e5f,high=-1e5f;
                int px=0,pz=0;
                for(int x=0;x<=6;x++) for(int z=0;z<=12;z++)
                {
                    site.Plan(new Vector3(x,0,z),out var e,out var n);
                    if(!game.Home.Ground(anchor.World,e,n,out var y)) y=0;
                    if(y>high) (px,pz,high)=(x,z,y);
                    low=Mathf.Min(low,y);
                }
                if(low<.7f) continue;
                dry++;
                peak=Mathf.Max(peak,high-low);
                if(pz<=6 || high-low is <.299f or >.65f) continue;
                steep++;
                bool clear=true;
                var far=bed;
                far.Set(new Vector3(3,0,9),0);
                if(game.Home.Paves(site,bed,new PadWork { Lift=200 })!=HomeRefusal.None ||
                    game.Home.Paves(site,far,new PadWork { Lift=200 })!=HomeRefusal.None) continue;
                paved++;
                for(int x=-1;x<=7;x+=2) for(int z=-6;z<=12;z+=2)
                {
                    site.Plan(new Vector3(x,0,z),out var e,out var n);
                    if(forest.Stem(e,n,1.8f,out _,out _) || OceanWorld.OverlapsRock(e,n,1.4f)) clear=false;
                }
                if(!clear) continue;
                could++;
                var bay=new HomeFitting { Kind=HomeKind.Charger, Mount=HomeMount.Ground };
                bay.Set(new Vector3(3,0,-5),0);
                if(game.Home.Standing(site,bay)!=HomeRefusal.None) continue;
                Debug.Log($"LOOK grade candidate {i} at {anchor.East:F3}/{anchor.North:F3}, high {px}/{pz}, spread {high-low:F4}");
                return site;
            }
            throw new InvalidOperationException($"No dry rough strip, dry {dry} steep {steep} paved {paved} clear {could} max {peak}");
        }

        // A wide fill takes more earth than the previous cut freed. Try
        // again with the smaller brush, then test the measured boundary.
        static IEnumerator FineFill(HomeSite site,Vector2 low,float level)
        {
            const string less="Not enough earth. Use a smaller brush";
            float held=game.Cutter.Hopper;
            var target=new Vector3(low.x,level-site.Anchor.Level,low.y);
            Stand(World(site,target+Vector3.forward*2.35f+Vector3.up*.1f));
            yield return Settle(22);
            yield return Aim(World(site,target));
            IEnumerator Fill()
            {
                for(int i=0;i<22;i++) yield return Push();
                Pointer(false);
                yield return frames(25);
                for(int i=0;i<180 && !GroundDigest.Ready;i++) yield return frames(1);
                Require(GroundDigest.Ready,"the fill has settled");
            }
            string reason=null;
            void Heard(string message) => reason=message;
            var feet=game.transform.position;
            var saved=GroundLog.Capture();
            var before=GroundDigest.Of(site.Anchor.East,site.Anchor.North,6);
            game.Cutter.Said+=Heard;
            try { yield return Fill(); }
            finally { game.Cutter.Said-=Heard; }
            var rejected=GroundDigest.Of(site.Anchor.East,site.Anchor.North,6);
            float drift=Vector3.Distance(game.transform.position,feet);
            Debug.Log($"LOOK fill wide {held:R} to {game.Cutter.Hopper:R}, drift {drift:R}, {reason}, {before} to {rejected}");
            Require(reason==less && game.Cutter.Hopper==held && saved==GroundLog.Capture() && rejected.shape==before.shape && drift<.01f,
                "the wide brush leaves the pilot, balance and ground alone and tells the pilot why");
            for(int i=0;i<11;i++) yield return Tap(Key.LeftBracket);
            yield return Aim(World(site,target));
            yield return Fill();
            float after=game.Cutter.Hopper;
            var paid=GroundLog.Order[^1].Change;
            var changed=GroundDigest.Of(site.Anchor.East,site.Anchor.North,6);
            Debug.Log($"LOOK fill narrow brush {game.Cutter.Brush:F2}, {held:R} to {after:R}, {changed}");
            Require(after>0 && after<held && paid.Kind==GroundKind.Fill && paid.Fine && changed.shape!=before.shape,
                "a smaller brush lays real earth and debits the hopper");
            GroundLog.Restore(saved);
            var bill=GroundJudge.Now(site.Anchor.World,paid).poured;
            Require(bill>0 && held-bill==after,$"one measured debit of {bill:R} cubic metres");
            GroundLog.Restore(saved);
            float shortByOne=BitConverter.Int32BitsToSingle(BitConverter.SingleToInt32Bits(bill)-1);
            GroundJudge.Yield receipt=default;
            GroundJudge.Ask(site.Anchor.World,paid,y=>receipt=y,()=>shortByOne);
            for(int i=0;i<180 && !GroundJudge.Idle;i++) yield return frames(1);
            Require(GroundJudge.Idle && receipt.refusal==less && receipt.poured==0 && GroundLog.Capture()==saved,
                $"one float below the cost is refused, {shortByOne:R} available");
            GroundJudge.Ask(site.Anchor.World,paid,y=>receipt=y,()=>bill);
            for(int i=0;i<180 && !GroundDigest.Ready;i++) yield return frames(1);
            var exact=GroundDigest.Of(site.Anchor.East,site.Anchor.North,6);
            Require(GroundDigest.Ready && receipt.poured==bill && exact.order==changed.order && exact.shape==changed.shape,
                "an exact balance buys the same fill");
        }

        static IEnumerator BladePad()
        {
            Clear();
            BinarySystem.Reset(dusk()-2400);
            yield return frames(10);
            int steel=Ledger.Stock(0);
            var basecamp=LandingSite.ForCrew(151023,0);
            game.Local.Park(basecamp);
            game.StopTurn(basecamp.Pose);
            yield return frames(72);
            // The same 30.7 cm rise on the guest and host. Coordinates
            // are on the generated surface, relative to the landing site.
            var yard=new HomeSite { Anchor=new HomeAnchor { World=OceanWorld.World, Heading=60,
                East=basecamp.East+42.016, North=basecamp.North+39.281 } };
            Require(game.Home.Ground(yard.Anchor.World,yard.Anchor.East,yard.Anchor.North,out yard.Anchor.Level),"dry trial site");
            Vector3 At(float x,float z)
            {
                var p=new Vector3(x,0,z);
                yard.Plan(p,out var e,out var n);
                if(!game.Home.Ground(yard.Anchor.World,e,n,out float y)) throw new InvalidOperationException("No dry position");
                p.y=y-yard.Anchor.Level;
                return World(yard,p);
            }
            Stand(At(3,-2)+Vector3.up*.04f);
            yield return Settle(24);
            yield return Aim(At(3,0));
            yield return Tap(RobotBuilderKey());
            yield return Take(HomeKind.Charger);
            yield return Aim(At(3,-5));
            Require(game.Build.Ready,$"room for the paid pair, {game.Build.Why}");
            yield return Click();
            yield return frames(6);
            Twin(Yard);
            steel-=TwinKg;
            Require(Yard.Crews.Count==1 && Ledger.Stock(0)+Yard.Stock==steel,"a paid pair supplies the blade");
            Stand(At(0,-3)+Vector3.up*.04f);
            yield return Settle(12);
            yield return Take(HomeKind.Pad);
            yield return Aim(At(0,0));
            yield return Tap(Key.T);
            yield return Push();
            var b=game.Build;
            var grade=b.Grade;
            Require(grade!=null && grade.Valid && grade.Kg==6000,"the measuring tape is pinned");
            for(int i=0;i<7;i++) { Look(At(6,6)); yield return Push(); }
            Pointer(false);
            yield return frames(4);
            Require(grade.Width==6 && grade.Length==6,$"the drawn survey is 6 x 6 m, got {grade.Width} x {grade.Length}");
            yard=grade.Site;
            yield return Aim(At(2,2));
            Require(grade.Selected && !grade.Booked,"a fresh section is highlighted");
            Debug.Log($"LOOK grade first {b.Card} / {b.Note} / {b.Keys}, level {grade.Level:F3}");
            Require(Mathf.Abs(grade.Rise-.307f)<.01f,$"recorded 30.7 cm rise, measured {grade.Rise*100:F1} cm");
            Require(grade.Surface==HomeRefusal.Steep && !b.Keys.Contains("Click to order"),$"the single bed needs work, rise {grade.Rise:F4}, high {grade.High}, low {grade.Low}");
            int records=GroundLedger.Count;
            float held=game.Cutter.Hopper;
            yield return Click();
            Require(b.Last==HomeRefusal.Steep && Yard.Pads.Count==0 && Ledger.Stock(0)+Yard.Stock==steel &&
                records==GroundLedger.Count && held==game.Cutter.Hopper,"a rough single section is refused without spending steel or earth");
            Require(b.Keys.Contains("Grade and pave"),"the rough survey offers an explicit blade order beside the hand tool");
            var hud=game.GetComponent<Instruments>();
            hud.enabled=true;
            yield return hold("home-blade-order");
            hud.enabled=false;
            press(new[]{Key.LeftShift});
            yield return Click();
            press(Array.Empty<Key>());
            yield return frames(3);
            Require(b.Last==HomeRefusal.None && Yard.Pads.Count==1 && Yard.Pads.Values.First().Grading,
                $"Shift and click reserves one section without starting steel work, {b.Last}, {Tell(Yard)}");
            yield return Tap(Key.T);
            yield return Tap(RobotBuilderKey());
            var outside=At(-4,-1);
            Stand(outside+Vector3.up*.04f);
            yield return Settle(12);
            RobotCrew Crew() => Yard.Crews.Values.Single();
            PadWork Bed() => Yard.Pads.Values.Single();
            RobotUnit Unit() => Crew().Units.FirstOrDefault(u=>u.Task==RobotTask.Blade);
            string Say()
            {
                var u=Unit();
                return $"{Tell(Yard)} pass {Bed().Pass} paid {Bed().Count} strokes {GroundLedger.Count-records} quote {u?.Push?.Done}/{u?.Push?.Volume:R}/{u?.Push?.Fresh}";
            }
            // Close views use the same moving robot as the owner. The
            // front, side and broad views all hold the same instant.
            bool grass=only=="home-blade-grass";
            IEnumerator CuttingEdge(bool carrying)
            {
                var u=Unit();
                var v=game.Home.Of(Yard);
                var id=Crew().Id;
                int index=Array.IndexOf(Crew().Units,u);
                var robot=v.Yard.Models[id][index];
                var hull=robot.Root.Find("Hull");
                var soil=hull.Find("Earth against the blade");
                bool shown=soil && soil.gameObject.activeInHierarchy;
                Require(shown==carrying,"the visible pile follows the blade at both stops");
                var name=carrying?"loaded":"empty";
                var mark=hull.TransformPoint(0,.076f,BladePush.Reach+.08f);
                void Contact()
                {
                    var mesh=soil.GetComponent<MeshFilter>().sharedMesh;
                    var center=soil.TransformPoint(mesh.bounds.center);
                    var extent=Vector3.Scale(mesh.bounds.extents,soil.lossyScale);
                    Require(Shader.GetGlobalVector("_FloraSpoil").w==1,"one visible load touches the grass");
                    var frame=Shader.GetGlobalMatrixArray("_ToSpoil")[0];
                    var span=(Vector3)Shader.GetGlobalVectorArray("_SpoilHalf")[0];
                    Require(frame.MultiplyPoint3x4(center).sqrMagnitude<.000001f &&
                        Vector3.Dot(frame.MultiplyVector(soil.forward),Vector3.forward)>.999f &&
                        Vector3.Min(span,extent)==extent && Vector3.Distance(span,extent)<.025f,
                        $"contact tracks the visible load, {mesh.vertexCount} vertices, {center}, {extent}");
                }
                yield return shot($"home-blade-{name}-front",hull.TransformPoint(.065f,.39f,2.18f),mark,36);
                yield return shot($"home-blade-{name}-side",hull.TransformPoint(-1.43f,.32f,1.11f),mark,29);
                if(!carrying)
                {
                    Require(Shader.GetGlobalVector("_FloraSpoil").w==0,"no pressure from an empty blade");
                    bool Loading() => u.Leg<u.Legs.Count && u.Legs[u.Leg].Kind==RobotLeg.Sort.Blade &&
                        u.Time>=.40f*u.Legs[u.Leg].Seconds;
                    yield return Hurry(50,Loading);
                    game.enabled=false;
                    yield return frames(3);
                    game.enabled=true;
                    soil=hull.Find("Earth against the blade");
                    Require(Loading() && soil && soil.localScale.x is >.5f and <.94f,"a partial load before pushing");
                    Contact();
                    yield break;
                }
                Contact();
                // An observer between two host poses sees a short correction.
                // Offset only the last sighting. Leave the working robot alone.
                var seen=v.Yard.Seen[(id,index)];
                v.Yard.Seen[(id,index)]=(seen.at+Vector2.right*.28f,seen.lag);
                yield return Aim(mark);
                game.enabled=false;
                yield return hold("home-blade-pilot");
                game.enabled=true;
                Require(v.Yard.Seen[(id,index)].lag.magnitude>.04f,"the observer still sees the correction");
                Contact();
            }
            if(grass)
            {
                var material=new Material(Shader.Find("Heliopause/Flora")) { enableInstancing=true };
                try
                {
                    foreach(var pass in new[]{"Leaf","ShadowCaster","DepthOnly","DepthNormalsOnly"})
                    {
                        int index=material.FindPass(pass);
                        Require(index>=0,"foliage pass "+pass);
                        UnityEditor.ShaderUtil.CompilePass(material,index,true);
                    }
                    Require(!UnityEditor.ShaderUtil.ShaderHasError(material.shader),"all four foliage passes compile");
                }
                finally { UnityEngine.Object.Destroy(material); }
                bool Approach() => Unit() is RobotUnit u && u.Leg+1<u.Legs.Count &&
                    u.Legs[u.Leg+1].Kind==RobotLeg.Sort.Blade && !u.Legs[u.Leg].Push && u.Time>=.4f*u.Legs[u.Leg].Seconds;
                yield return Hurry(32,Approach);
                Require(Approach(),"the empty blade approaches the high point");
                yield return CuttingEdge(false);
            }
            bool Moving() => Unit() is RobotUnit u && u.Leg<u.Legs.Count && u.Legs[u.Leg].Push && u.Time>6f;
            // Time runs ahead of the worker that measures the load, some forty tries here.
            yield return Hurry(75,Moving);
            Debug.Log($"LOOK blade underway {Say()}");
            Require(Moving() && Unit().Litres is >0 and <=25 && Unit().Charge<1 && !Unit().Laden && Ledger.Stock(0)+Yard.Stock==steel &&
                game.Cutter.Hopper==held && GroundLedger.Count==records,"only the battery pays before delivery");
            IEnumerator BladeShot()
            {
                var u=Unit();
                var bay=Yard.Fittings[Crew().Id];
                int id=Array.IndexOf(Crew().Units,u);
                Crew().Stand(id,bay);
                var at=Crew().At[id];
                var pose=Quaternion.Euler(0,Crew().Yaw[id],0);
                var eye=World(Yard,new Vector3(at.x,bay.Position.y,at.y)+pose*new Vector3(-2.8f,1.55f,3f));
                var target=World(Yard,new Vector3(at.x,bay.Position.y+.53f,at.y)+pose*Vector3.forward*.25f);
                yield return shot("home-blade-push",eye,target,43);
            }
            yield return BladeShot();
            if(grass) yield return CuttingEdge(true);
            Stand(At(3,3)+Vector3.up*.04f);
            yield return Settle(12);
            yield return Hurry(28);
            Require(Unit() is { Held:true } && Bed().Count==0 && GroundLedger.Count==records &&
                game.Cutter.Hopper==held,$"a pilot entering the lane stops both halves of the transfer, {Say()}");
            var blocked=GroundLog.Capture();
            var saved=JsonUtility.ToJson(HomeRecord.Capture(Ledger,0));
            float paid=Unit().Charge;
            var leg=Unit().Leg;
            var load=Unit().Litres;
            GroundLog.Restore(blocked);
            HomeRecord.Restore(JsonUtility.FromJson<HomeRecord>(saved),Ledger,0,game.Home);
            yield return frames(16);
            Require(Unit() is { Held:true } && Unit().Litres==load && Unit().Leg==leg && Mathf.Abs(Unit().Charge-paid)<.003f &&
                GroundLog.Capture()==blocked && Ledger.Stock(0)+Yard.Stock==steel,"Continue restores the held leg, charge and untouched terrain");
            Stand(outside+Vector3.up*.04f);
            yield return Settle(10);
            for(int i=0;i<90 && GroundLedger.Count==records && Bed().Pass!=PadWork.ByHand;i++)
            {
                yield return Hurry(1,()=>GroundLedger.Count>records);
                if(i%10==0) Debug.Log($"LOOK blade resumed {Say()}");
            }
            Require(GroundLedger.Count==records+2 && game.Cutter.Hopper==held && Ledger.Stock(0)+Yard.Stock==steel,
                $"one push writes exactly two strokes, {Say()}");
            var closed=GroundLog.Capture();
            saved=JsonUtility.ToJson(HomeRecord.Capture(Ledger,0));
            GroundLog.Restore(closed);
            HomeRecord.Restore(JsonUtility.FromJson<HomeRecord>(saved),Ledger,0,game.Home);
            yield return frames(14);
            for(int i=0;i<180 && !GroundDigest.Ready;i++) yield return frames(1);
            Require(GroundLog.Capture()==closed && GroundDigest.Ready,"a saved completed push does not replay");
            for(int i=0;i<40 && Bed().Grading && Bed().Pass<PadWork.ByHand;i++)
            {
                yield return Hurry(10,()=>!Bed().Grading);
                Debug.Log($"LOOK blade grading {Say()}");
            }
            var first=Yard.Fittings[Yard.Pads.Keys.Single()];
            HomeFitting none=default;
            var no=HomeLedger.MeasureBed(Yard,game.Home,false,ref first,ref none,out var bottom,out var top);
            Require(!Bed().Grading && no==HomeRefusal.None && top.y-bottom.y<=PadWork.Uneven,
                $"the same 49 host readings accept the grade, rise {top.y-bottom.y:F4}, {Say()}");
            yield return Hurry(460,()=>Bed().Full && Crew().Idle);
            Require(Bed().Full && Crew().Idle && game.Cutter.Hopper==held && Ledger.Stock(0)+Yard.Stock==steel-16*Items.KitKg,
                $"the normal crew lays sixteen paid plates with the pilot canister untouched, {Say()}");
            yield return shot("home-blade-complete",World(yard,new Vector3(-6,8,-4)),World(yard,new Vector3(3,0,3)),52);
            if(grass)
            {
                Require(Shader.GetGlobalVector("_FloraSpoil").w==0,"the finished bed has no leftover load");
                yield return shot("home-blade-edge",World(yard,new Vector3(-1.65f,1.2f,2.4f)),World(yard,new Vector3(2.5f,.08f,2.6f)),56);
            }
            var finished=GroundLog.Capture();
            var strokes=GroundLog.Order.Skip(records).ToArray();
            GroundLog.Restore(blocked);
            Require(strokes.Length>=2 && strokes.Length%2==0,"every cut has a placement");
            for(int i=0;i<strokes.Length;i+=2)
            {
                var take=strokes[i];
                var give=strokes[i+1];
                var got=GroundJudge.Now(take.World,take.Change);
                float loose=0;
                GroundTool.Bank(ref loose,got);
                var placed=GroundJudge.Now(give.World,give.Change);
                Require(loose>0 && loose==placed.poured && loose<=.02501f,
                    $"pass {i/2+1} measured {got.Volume:R} m³ cut, {loose:R} loose, {placed.poured:R} placed");
            }
            Require(GroundLog.Capture()==finished && game.Cutter.Hopper==held,"ordinary ground receipts reproduce every transfer exactly");
        }

        static IEnumerator RoughPad()
        {
            Clear();
            BinarySystem.Reset(dusk()-900);
            yield return frames(10);
            int steel=Ledger.Stock(0);
            var yard=Rough();
            Vector3 At(float x,float z)
            {
                var p=new Vector3(x,0,z);
                yard.Plan(p,out var e,out var n);
                if(!game.Home.Ground(yard.Anchor.World,e,n,out float y)) throw new InvalidOperationException("No dry position");
                p.y=y-yard.Anchor.Level;
                return World(yard,p);
            }
            Stand(At(0,-3)+Vector3.up*.04f);
            yield return Settle(24);
            yield return Tap(RobotBuilderKey());
            yield return Take(HomeKind.Pad);
            yield return Aim(At(0,0));
            yield return Tap(Key.T);
            yield return Push();
            var b=game.Build;
            var grade=b.Grade;
            Require(grade!=null && grade.Valid && grade.Kg==6000,"the measuring tape is pinned");
            for(int i=0;i<7;i++) { Look(At(6,12)); yield return Push(); }
            Pointer(false);
            yield return frames(4);
            Require(grade.Width==6 && grade.Length==12,$"the drawn survey is 6 x 12 m, got {grade.Width} x {grade.Length}");
            yard=grade.Site;
            yield return Aim(At(2,2));
            Require(grade.Selected && !grade.Booked,"a fresh section is highlighted");
            Debug.Log($"LOOK grade first {b.Card} / {b.Note} / {b.Keys}, level {grade.Level:F3}");
            Require(grade.Surface==HomeRefusal.Steep && grade.High.y>6 && !b.Keys.Contains("Click to order"),$"the far half needs work, rise {grade.Rise:F4}, high {grade.High}, low {grade.Low}");
            var hud=game.GetComponent<Instruments>();
            hud.enabled=true;
            yield return hold("home-grade-before");
            yield return Click();
            Require(b.Last==HomeRefusal.Steep && Ledger.Sites.Count==0 && Ledger.Stock(0)==steel,$"the host rejects the rough section without spending steel, {b.Last}");
            float level=grade.Level;
            var low=grade.Low;
            int measured=grade.Revision;
            yield return frames(8);
            Require(grade.Revision==measured,"holding the survey steady reuses its terrain samples");
            int strokes=GroundLedger.Count;
            yield return DrawRobotDigTool();
            yield return Tap(Key.R);
            for(int i=0;i<7;i++) yield return Tap(Key.RightBracket);
            Require(game.Cutter.Free && game.Cutter.Levels && b.Grade==grade && grade.Selected,"the earth mover keeps the same section and cut marks");
            for(int step=0;step<8 && grade.Surface==HomeRefusal.Steep;step++)
            {
                var point=step%2==0?grade.High:grade.Low;
                float side=point.y>6?-2.35f:2.35f;
                Stand(At(point.x,point.y+side)+Vector3.up*.04f);
                yield return Settle(15);
                yield return Aim(World(yard,grade.FlagAt(point)));
                if(step==0) yield return hold("home-grade-mover");
                yield return Push();
                var hit=game.Home.Into(yard,game.Cutter.Contact);
                Require(game.Cutter.Doing==GroundTool.Work.Level && Vector3.Distance(hit,new Vector3(point.x,level-yard.Anchor.Level,point.y))<.01f,
                    $"aiming at a mark works the ground below it at the survey level, {hit}");
                for(int i=0;i<21;i++) yield return Push();
                Pointer(false);
                yield return frames(25);
                for(int i=0;i<180 && !GroundDigest.Ready;i++) yield return frames(1);
                Debug.Log($"LOOK grade after {step} rise {grade.Rise:F4} high {grade.High} low {grade.Low} strokes {GroundLedger.Count-strokes} hopper {game.Cutter.Hopper:F3}, surface {grade.Surface}");
            }
            Require(GroundDigest.Ready && GroundLedger.Count>strokes && grade.Level==level && game.Cutter.Hopper>0 && grade.Surface==HomeRefusal.None && grade.Rise<=PadWork.Uneven,"accepted real terrain strokes bring the strip within tolerance");
            yield return FineFill(yard,low,level);
            Require(Ledger.Stock(0)==steel && Ledger.Sites.Count==0,"grading alone neither spends steel nor preorders the pad");
            Stand(At(0,-3)+Vector3.up*.04f);
            yield return Settle(20);
            yield return Tap(RobotBuilderKey());
            yield return Aim(At(2,2));
            yield return frames(8);
            Require(b.Grade==grade && grade.Selected && b.Keys.Contains("Click to order"),"the same section can be ordered once corrected");
            yield return hold("home-grade-after");
            yield return Click();
            Require(b.Last==HomeRefusal.None && Ledger.Sites.Count==1 && Yard.Pads.Count==2 && Ledger.Stock(0)==steel,$"host accepts both halves, {b.Last}");
            yield return frames(3);
            Require(grade.Booked && !b.Keys.Contains("Click to order"),"an occupied bed no longer offers another order");
            yield return Tap(Key.T);
            yield return Take(HomeKind.Charger);
            Stand(At(3,-2)+Vector3.up*.04f);
            yield return Settle(16);
            yield return Aim(At(3,-5));
            Require(b.Ready,$"there is room for a pair, {b.Why}");
            yield return Click();
            Twin(Yard);
            Require(Yard.Crews.Count==1 && Ledger.Stock(0)+Yard.Stock==steel-TwinKg,"a paid pair starts with the real remaining steel");
            Stand(At(-4,0)+Vector3.up*.04f);
            yield return Tap(RobotBuilderKey());
            yield return Settle(15);
            int Laid() => Yard.Pads.Values.Sum(p=>p.Count);
            yield return Hurry(800,()=>Laid()==32 && Yard.Crews.Values.All(c=>c.Idle));
            Require(Laid()==32 && Yard.Crews.Values.All(c=>c.Idle) && Ledger.Stock(0)+Yard.Stock==steel-TwinKg-32*Items.KitKg,$"the raised strip is built and paid for, {Laid()} plates, {Tell(Yard)}");
            hud.enabled=false;
            yield return shot("home-grade-finished",World(yard,new Vector3(-6,8,-4)),World(yard,new Vector3(3,0,6)),56);
            var records=GroundLog.Capture();
            var homes=JsonUtility.ToJson(HomeRecord.Capture(Ledger,0));
            var before=GroundDigest.Of(yard.Anchor.East,yard.Anchor.North,14);
            GroundLog.Restore(records);
            HomeRecord.Restore(JsonUtility.FromJson<HomeRecord>(homes),Ledger,0,game.Home);
            yield return frames(25);
            for(int i=0;i<180 && !GroundDigest.Ready;i++) yield return frames(1);
            var after=GroundDigest.Of(yard.Anchor.East,yard.Anchor.North,14);
            Debug.Log($"LOOK grade reload {before} -> {after}");
            Require(GroundDigest.Ready && before.order==after.order && before.shape==after.shape && Laid()==32 && Ledger.Stock(0)+Yard.Stock==0,"the grade, paid plates and empty stock survive a ground and home reload");
        }

        // A survey spends no steel and adds no home. The only edit here is made
        // by the player, with the regular earth mover.
        static IEnumerator SurveyPad()
        {
            Clear();
            BinarySystem.Reset(dusk()-900);
            yield return frames(10);
            var draft=new HomeSite { Anchor=Find(7,14,3,.2f,0,22,48,true) };
            int steel=Ledger.Stock(0);
            place(World(draft,new Vector3(0,0,-4)),0);
            yield return Settle(30);
            yield return Tap(RobotBuilderKey());
            yield return Take(HomeKind.Pad);
            yield return Aim(World(draft,Vector3.zero));
            var b=game.Build;
            Require(b.Keys.Contains("T survey"),"the pad offers a survey");
            yield return Tap(Key.T);
            Require(b.DrawingSurvey && b.Card.Contains("Kestrel") && b.Card.Contains("200 plates"),"Kestrel survey, 15 x 30 m");
            yield return Tap(Key.T);
            Require(b.Card.Contains("Dray") && b.Card.Contains("312 plates"),"Dray survey, 18 x 39 m");
            yield return Click();
            yield return frames(5);
            var grade=b.Grade;
            Debug.Log($"LOOK survey '{b.Card}' '{b.Note}' '{b.Keys}'");
            Require(grade!=null && grade.Valid && grade.Plates==312 && grade.Kg==9360 && grade.Cut>0 && Mathf.Abs(grade.Cut-grade.Fill)<.1f,"balanced cut and fill for the full 312 plates");
            Require(Ledger.Stock(0)==steel && Ledger.Sites.Count==0,"no steel or robot order committed by a survey");
            var site=grade.Site;
            site.Plan(new Vector3(-1,0,1),out double east,out double north);
            Require(!grade.Inside(east,north),"outside the stake the level tool keeps its own slope");
            var hud=game.GetComponent<Instruments>();
            hud.enabled=true;
            yield return hold("home-survey-stakes");
            hud.enabled=false;
            yield return View("home-survey",site,new Vector3(36,28,4),new Vector3(9,0,20),49,false);
            yield return DrawRobotDigTool();
            yield return Tap(Key.R);
            Require(game.Cutter.Ready && game.Cutter.Levels && b.Grade==grade,"the earth mover inherits the stakes");
            float level=grade.Level;
            // Stand just downhill of a high point so the cut has material to remove.
            var high=Vector3.zero;
            for(int x=1;x<18;x++) for(int z=1;z<39;z++)
            {
                site.Plan(new Vector3(x,0,z),out east,out north);
                if(game.Home.Ground(OceanWorld.World,east,north,out float y) && y>level+high.y) high=new Vector3(x,y-level,z);
            }
            high.y+=level-site.Anchor.Level;
            place(World(site,high+new Vector3(0,0,-2)),0);
            yield return Settle(25);
            yield return Aim(World(site,high));
            int strokes=GroundLedger.Count;
            yield return Push();
            Require(game.Cutter.Doing==GroundTool.Work.Level && Mathf.Abs(game.Home.Into(site,game.Cutter.Contact).y+site.Anchor.Level-level)<.01f,"the brush cuts at the staked level");
            for(int i=0;i<35;i++) yield return Push();
            Pointer(false);
            yield return frames(25);
            Require(GroundLedger.Count>strokes && grade.Level==level,"grading enters the terrain ledger without chasing the new average");
            yield return Tap(RobotBuilderKey());
            yield return Tap(Key.T);
            Require(!b.DrawingSurvey && b.Grade==null && b.Card.StartsWith("Pad 6"),"T removes the grade and restores regular construction");
            place(World(draft,new Vector3(0,0,-4)),0);
            yield return Settle(25);
            yield return Aim(World(draft,Vector3.zero));
            yield return Tap(Key.T);
            yield return Push();
            var custom=b.Grade;
            Require(custom!=null && custom.Kg==6000,"the shorter preset starts with 200 plates");
            // The sight line stops on the hillside before the anchor plane.
            var tip=new Vector3(8.7f,0,12.3f);
            custom.Site.Plan(tip,out east,out north);
            Require(game.Home.Ground(OceanWorld.World,east,north,out var ground),"the drag ends on dry terrain");
            tip.y=ground-custom.Site.Anchor.Level;
            var corner=World(custom.Site,tip);
            Debug.Log($"LOOK survey second corner {tip}");
            for(int i=0;i<6;i++) { Look(corner); yield return Push(); }
            Pointer(false);
            yield return frames(3);
            Debug.Log($"LOOK dragged '{b.Card}' '{b.Note}'");
            Require(custom.Width==9 && custom.Length==12 && custom.Plates==48 && custom.Kg==1440,"dragging measures in 3 m bays");
            yield return Tap(Key.T);
            Require(Ledger.Sites.Count==0 && Ledger.Stock(0)==steel && b.Grade==null,"clearing both surveys leaves stock intact");
        }

        static void SurveyLayout()
        {
            // The same survey can be drawn against any heading of an existing home.
            var home=new HomeSite { Anchor=new HomeAnchor { World=OceanWorld.World } };
            foreach(var (width,length,count) in new[] { (15,30,200),(18,39,312),(9,9,36) })
            {
                bool clear=true;
                for(int yaw=0;yaw<360;yaw+=15)
                {
                    var plan=new PadSurvey { Width=width, Length=length, Valid=true };
                    plan.Site.Anchor=new HomeAnchor { World=OceanWorld.World, Heading=yaw };
                    var all=new System.Collections.Generic.List<HomeFitting>();
                    int parts=0;
                    for(int x=1;x<width;x+=3) for(int z=1;z<length;z+=3)
                    {
                        plan.Select(new Vector3(x,0,z));
                        var f=plan.Section(home);
                        if(all.Contains(f)) continue;
                        parts+=plan.SectionPlates;
                        all.Add(f);
                        if(!plan.Pair) continue;
                        f.Set(f.Position+f.Rotation*Vector3.forward*6,f.Yaw*HomeFitting.Turn);
                        all.Add(f);
                    }
                    clear&=parts==count;
                    for(int i=1;i<all.Count;i++) for(int j=0;j<i;j++)
                        clear&=!HomeShape.Meets(all[i],all[j]);
                }
                Require(clear,$"{width} x {length} m maps to {count} plates at all 24 headings without overlap");
            }
        }

        static IEnumerator EdgePad()
        {
            Clear();
            SurveyLayout();
            BinarySystem.Reset(dusk()-900);
            yield return frames(10);
            var draft=new HomeSite { Anchor=Find(4,4,.15f,0,0,20,42) };
            Vector3 On(float x,float z)
            {
                var p=new Vector3(x,0,z);
                draft.Plan(p,out double e,out double n);
                if(game.Home.Ground(OceanWorld.World,e,n,out float y)) p.y=y-draft.Anchor.Level;
                return World(draft,p);
            }
            place(On(0,-3),0);
            yield return Settle(30);
            yield return Tap(RobotBuilderKey());
            yield return Take(HomeKind.Charger);
            yield return Aim(On(4.5f,-4));
            Require(game.Build.Ready,$"charger alongside the site, {game.Build.Why}");
            yield return Click();
            var site=Yard;
            Twin(site);
            int initial=Ledger.Stock(0);
            Require(initial==960,"the starter has 960 kg after paying for its pair");
            yield return Take(HomeKind.Pad);
            yield return Aim(On(0,0));
            yield return Tap(Key.T);
            yield return Push();
            var b=game.Build;
            var grade=b.Grade;
            Require(grade?.Valid==true,"survey pinned on dry land");
            var mark=World(grade.Site,new Vector3(9,0,9));
            for(int i=0;i<5;i++) { Look(mark); yield return Push(); }
            Pointer(false);
            yield return frames(4);
            Require(grade.Width==9 && grade.Length==9,$"9 x 9 m site, got {grade.Width} x {grade.Length}");
            IEnumerator Order(float x,float z,int cost,int parts)
            {
                yield return Aim(World(grade.Site,new Vector3(x,0,z)));
                Debug.Log($"LOOK edge selection {b.Card} {b.Keys}");
                Require(b.SurveyKg==cost && b.Card.Contains($"{cost/30} plates"),$"the tool shows the selected {cost} kg section");
                if(parts==2)
                {
                    var hud=game.GetComponent<Instruments>();
                    hud.enabled=true;
                    yield return hold("home-edge-order");
                    hud.enabled=false;
                }
                yield return Click();
                yield return frames(3);
                Require(site.Pads.Count==parts && b.Grade==grade,$"section {parts} joins the same stakes, {b.Last}");
            }
            yield return Order(3,3,480,1);
            Require(grade.Booked && b.Keys.Contains("Already marked"),"the cursor identifies a booked section");
            yield return Click();
            Require(site.Pads.Count==1 && b.Last==HomeRefusal.None,"clicking a booked section issues no duplicate order");
            yield return Order(7.5f,2,240,2);
            yield return Order(7.5f,7.5f,120,3);
            yield return Order(2,7.5f,240,4);
            var ids=site.Pads.Keys.OrderBy(id=>id).ToArray();
            Require(site.Pads.Values.Sum(p=>p.Capacity)==36 && site.Pads[ids[2]].Capacity==4,"four reservations cover 36 positions");
            var request=new HomeEdit { Action=HomeAction.Section, Kind=HomeKind.Pad, Spot=site.Fittings[ids[1]], Site=site.Id };
            using(var reader=new System.IO.BinaryReader(new System.IO.MemoryStream(CrewHomes.Encode(request))))
            {
                reader.ReadByte();
                Require(CrewHomes.Decode(reader,out var heard) && heard.Spot.State==PadWork.Edge && Ledger.Commit(heard,Free,out _)==HomeRefusal.Room,"the host rejects an edge duplicate");
            }
            request.Spot.State=99;
            Require(Ledger.Commit(request,Free,out _)==HomeRefusal.Changed && site.Pads.Count==4,"invalid section rejected before any debit");
            yield return Tap(Key.T);
            yield return Tap(RobotBuilderKey());
            place(On(-5,3),70);
            yield return frames(5);
            RobotCrew Pair() => site.Crews.Values.First();
            int Laid() => site.Pads.Values.Sum(p=>p.Count);
            int Paid() => Laid()+Pair().Units.Count(u=>u.Laden);
            yield return Hurry(420,()=>Pair().Pad==ids[1] && Pair().Units.Any(u=>u.Laden));
            Debug.Log($"LOOK edge first transfer {Laid()} {Tell(site)}");
            Require(site.Pads[ids[0]].Full && Pair().Pad==ids[1] && Pair().Units.Any(u=>u.Laden),"the edge receives a real plate on the robot");
            int paid=Paid();
            var saved=JsonUtility.FromJson<HomeRecord>(JsonUtility.ToJson(HomeRecord.Capture(Ledger,0)));
            var corrupt=saved.Sites.Single();
            var bytes=Convert.FromBase64String(corrupt.Works);
            for(int k=0;k<bytes[1];k++)
            {
                int at=2+k*PadWork.Bytes;
                if((bytes[at]|bytes[at+1]<<8)==ids[1]) bytes[at+2]|=1;
            }
            corrupt.Works=Convert.ToBase64String(bytes);
            Require(!HomeRecord.Read(corrupt,0,out _),"invalid edge progress cannot erase paid plates on Continue");
            HomeRecord.Restore(saved,Ledger,0,game.Home);
            site=Yard;
            Require(paid==Paid() && Pair().Pad==ids[1] && site.Pads[ids[1]].Capacity==8 && site.Pads[ids[2]].Capacity==4 && Ledger.Stock(0)+site.Stock+Paid()*Items.KitKg==initial,"Continue restores paid plates and both smaller footprints");
            var guest=new HomeLedger();
            var copy=new HomeSite { Id=site.Id,Anchor=site.Anchor };
            Require(HomeCode.Fittings(copy,HomeCode.Fittings(site)) && RobotCode.Read(copy,RobotCode.Write(site)) && copy.Pads[ids[1]].Capacity==8 && copy.Pads[ids[2]].Capacity==4,"guest snapshot has the same edge and corner");
            guest.Adopt(copy,Free);
            yield return Hurry(55,()=>Laid()>=17);
            var packet=CrewHomes.Robots(site,Pair());
            bool Receive(byte[] bytes)
            {
                using var wire=new System.IO.BinaryReader(new System.IO.MemoryStream(bytes));
                wire.ReadByte();
                return CrewHomes.Hears(guest,wire);
            }
            Require(Laid()>=17 && Receive(packet) && copy.Pads[ids[1]].Laid==site.Pads[ids[1]].Laid && copy.Pads[ids[1]].Capacity==8,"live progress keeps the edge narrow");
            var before=copy.Pads[ids[1]].Laid;
            packet[5]|=1; // First column, outside a narrow section.
            Require(!Receive(packet) && copy.Pads[ids[1]].Laid==before,"an out-of-bounds plate cannot enter the guest copy");
            yield return Hurry(720,()=>Laid()==32 && Pair().Idle);
            Debug.Log($"LOOK edge shortage {Laid()} {Tell(site)}");
            Require(Laid()==32 && site.Pads[ids[1]].Count==8 && site.Pads[ids[2]].Count==4 && site.Pads[ids[3]].Count==4 && Pair().Idle,"the final edge pauses with four unpaid plates missing");
            Require(Ledger.Stock(0)+site.Stock==0 && Paid()==32,"32 crates consumed, no duplicate debit");
            HomeRefusal Lift(ushort id) => Ledger.Commit(new HomeEdit { Action=HomeAction.Remove, Site=site.Id, Fitting=id, Found=HomeKind.Pad },Free,out _);
            Require(Lift(ids[2])==HomeRefusal.None && Ledger.Stock(0)+site.Stock==120,"taking up the corner returns only its four plates");
            yield return Hurry(300,()=>site.Pads.Values.All(p=>p.Full) && Pair().Idle);
            Require(Laid()==32 && site.Pads.Values.All(p=>p.Full) && Pair().Idle && Ledger.Stock(0)+site.Stock==0,"returned corner plates finish the last rotated edge");
            var actual=site.Pads.SelectMany(p=>Enumerable.Range(0,16).Where(p.Value.Has).Select(i=>p.Value.Place(site.Fittings[p.Key],i))).ToArray();
            Require(actual.All(a=>actual.Count(b=>(a-b).sqrMagnitude<1.48f*1.48f)==1),"each paid plate has its own position");
            yield return View("home-edge",grade.Site,new Vector3(14,10,-7),new Vector3(4,0,4),50,false);
            foreach(var id in ids.Where(id=>id!=ids[2])) Require(Lift(id)==HomeRefusal.None,"the remaining section lifts");
            Require(Ledger.Stock(0)+site.Stock==initial,"all paid steel returned exactly once");
        }

        // Rounding one route corner used to turn a 0.45 degree bend into a
        // separate leg. The stored clock then referred to the wrong movement.
        static void CrewTravel()
        {
            var bay=new HomeFitting { Id=1, Kind=HomeKind.Charger, Mount=HomeMount.Ground };
            var bed=new HomeFitting { Id=2, Kind=HomeKind.Pad, Mount=HomeMount.Ground };
            bay.Set(Vector3.zero,15);
            bed.Set(new Vector3(1.1f,0,10.15f),15);
            var pad=new PadWork();
            var crew=new RobotCrew(bay.Id) { Pad=bed.Id };
            var u=crew.Units[1];
            u.Begin(RobotTask.Out);
            u.From=RobotPlan.Bay(bay,1);
            u.FromYaw=15;
            u.Half=1;
            u.Way=new[]{RobotPlan.Bay(bay,1,RobotPlan.Front),pad.Out(bed,RobotPlan.Stand(1))};
            RobotPlan.Compile(u,1,bay,bed,pad);
            u.Leg=(byte)u.Legs.FindLastIndex(l=>l.Kind==RobotLeg.Sort.Move);
            u.Time=1.7f;
            crew.Stand(1,bay);
            using var bytes=new System.IO.BinaryReader(new System.IO.MemoryStream(crew.Write()));
            Require(RobotCrew.Read(bytes,out var read),"travelling pair decodes");
            var v=read.Units[1];
            RobotPlan.Compile(v,1,bay,bed,pad);
            read.Stand(1,bay);
            float gap=(crew.At[1]-read.At[1]).magnitude;
            Require(v.Legs.Count==u.Legs.Count && v.Legs[v.Leg].Kind==RobotLeg.Sort.Move && gap<.02f,$"same outbound leg after Continue or crew update, gap {gap:F3} m");
        }

        static HomeSite TwoPairs()
        {
            var yard=new HomeSite { Id=1, Anchor=new HomeAnchor { Level=1 } };
            for(ushort i=1;i<=2;i++)
            {
                var charger=new HomeFitting { Id=i, Kind=HomeKind.Charger, Mount=HomeMount.Ground };
                var bed=new HomeFitting { Id=(ushort)(2+i), Kind=HomeKind.Pad, Mount=HomeMount.Ground };
                charger.Set(new Vector3(i*12,0,0),0);
                bed.Set(new Vector3(i*12,0,10),0);
                yard.Fittings.Add(i,charger);
                yard.Fittings.Add(bed.Id,bed);
                yard.Crews.Add(i,new RobotCrew(i) { Pad=bed.Id });
                var pad=new PadWork { Laid=1, Sided=true };
                pad.Pile[0]=7;
                pad.Pile[1]=8;
                yard.Pads.Add(bed.Id,pad);
            }
            yard.Stock=30*Items.KitKg;
            return yard;
        }

        static void CrewStock()
        {
            var yard=TwoPairs();
            // Away from ship supplies. The first charger is already on
            // section four when the other takes priority on section three.
            yard.Anchor=new HomeAnchor { World=OceanWorld.World, East=game.Latitude*OceanWorld.Radius+350, North=game.SurfaceAngle*OceanWorld.Radius, Level=1 };
            yard.Crews[1].Pad=4;
            yard.Crews[2].Pad=0;
            yard.Stock=8*Items.KitKg;
            foreach(var p in yard.Pads.Values) p.Pile[0]=p.Pile[1]=0;
            Ledger.Adopt(yard,Free);
            game.Home.Tick(.1f);
            int Pile(ushort id) => yard.Pads[id].Pile[0]+yard.Pads[id].Pile[1];
            Require(yard.Crews[2].Pad==3 && yard.Stock==8*Items.KitKg && Pile(3)==8 && Pile(4)==0,
                $"eight crates stand at only one section after dispatch, {Pile(3)} and {Pile(4)}");
            Ledger.Drop(yard);
        }

        static void RackStock()
        {
            var ledger=new HomeLedger();
            var yard=TwoPairs();
            ledger.Provision(0,0);
            ledger.Adopt(yard,Free);
            int initial=yard.Stock+yard.StandingKg;
            var guest=TwoPairs();
            var other=guest.Crews[2].Units[0];
            var seen=yard.Crews.ToDictionary(c=>c.Key,c=>c.Value.Revision);
            var unit=yard.Crews[1].Units[0];
            Require(ledger.Fetch(yard,Free),"one plate paid from the yard");
            unit.Laden=true;
            yard.Pads[3].Pile[0]--;
            yard.Crews[1].Revision++;
            var receipt=RobotCode.Write(yard,seen);
            var full=RobotCode.Write(yard);
            for(int n=0;n<2;n++)
            {
                guest.Stock=yard.Stock;
                Require(RobotCode.Read(guest,receipt) && guest.Crews[1].Units[0].Laden && guest.Pads[3].Pile[0]==6 &&
                    guest.Crews[2].Units[0]==other && guest.Stock+guest.StandingKg+Items.KitKg==initial && receipt.Length<full.Length,
                    $"receipt {n+1} keeps one paid rack and leaves the second crew alone, {receipt.Length} of {full.Length} bytes");
            }
            var cancel=new HomeEdit { Action=HomeAction.Remove, Site=yard.Id, Fitting=1, Found=HomeKind.Charger };
            Require(ledger.Commit(cancel,Free,out _)==HomeRefusal.None && !unit.Laden &&
                ledger.Stock(0)+yard.Stock+yard.StandingKg==initial,"packing the charger returns the carried plate");
            Require(ledger.Commit(cancel,Free,out _)!=HomeRefusal.None && ledger.Stock(0)+yard.Stock+yard.StandingKg==initial,
                "a second cancellation cannot pay for it twice");
        }

        static void PackPair()
        {
            var yards=new HomeLedger();
            var yard=TwoPairs();
            yards.Provision(0,0);
            yards.Adopt(yard,Free);
            var gate=yard.Fittings[2];
            Require(yard.Available(yard.Crews[2],yard.Fittings[4]),"separate lanes let both pairs depart");
            gate.Set(new Vector3(12,0,2),0);
            yard.Fittings[2]=gate;
            Require(!yard.Available(yard.Crews[2],yard.Fittings[4]),"a second pair waits at a gate on the first loading lane");
            yard.Crews[1].Pad=1;
            Require(yard.Available(yard.Crews[2],yard.Fittings[4]),"an obsolete assignment to a non-pad fitting cannot block another pair");
            yard.Crews[1].Pad=3;
            var take=new HomeEdit { Action=HomeAction.Remove, Site=yard.Id, Fitting=1, Found=HomeKind.Charger };
            Require(yards.Commit(take,Free,out _)==HomeRefusal.None,"one pair packs while another remains assigned");
            var idle=yard.Pads[3];
            var busy=yard.Pads[4];
            Require(yard.Stock==15*Items.KitKg && yards.Stock(0)==15*Items.KitKg+TwinKg &&
                idle.Count==1 && busy.Count==1 && busy.Pile[0]+busy.Pile[1]==15,"only the loose stacks and charger return");
            Require(idle.Pile[0]+idle.Pile[1]==0,"no crates remain beside the abandoned section");
            idle.Pile[0]=3; // Data left by a previous version.
            var saved=JsonUtility.FromJson<HomeRecord>(JsonUtility.ToJson(HomeRecord.Capture(yards,0)));
            HomeRecord.Restore(saved,yards,0,Free);
            var read=yards.Find(1);
            Require(read!=null && read.Pads[3].Pile[0]==0 && read.Pads[4].Pile[1]==8 && read.Stock==yard.Stock,
                "Continue discards an old unassigned pile without charging or refunding it");
            var copy=new HomeSite { Id=yard.Id, Anchor=yard.Anchor };
            Require(HomeCode.Fittings(copy,HomeCode.Fittings(yard)) && RobotCode.Read(copy,RobotCode.Write(yard)),"guest reads the older yard");
            new HomeLedger().Adopt(copy,Free);
            Require(copy.Pads[3].Pile[0]==0 && copy.Pads[4].Pile[1]==8 && copy.Pads[3].Count==1,"guest keeps paid plates and the staffed stacks only");
        }

        // One order from the builder, with the ordinary stock, a second
        // trip for the last 5 kg and a save while somebody blocks the lane.
        static IEnumerator FitFrame()
        {
            Clear();
            var initialBars=game.Home.Bars(null);
            BinarySystem.Reset(0);
            yield return frames(10);
            Require(Ledger.Stock(0)==HomeLedger.Issued,"ordinary starting stock");
            var plot=new HomeSite { Anchor=Find(4,4,.6f,0,0,24,50) };
            Vector3 On(HomeSite home,float x,float z)
            {
                home.Plan(new Vector3(x,0,z),out var e,out var n);
                if(!game.Home.Ground(OceanWorld.World,e,n,out var y)) throw new InvalidOperationException("No dry ground");
                return World(home,new Vector3(x,y-home.Anchor.Level,z));
            }
            place(On(plot,4.5f,3.8f),0);
            yield return Settle(30);
            var builderKey=RobotBuilderKey();
            yield return Tap(builderKey);
            Require(game.Build.Active,"the Builder is active");
            var corner=On(plot,4.5f,9);
            yield return Draw(corner,corner);
            yield return Drop();
            yield return frames(36);
            var site=Ledger.Sites.Single();
            Require(site.Waiting(out _)==6 && site.Rooms.Count==0,"a drawn room still stands open");
            yield return Take(HomeKind.Charger);
            yield return Aim(On(site,0,-9));
            yield return Click();
            yield return frames(8);
            Twin(site);
            Require(site.Crews.Count==1 && site.StandingKg==270,"the charger belongs to the room");
            var window=K(0,0,0,HomeShape.South);
            var door=K(0,1,0,HomeShape.South);
            IEnumerator Change(ushort key,HomeKind kind)
            {
                yield return Take(kind);
                yield return Aim(World(site,HomeShape.Centre(key)+Vector3.up*1.2f));
                yield return Click();
                yield return frames(4);
                Require(site.Parts[key].Kind==kind && site.Parts[key].Framed,$"a frame for the {kind}");
            }
            Stand(On(site,0,4.8f)+Vector3.up*.04f);
            yield return Settle(12);
            yield return Change(door,HomeKind.Door);
            Stand(On(site,0,-5.2f)+Vector3.up*.04f);
            yield return Settle(12);
            var hud=game.GetComponent<Instruments>();
            hud.enabled=true;
            only+=",home-frame-wheel";
            press(new[]{Key.Q});
            yield return frames(3);
            Require(game.Build.Choosing && game.Build.Bars.Steel==initialBars.Steel-30-15 && game.Build.Bars.Glass==50,"the wheel counts the bars in the stores");
            yield return hold("home-frame-wheel");
            press(Array.Empty<Key>());
            yield return frames(3);
            yield return Change(window,HomeKind.Window);
            only+=",home-frame-quote,home-frame-working,home-frame-load,home-frame-weld,home-frame-lift,home-frame-closed";
            Require(game.Build.Note.Contains("send robot") && game.Build.Note.Contains("25 blocks + 10 glass"),"the order quotes the window's balance");
            yield return hold("home-frame-quote");
            IEnumerator Send()
            {
                yield return Down(Key.LeftAlt,Key.E);
                press(Array.Empty<Key>());
                yield return frames(3);
            }
            var pair=site.Crews.Values.Single();
            RobotUnit Unit()=>site.WorkingOn(window);
            bool Step(RobotLeg.Sort step)=>Unit() is RobotUnit u && u.Leg<u.Legs.Count && u.Legs[u.Leg].Kind==step;
            yield return Send();
            Require(Unit()!=null && site.Waiting(out int due)==6 && due==190 && site.Rooms.Count==0 &&
                Ledger.Stock(0)==955 && game.Stores.Holds(Inventory.Tool.Glass)==40 && game.Build.Keys.Contains("recall"),"one paid order leaves every frame open");
            yield return hold("home-frame-working");
            yield return Hurry(12,()=>Unit()?.Laden==true);
            Require(Unit()?.Laden==true,"the robot holds its first load");
            yield return Send();
            yield return Hurry(22,()=>pair.Idle);
            Require(pair.Idle && site.Parts[window].Framed && Ledger.Stock(0)+site.Stock==980 && game.Stores.Holds(Inventory.Tool.Glass)+game.Pack.Store.Holds(Inventory.Tool.Glass)==50,"a loaded recall returns 25 blocks and 10 glass");
            yield return Send();
            Require(Unit()!=null && Ledger.Stock(0)==955,"only a fresh press can order this frame again");
            yield return Down(Key.E);
            for(int j=0;j<150 && site.Waiting(out _)>1;j++) yield return frames(1);
            press(Array.Empty<Key>());
            yield return frames(5);
            Require(site.Waiting(out _)==1 && site.Parts[window].Framed && site.Rooms.Count==0 && Ledger.Stock(0)==775,
                "hand closure skips the paid window and fits the other five faces");
            hud.enabled=false;
            yield return Tap(builderKey);
            yield return Hurry(18,()=>Step(RobotLeg.Sort.Move) && Unit().Held);
            Require(Unit() is { Held:true, Laden:true },"the robot stops before the pilot");
            var saved=JsonUtility.FromJson<HomeRecord>(JsonUtility.ToJson(HomeRecord.Capture(Ledger,0)));
            HomeRecord.Restore(saved,Ledger,0,game.Home);
            site=Yard;
            pair=site.Crews.Values.Single();
            Require(Unit() is { Held:true, Laden:true } && Ledger.Stock(0)==775,"Continue keeps the hold and its paid load");
            Stand(On(site,4,-5)+Vector3.up*.04f);
            yield return Settle(10);
            yield return Hurry(25,()=>Unit()?.Laden==false);
            yield return Hurry(35,()=>Step(RobotLeg.Sort.Take) && Unit().Time>3);
            Require(Step(RobotLeg.Sort.Take) && Unit().Laden && site.Rooms.Count==0,"a second trip before the room holds air");
            yield return View("home-frame-load",site,new Vector3(-4.6f,1.9f,-5.4f),new Vector3(-1.2f,.58f,-7.2f),52);
            yield return Hurry(30,()=>Step(RobotLeg.Sort.Weld) && Unit().Time>1.3f);
            Require(Step(RobotLeg.Sort.Weld) && site.Parts[window].Framed,"the skin stays open through the weld");
            var yard=game.Home.Of(site).Yard;
            Require(yard.Skins.Exists(p=>p.Key==window && p.Part==HomeParts.Part.Pane) && yard.Slabs.Count==2,
                "the weld feeds both plates into a glazed panel");
            yield return View("home-frame-weld",site,new Vector3(-3.4f,1.9f,-4.1f),new Vector3(0,.65f,-3.1f),56);
            // Stop on the last tick before the room takes over the skin.
            for(int i=0;i<270 && Unit() is RobotUnit u && u.Leg<u.Legs.Count;i++) game.Home.Tick(1/30f);
            var pose=yard.Skins.Single(p=>p.Key==window && p.Part==HomeParts.Part.Window).Pose;
            Require(yard.Slabs.Count==0 && (pose.MultiplyPoint3x4(Vector3.zero)-HomeShape.Centre(window)).magnitude<.001f &&
                Mathf.Abs(pose.MultiplyVector(Vector3.right).magnitude-1)<.001f && Mathf.Abs(pose.MultiplyVector(Vector3.up).magnitude-1)<.001f,
                "full panel meets the hinge before release");
            yield return Hurry(9,()=>!site.Parts[window].Framed);
            Require(game.Home.Of(site).Closing.Contains(window) && pair.At.All(p=>p.y<-5.35f),"the tracks back clear of the swinging skin");
            // The usual detached view allows this short swing to finish.
            var lens=game.eyes.transform;
            var previous=(lens.localPosition,lens.localRotation,game.eyes.fieldOfView,Time.timeScale,game.enabled);
            var helmet=game.suit.GetComponentInChildren<BubbleHelmet>();
            bool Mode(ShadowCastingMode mode) => helmet && helmet.Dome.shadowCastingMode==mode &&
                helmet.Collar.shadowCastingMode==mode && helmet.Head.shadowCastingMode==mode;
            try
            {
                game.enabled=false;
                game.Feet.ShowHelmet(true);
                Time.timeScale=0;
                lens.position=World(site,new Vector3(-4.1f,1.84f,-4.5f));
                lens.LookAt(World(site,new Vector3(0,.62f,-3.1f)));
                game.eyes.fieldOfView=55;
                yield return hold("home-frame-lift");
                Require(Mode(ShadowCastingMode.On),"the lift camera sees the helmet, collar and head");
            }
            finally
            {
                (lens.localPosition,lens.localRotation,game.eyes.fieldOfView,Time.timeScale,game.enabled)=previous;
                game.Feet.ShowHelmet(game.Exterior);
            }
            Require(Mode(game.Exterior?ShadowCastingMode.On:ShadowCastingMode.ShadowsOnly),"the lift camera restores the pilot view");
            yield return Hurry(25,()=>pair.Idle);
            Require(pair.Idle && site.Rooms.Count==1 && site.Air.Rooms.Count==1 && site.Parts[window] is { Kind:HomeKind.Window, Framed:false }
                && site.StandingKg+Ledger.Stock(0)+site.Stock+game.Home.Bars(site).Kg==HomeLedger.Issued+initialBars.Kg,"a sealed room and all the steel accounted for");
            yield return View("home-frame-closed",site,new Vector3(-5.7f,2.1f,-8.3f),new Vector3(0,.8f,-2.45f),55);
            yield return Hurry(25);
            Require(pair.Units.All(u=>u.Charge>=.9999f) && Ledger.Stock(0)==775,"the pair recharge without ordering anything else");
        }

        // The shared edge of two real Vesper grades must stay clear of
        // paid steel until both blades are done. One Swift has 24 plates
        // left after buying two chargers, enough to reach a stock wait.
        static IEnumerator GradePairs()
        {
            Clear();
            BinarySystem.Reset(dusk()-2400);
            yield return frames(10);
            var berth=LandingSite.ForCrew(151034,0);
            game.Local.Park(berth);
            game.StopTurn(berth.Pose);
            yield return frames(72);
            var site=new HomeSite { Anchor=new HomeAnchor { World=OceanWorld.World, Heading=210,
                East=berth.East-8.451845f, North=berth.North-19.5127525f } };
            Require(Ledger.Stock(0)==HomeLedger.Issued && game.Home.Ground(site.Anchor.World,site.Anchor.East,site.Anchor.North,out site.Anchor.Level),
                "dry plot and the normal ship allocation");
            Vector3 At(float x,float z)
            {
                var p=new Vector3(x,0,z);
                site.Plan(p,out var e,out var n);
                if(!game.Home.Ground(site.Anchor.World,e,n,out float y)) throw new InvalidOperationException("No dry position");
                p.y=y-site.Anchor.Level;
                return World(site,p);
            }
            Stand(At(-6,8)+Vector3.up*.04f);
            yield return Settle(24);
            HomeFitting Fit(HomeKind kind,int x)
            {
                var f=new HomeFitting { Kind=kind,Mount=HomeMount.Ground };
                var p=new Vector3(x,0,kind==HomeKind.Pad?8:0);
                if(kind==HomeKind.Charger)
                {
                    site.Plan(p,out var e,out var n);
                    if(!game.Home.Ground(site.Anchor.World,e,n,out float y)) throw new InvalidOperationException("No dry charger position");
                    p.y=y-site.Anchor.Level;
                }
                f.Set(p,0);
                return f;
            }
            void Place(int x)
            {
                var e=new HomeEdit { Action=HomeAction.Place,Kind=HomeKind.Charger,Anchor=site.Anchor,Site=site.Id,Revision=site.Revision,Spot=Fit(HomeKind.Charger,x) };
                var no=game.Home.Submit(e);
                Require(no==HomeRefusal.None,$"charger {x} {no}");
                site=Yard;
                Twin(site);
            }
            Place(0);
            yield return frames(4);
            Place(6);
            yield return frames(4);
            Stand(At(-3,2)+Vector3.up*.04f);
            yield return Settle(20);
            yield return Aim(At(-3,5));
            yield return Tap(RobotBuilderKey());
            yield return Take(HomeKind.Pad);
            yield return Aim(At(-3,5));
            yield return Tap(Key.T);
            yield return Push();
            var b=game.Build;
            var grade=b.Grade;
            Require(grade!=null && grade.Valid,"crew can stake this grade");
            for(int i=0;i<7;i++) { Look(At(9,17)); yield return Push(); }
            Pointer(false);
            yield return frames(4);
            Require(grade.Width==12 && grade.Length==12,$"the marked grade is 12 x 12 m, got {grade.Width} x {grade.Length}");
            var held=game.Cutter.Hopper;
            var soil=GroundLog.Capture();
            var records=GroundLog.Order.Count;
            bool Free() => Ledger.Stock(0)+Yard.Stock==720 && Yard.StandingKg==480 && game.Cutter.Hopper==held && GroundLog.Order.Count==records;
            IEnumerator Order(int x)
            {
                yield return Aim(At(x,7));
                var f=grade.Section(Yard);
                Require(f.Position.x==x && f.Position.z==8 && grade.Selected && !grade.Booked && grade.Pair && grade.Blade && grade.Surface==HomeRefusal.Steep,
                    $"the {x} m strip needs grading, rise {grade.Rise:F5}");
                yield return Click();
                Require(b.Last==HomeRefusal.Steep && Free(),"an ungraded request is refused at no cost");
                press(new[]{Key.LeftShift});
                yield return Click();
                press(Array.Empty<Key>());
                yield return frames(3);
                Require(Yard.Pads.Count==(x==0?2:4) && Free() &&
                    Yard.Pads.All(p=>p.Value.Grading && p.Value.Partner!=p.Key && Yard.Pads[p.Value.Partner].Partner==p.Key),
                    $"linked strip booked at {x} result {b.Last}");
            }
            Stand(At(-6,-5)+Vector3.up*.04f);
            yield return Settle(14);
            yield return Aim(At(0,7));
            var first=grade.Section(site);
            Require(grade.Pair && game.Home.Reaches(0,site,first.Position) &&
                !game.Home.Reaches(0,site,HomeLedger.Following(first).Position) && b.Keys.Contains("Move closer"),
                "a visible strip needs both ends in reach");
            yield return Click();
            Require(b.Last==HomeRefusal.Reach && Yard.Pads.Count==0 && Free(),"no order or charge out of reach");
            Stand(At(-3,2)+Vector3.up*.04f);
            yield return Settle(14);
            yield return Aim(At(0,7));
            Require(b.Keys.Contains("Shift + click"),"moving nearer restores the grading prompt");
            yield return Order(0);
            yield return Order(6);
            var remove=new HomeEdit { Action=HomeAction.Remove,Site=Yard.Id,Found=HomeKind.Pad,Fitting=Yard.Pads.Keys.Max(),Revision=Yard.Revision };
            Require(game.Home.Submit(remove)==HomeRefusal.None && Yard.Pads.Count==2 && Free(),"withdraw one adjoining order, no cost");
            yield return Aim(At(0,7));
            yield return Order(6);
            yield return Tap(Key.T);
            yield return Tap(RobotBuilderKey());
            Stand(At(6,13)+Vector3.up*.04f);
            yield return Settle(12);
            yield return Hurry(230,()=>Yard.Pads.Values.Count(p=>p.Grading)==2 && Yard.Crews.Values.All(c=>c.Idle));
            yield return Hurry(15);
            Require(Yard.Pads.Values.Count(p=>p.Grading)==2 && GroundLog.Order.Count==records+2 &&
                Yard.Pads.Values.All(p=>p.Laid==0 && p.Pile[0]+p.Pile[1]==0) && Ledger.Stock(0)==720 && Yard.Stock==0,
                $"the pilot stops the second blade before either job can fetch steel {Tell(Yard)}");
            Stand(At(-11,8)+Vector3.up*.04f);
            yield return Settle(12);
            yield return Hurry(260,()=>Yard.Pads.Values.All(p=>!p.Grading));
            Require(Yard.Pads.Values.All(p=>!p.Grading) && GroundLog.Order.Count==records+4 && Yard.StandingKg==480,
                $"both crews grade before any worker fetches steel {Tell(Yard)}");
            foreach(int x in new[]{0,6})
            {
                var f=Fit(HomeKind.Pad,x);
                var g=HomeLedger.Following(f);
                var result=HomeLedger.MeasureBed(Yard,game.Home,true,ref f,ref g,out var lo,out var hi);
                Require(result==HomeRefusal.None,$"final strip at {x}, rise {hi.y-lo.y:F5}");
            }
            int Plates() => Yard.Pads.Values.Sum(p=>p.Count);
            bool Parked() => Yard.Crews.Values.All(c=>c.Idle);
            yield return Hurry(420,()=>Plates()>=4 && Yard.Crews.Values.All(c=>!c.Idle));
            Require(Plates()>=4 && Yard.Crews.Values.All(c=>!c.Idle),"both crews work on separate sections");
            yield return shot("home-grade-pairs",World(site,new Vector3(-4,11,-2)),World(site,new Vector3(3,0,10)),61);
            yield return Hurry(500,()=>Plates()==24 && Parked());
            Require(Plates()==24 && Parked() && Yard.StandingKg==1200 && Ledger.Stock(0)+Yard.Stock==0 && game.Cutter.Hopper==held,
                $"24 paid plates, no double spend, return to charging {Tell(Yard)}");
            var laid=Yard.Pads.ToDictionary(p=>p.Key,p=>p.Value.Laid);
            var finished=GroundLog.Capture();
            var saved=JsonUtility.ToJson(HomeRecord.Capture(Ledger,0));
            GroundLog.Restore(finished);
            HomeRecord.Restore(JsonUtility.FromJson<HomeRecord>(saved),Ledger,0,game.Home);
            yield return frames(24);
            yield return Hurry(40);
            site=Yard;
            Require(laid.All(p=>Yard.Pads[p.Key].Laid==p.Value) && Yard.StandingKg==1200 && Parked() &&
                Ledger.Stock(0)+Yard.Stock==0 && GroundLog.Capture()==finished,"Continue preserves the ground, balances and finished plates");
            yield return shot("home-grade-wait",World(site,new Vector3(-6,12,0)),World(site,new Vector3(3,0,10)),62);
            IEnumerator Refused(int x,int z,HomeRefusal expected)
            {
                Stand(At(x-3,z-2)+Vector3.up*.04f);
                yield return Settle(14);
                var f=Fit(HomeKind.Pad,x);
                f.Set(new Vector3(x,0,z),0);
                var g=HomeLedger.Following(f);
                var rough=HomeLedger.MeasureBed(site,game.Home,true,ref f,ref g,out var lo,out var hi);
                Require(rough==HomeRefusal.Steep && (expected==HomeRefusal.Room?
                    PadWork.CanPush(f,lo,hi) && !site.BladeRoom(f,true):hi.y-lo.y>PadWork.BladeLimit),
                    $"refusal site {x} rise {hi.y-lo.y:F5} m");
                var order=new HomeEdit { Action=HomeAction.Strip,Kind=HomeKind.Pad,State=1,Site=site.Id,Revision=site.Revision,Spot=f };
                var no=game.Home.Submit(order);
                Require(no==expected && site.Pads.Count==4 && site.StandingKg==1200 && Ledger.Stock(0)+site.Stock==0 &&
                    laid.All(p=>site.Pads[p.Key].Laid==p.Value) && GroundLog.Capture()==finished && Parked(),
                    $"no reservation or disturbance of paid steel, expected {expected}, got {no}");
            }
            yield return Refused(-6,8,HomeRefusal.Room);
            yield return Refused(12,8,HomeRefusal.Room);
            yield return Refused(-28,14,HomeRefusal.Steep);

            // Replay the crew's own receipts and verify the exact loose
            // volume of each transfer, including expansion of firm soil.
            var strokes=GroundLog.Order.Skip(records).ToArray();
            GroundLog.Restore(soil);
            for(int i=0;i<strokes.Length;i+=2)
            {
                var take=strokes[i];
                var give=strokes[i+1];
                var got=GroundJudge.Now(take.World,take.Change);
                float loose=0;
                GroundTool.Bank(ref loose,got);
                var placed=GroundJudge.Now(give.World,give.Change);
                Require(loose>0 && loose==placed.poured && loose<=.02501f,
                    $"pass {i/2+1} measured {got.Volume:R} m³ cut, {loose:R} loose, {placed.poured:R} placed");
            }
            Require(GroundLog.Capture()==finished && game.Cutter.Hopper==held,"all soil conserved across both strips");
        }

        static IEnumerator BladeStrip(bool edge)
        {
            Clear();
            BinarySystem.Reset(dusk()-2400);
            yield return frames(10);
            int steel=Ledger.Stock(0);
            int width=edge?9:6, depth=edge?6:12, plates=edge?8:32;
            float target=edge?7.5f:2;
            string label=edge?"home-edge":"home-strip";
            var basecamp=LandingSite.ForCrew(edge?151024u:151023u,0);
            game.Local.Park(basecamp);
            game.StopTurn(basecamp.Pose);
            yield return frames(72);
            var yard=edge?new HomeSite { Anchor=new HomeAnchor { World=OceanWorld.World,
                East=basecamp.East-2.8884062469005585, North=basecamp.North-41.966688752174377 } }:
                new HomeSite { Anchor=new HomeAnchor { World=OceanWorld.World, Heading=30,
                East=basecamp.East+37.80610779774, North=basecamp.North-6.98122479389 } };
            Require(game.Home.Ground(yard.Anchor.World,yard.Anchor.East,yard.Anchor.North,out yard.Anchor.Level),"dry strip");
            Vector3 At(float x,float z)
            {
                var p=new Vector3(x,0,z);
                yard.Plan(p,out var e,out var n);
                if(!game.Home.Ground(yard.Anchor.World,e,n,out float y)) throw new InvalidOperationException("No dry position");
                p.y=y-yard.Anchor.Level;
                return World(yard,p);
            }
            Stand(At(3,-2)+Vector3.up*.04f);
            yield return Settle(24);
            yield return Aim(At(3,0));
            yield return Tap(RobotBuilderKey());
            yield return Take(HomeKind.Charger);
            yield return Aim(At(3,-5));
            Require(game.Build.Ready,$"room for the paid pair, {game.Build.Why}");
            yield return Click();
            yield return frames(6);
            Twin(Yard);
            steel-=TwinKg;
            Require(Yard.Crews.Count==1 && Ledger.Stock(0)+Yard.Stock==steel,"a paid pair supplies the blade");
            Stand(At(0,-3)+Vector3.up*.04f);
            yield return Settle(12);
            yield return Take(HomeKind.Pad);
            yield return Aim(At(0,0));
            yield return Tap(Key.T);
            yield return Push();
            var b=game.Build;
            var grade=b.Grade;
            Require(grade!=null && grade.Valid && grade.Kg==6000,"the measuring tape is pinned");
            for(int i=0;i<7;i++) { Look(At(width,depth)); yield return Push(); }
            Pointer(false);
            yield return frames(4);
            Require(grade.Width==width && grade.Length==depth,$"the drawn survey is {width} x {depth} m, got {grade.Width} x {grade.Length}");
            yard=grade.Site;
            yield return Aim(At(target,2));
            Require(grade.Selected && !grade.Booked,"a fresh section is highlighted");
            Debug.Log($"LOOK grade first {b.Card} / {b.Note} / {b.Keys}, level {grade.Level:F3}");
            Require(grade.Surface==HomeRefusal.Steep && !b.Keys.Contains("Click to order"),$"the marked bed needs work, rise {grade.Rise:F4}, high {grade.High}, low {grade.Low}");
            int records=GroundLedger.Count;
            float held=game.Cutter.Hopper;
            yield return Click();
            Require(b.Last==HomeRefusal.Steep && Yard.Pads.Count==0 && Ledger.Stock(0)+Yard.Stock==steel &&
                records==GroundLedger.Count && held==game.Cutter.Hopper,"a rough section is refused without spending steel or earth");
            Require(b.Keys.Contains("Grade and pave") && grade.SectionPlates==plates,"the survey offers the selected grade and plate count");
            if(!edge) Require(grade.High.y>6 && grade.Low.y<6,"a cut on the far section supplies the near fill");
            if(edge)
            {
                var slot=grade.Section(Yard);
                var request=new HomeEdit { Action=HomeAction.Section, Kind=HomeKind.Pad, State=1, Site=Yard.Id, Revision=Yard.Revision, Spot=slot };
                bool Accepted()
                {
                    using var reader=new System.IO.BinaryReader(new System.IO.MemoryStream(CrewHomes.Encode(request)));
                    reader.ReadByte();
                    return CrewHomes.Decode(reader,out _);
                }
                Require(Accepted(),"an edge reservation fits the existing Homes request");
                request.Action=HomeAction.Strip;
                Require(!Accepted() && Ledger.Commit(request,Free,out _)==HomeRefusal.Changed,"no paired edge");
                request.Action=HomeAction.Section;
                request.Spot.State=PadWork.Corner;
                Require(!Accepted() && Ledger.Commit(request,Free,out _)==HomeRefusal.Changed && Yard.Pads.Count==0,"a corner stays manual");
                var damaged=new PadWork { Pass=1,Partner=1 };
                Require(!damaged.Bind(slot),"an edge cannot inherit a partner on Continue");
                damaged.Partner=0;
                damaged.Side=1;
                Require(!damaged.Bind(slot),"a sideways edge cannot resume");
                Vector3 Turn(float x,float rise,float z) => slot.Rotation*new Vector3(x,rise,z);
                Require(!PadWork.CanPush(slot,Vector3.zero,Turn(3,.31f,3)) &&
                    !PadWork.CanPush(slot,Vector3.zero,Turn(0,.40f,6)) &&
                    PadWork.CanPush(slot,Vector3.zero,Turn(3,.30f,5)),"reject a short diagonal and excess rise");
            }
            var hud=game.GetComponent<Instruments>();
            hud.enabled=true;
            yield return hold(label+"-grade");
            hud.enabled=false;

            RobotCrew Crew() => Yard.Crews.Values.Single();
            RobotUnit Unit() => Crew().Units.FirstOrDefault(u=>u.Task==RobotTask.Blade);
            bool Empty() => Yard.Pads.Values.All(bed=>bed.Grading && bed.Count==0 && bed.Pile[0]+bed.Pile[1]==0) &&
                Crew().Units.All(u=>!u.Laden) && Ledger.Stock(0)==steel && Yard.Stock==0 && game.Cutter.Hopper==held;
            bool Reserved() => edge?Yard.Pads.Count==1 && Yard.Pads.Values.Single() is { Shape:PadWork.Edge, Partner:0 }:
                Yard.Pads.Count==2 && Yard.Pads.All(p=>p.Value.Partner!=p.Key && Yard.Pads[p.Value.Partner].Partner==p.Key);
            IEnumerator Book()
            {
                yield return Aim(At(target,2));
                press(new[]{Key.LeftShift});
                yield return Click();
                press(Array.Empty<Key>());
                yield return frames(3);
                Require(Reserved() && Empty(),
                    $"Shift-click reserves the selected footprint without taking steel, {b.Last} {Tell(Yard)}");
            }
            yield return Book();
            yield return Hurry(12,()=>Unit()!=null);
            var withdrawn=Unit()?.Push;
            var remove=new HomeEdit { Action=HomeAction.Remove, Site=Yard.Id, Found=HomeKind.Pad, Fitting=Yard.Pads.Keys.Max(), Revision=Yard.Revision };
            Require(Unit()!=null && game.Home.Submit(remove)==HomeRefusal.None,"lift the last reservation while the blade is on its way");
            yield return Hurry(40,()=>Crew().Idle);
            Require(Crew().Idle && Yard.Pads.Count==0 && Empty() && GroundLedger.Count==records,"the whole order cancels without soil or stock loss");
            Require(withdrawn!=null && !withdrawn.Fresh,"a cancelled quote cannot keep working");
            yield return Book();
            var a=Yard.Pads.Keys.Min();
            var z=Yard.Pads.Keys.Max();
            yield return Tap(Key.T);
            yield return Tap(RobotBuilderKey());
            var outside=At(-3,0);
            Stand(outside+Vector3.up*.04f);
            yield return Settle(12);
            if(edge)
            {
                // Moving the simulation ahead of the measurement worker makes
                // the approaching robot wait instead of crossing with no soil.
                bool Waiting() => Unit() is RobotUnit u && u.Leg<u.Legs.Count &&
                    u.Legs[u.Leg].Kind==RobotLeg.Sort.Blade && u.Litres==0;
                yield return Hurry(36,Waiting);
                Require(Waiting() && Empty() && GroundLedger.Count==records,"wait at the cut until the host has a match");
                var pending=JsonUtility.ToJson(HomeRecord.Capture(Ledger,0));
                GroundLog.Restore(GroundLog.Capture());
                HomeRecord.Restore(JsonUtility.FromJson<HomeRecord>(pending),Ledger,0,game.Home);
                yield return frames(6);
                Require(Waiting() && Empty() && GroundLedger.Count==records,"Continue while the first load is being measured");
                for(int i=0;i<140 && Waiting();i++) yield return frames(1);
                Require(Unit() is { Litres:>0, Push:{Fresh:true,Done:true} } && Empty() && GroundLedger.Count==records,
                    $"rebuild the quote before lowering, {Tell(Yard)}");
            }
            bool Pushing() => Unit() is RobotUnit u && u.Leg<u.Legs.Count && u.Legs[u.Leg].Push && u.Time>4f;
            yield return Hurry(65,Pushing);
            var carrier=Unit();
            Require(Pushing() && carrier.Litres is >0 and <=25 && carrier.Charge<1 && Empty() && GroundLedger.Count==records,
                $"one loaded blade paid from its own battery, {carrier?.Litres} L, {carrier?.Charge}, {Tell(Yard)}");
            if(edge)
            {
                int index=Array.IndexOf(Crew().Units,carrier);
                var hull=game.Home.Of(Yard).Yard.Models[Crew().Id][index].Root.Find("Hull");
                yield return shot(label+"-crossing",hull.TransformPoint(-3.6f,1.75f,3.5f),hull.TransformPoint(0,.33f,.15f),43);
                yield return shot(label+"-load",hull.TransformPoint(-1.55f,.46f,1.33f),hull.TransformPoint(0,.1f,BladePush.Reach+.08f),31);
            }
            else yield return shot(label+"-crossing",World(yard,new Vector3(9,5,6)),World(yard,new Vector3(4,.3f,8)),58);
            Stand((edge?At(8,7.2f):At(4,2))+Vector3.up*.04f);
            yield return Settle(10);
            yield return Hurry(22);
            Require(Unit() is { Held:true } && Empty() && GroundLedger.Count==records,"a pilot inside the working area stops the blade");
            var blocked=GroundLog.Capture();
            var saved=JsonUtility.ToJson(HomeRecord.Capture(Ledger,0));
            float paid=Unit().Charge;
            var leg=Unit().Leg;
            GroundLog.Restore(blocked);
            HomeRecord.Restore(JsonUtility.FromJson<HomeRecord>(saved),Ledger,0,game.Home);
            yield return frames(16);
            Require(Unit() is { Held:true } && Unit().Leg==leg && Mathf.Abs(Unit().Charge-paid)<.003f && GroundLog.Capture()==blocked &&
                Reserved() && Empty(),"the held blade and reservation survive Continue");
            Stand(outside+Vector3.up*.04f);
            yield return Settle(10);
            for(int i=0;i<120 && GroundLedger.Count==records && Yard.Pads[a].Pass!=PadWork.ByHand;i++)
                yield return Hurry(1,()=>GroundLedger.Count>records);
            Require(GroundLedger.Count==records+2 && Empty() && Yard.Pads[a].Pass==2 && Yard.Pads[z].Pass==2,
                $"one measured push, {Tell(Yard)}");
            var closed=GroundLog.Capture();
            saved=JsonUtility.ToJson(HomeRecord.Capture(Ledger,0));
            GroundLog.Restore(closed);
            HomeRecord.Restore(JsonUtility.FromJson<HomeRecord>(saved),Ledger,0,game.Home);
            yield return frames(14);
            for(int i=0;i<180 && !GroundDigest.Ready;i++) yield return frames(1);
            Require(GroundLog.Capture()==closed && GroundDigest.Ready,"a completed push does not replay");
            for(int i=0;i<120 && Yard.Pads[a].Grading && Yard.Pads[a].Pass<PadWork.ByHand;i++)
            {
                yield return Hurry(8,()=>!Yard.Pads[a].Grading);
                if(Yard.Pads[a].Grading && (!Empty() || Yard.Pads[a].Pass!=Yard.Pads[z].Pass)) throw new InvalidOperationException("premature charge");
                Debug.Log($"LOOK strip progress {Yard.Pads[a].Pass} / {Yard.Pads[z].Pass} records {GroundLedger.Count-records} {Tell(Yard)}");
            }
            var first=Yard.Fittings[a];
            var far=Yard.Fittings[z];
            var no=HomeLedger.MeasureBed(Yard,game.Home,!edge,ref first,ref far,out var bottom,out var top);
            Require(!Yard.Pads[a].Grading && !Yard.Pads[z].Grading && no==HomeRefusal.None &&
                Mathf.Abs(Yard.Fittings[a].Position.y+Yard.Pads[a].Lift*.001f-Yard.Fittings[z].Position.y-Yard.Pads[z].Lift*.001f)<.0001f,
                $"the same {(edge?49:98)} readings clear the section at one height, rise {top.y-bottom.y:F5}, {Tell(Yard)}");
            yield return Hurry(900,()=>Yard.Pads.Values.All(p=>p.Full) && Crew().Idle);
            Require(Crew().Idle && Yard.Pads.Values.All(p=>p.Full) && Ledger.Stock(0)+Yard.Stock==steel-plates*Items.KitKg &&
                game.Cutter.Hopper==held,$"{plates} paid plates and an untouched pilot tank, {Tell(Yard)}");
            yield return shot(label+"-paved",World(yard,edge?new Vector3(0,5,-1):new Vector3(-7,8,-3)),
                World(yard,edge?new Vector3(7.5f,0,3):new Vector3(3,0,6)),54);
            var finished=GroundLog.Capture();
            var strokes=GroundLog.Order.Skip(records).ToArray();
            GroundLog.Restore(blocked);
            Require(strokes.Length is >=2 and <=16 && strokes.Length%2==0,"every cut has a placement");
            for(int i=0;i<strokes.Length;i+=2)
            {
                var take=strokes[i];
                var give=strokes[i+1];
                var got=GroundJudge.Now(take.World,take.Change);
                float loose=0;
                GroundTool.Bank(ref loose,got);
                var placed=GroundJudge.Now(give.World,give.Change);
                Require(loose>0 && loose==placed.poured && loose<=.02501f,
                    $"pass {i/2+1} measured {got.Volume:R} m³ cut, {loose:R} loose, {placed.poured:R} placed");
            }
            Require(GroundLog.Capture()==finished && game.Cutter.Hopper==held,"ordinary ground receipts reproduce every transfer exactly");
        }

        static IEnumerator Strip()
        {
            CrewTravel();
            PackPair();
            RackStock();
            Clear();
            CrewStock();
            BinarySystem.Reset(dusk()-900);
            yield return frames(10);
            var draft=new HomeSite { Anchor=Find(3,5,.21f,0,0,20,40) };
            Vector3 On(float x,float z)
            {
                var p=new Vector3(x,0,z);
                draft.Plan(p,out double e,out double n);
                if(game.Home.Ground(OceanWorld.World,e,n,out float y)) p.y=y-draft.Anchor.Level;
                return World(draft,p);
            }
            place(On(0,-3),0);
            yield return Settle(30);
            yield return Tap(RobotBuilderKey());
            yield return Take(HomeKind.Charger);
            yield return Aim(On(4.5f,-4));
            Require(game.Build.Ready,$"ship powers a charger near the survey, {game.Build.Why}");
            yield return Click();
            var site=Yard;
            Twin(site);
            int afterPair=Ledger.Stock(0);
            Require(afterPair==32*Items.KitKg,"the starter has exactly 32 crates after buying the charger");
            yield return Take(HomeKind.Pad);
            yield return Aim(On(0,0));
            yield return Tap(Key.T);
            yield return Click();
            var b=game.Build;
            Require(b.Grade?.Valid==true,"the Kestrel survey is on dry land");
            yield return Aim(On(2,2));
            Debug.Log($"LOOK stage '{b.Keys}'");
            Require(b.Card.Contains("32 plates") && b.SurveyKg==960,"a second click offers a two-stage order");
            var hud=game.GetComponent<Instruments>();
            hud.enabled=true;
            yield return hold("home-strip-order");
            hud.enabled=false;
            yield return Click();
            yield return frames(3);
            Require(site.Pads.Count==2,$"one click books both sections, {b.Last}");
            var ids=site.Pads.Keys.OrderBy(i=>i).ToArray();
            var first=site.Fittings[ids[0]];
            var second=site.Fittings[ids[1]];
            float top=first.Position.y+site.Pads[first.Id].Lift*.001f;
            Require(Mathf.Abs(top-second.Position.y-site.Pads[second.Id].Lift*.001f)<.001f,"the two sections meet on one plane");
            Require(Ledger.Stock(0)+site.Stock==afterPair,"staking a strip spends no crates");
            float Grass(float x,float z)
            {
                site.Plan(first.Position+first.Rotation*new Vector3(x,0,z),out double e,out double n);
                return FloraField.RimScale(site.Anchor.World,e,n,3,1);
            }
            Require(Grass(-3.15f,0)==1 && Grass(0,7)==1,"a planned strip leaves the meadow at full height");
            var wanted=new HomeEdit { Action=HomeAction.Strip, Kind=HomeKind.Pad, Spot=first, Anchor=site.Anchor };
            using(var reader=new System.IO.BinaryReader(new System.IO.MemoryStream(CrewHomes.Encode(wanted))))
            {
                reader.ReadByte();
                Require(CrewHomes.Decode(reader,out var heard) && heard.Action==HomeAction.Strip && heard.Spot.Equals(first),"the two-stage order crosses the wire");
                Require(Ledger.Commit(heard,Free,out _)==HomeRefusal.Room && Ledger.Sites.Count==1,"a simultaneous order from a new site cannot reserve the same space");
            }
            var fresh=new HomeLedger();
            var blocker=new HomeEdit { Kind=HomeKind.Pad, Spot=second, Anchor=site.Anchor };
            Require(fresh.Commit(blocker,Free,out var occupied)==HomeRefusal.None,"a second pilot got the far half first");
            wanted.Site=occupied.Id;
            Require(fresh.Commit(wanted,Free,out _)==HomeRefusal.Room && occupied.Pads.Count==1 && occupied.Fittings.Count==1,"a blocked far half leaves the near half unreserved");
            wanted.Amount=3;
            Require(fresh.Commit(wanted,Free,out _)==HomeRefusal.Changed,"unsupported lengths fail closed");
            var reservation=new HomeSite();
            reservation.Fittings[first.Id]=first;
            reservation.Pads[first.Id]=new PadWork();
            var earlier=new RobotCrew(17) { Pad=first.Id };
            var other=new RobotCrew(18) { Pad=second.Id };
            reservation.Crews.Add(earlier.Id,earlier);
            reservation.Crews.Add(other.Id,other);
            Require(!reservation.Available(other,first) && !reservation.Available(other,second),"the second pair cannot reserve the same work or drive across the first pair");
            Require(reservation.ForCrew(other,16)==0 && reservation.ForCrew(other,17)==1,"two chargers cannot claim the same stack");
            earlier.Units[0].Laden=true;
            Require(reservation.ForCrew(other,16)==1,"the carried plate is not charged twice");
            earlier.Pad=0;
            Require(reservation.Available(other,second),"the next stage opens after the first crew parks");
            yield return Tap(RobotBuilderKey());
            place(On(-5,3),70);
            yield return frames(5);
            RobotCrew Pair() => site.Crews.Values.First();
            int Laid() => site.Pads.Values.Sum(p=>p.Count);
            int Steel() => Ledger.Stock(0)+site.Stock+(Laid()+Pair().Units.Count(u=>u.Laden))*Items.KitKg;
            yield return Hurry(360,()=>site.Pads[ids[0]].Full && Pair().Pad==ids[1] && Pair().Units.Any(u=>u.Laden));
            Debug.Log($"LOOK strip handoff {Laid()} {Tell(site)}");
            Require(site.Pads[ids[0]].Full && Pair().Pad==ids[1] && Pair().Units.Any(u=>u.Laden),"the pair transfers to the second section carrying a paid plate");
            Require(Steel()==afterPair,"debit matches installed and carried plates");
            int count=Laid();
            var saved=JsonUtility.FromJson<HomeRecord>(JsonUtility.ToJson(HomeRecord.Capture(Ledger,0)));
            HomeRecord.Restore(saved,Ledger,0,game.Home);
            site=Yard;
            Require(Laid()==count && Pair().Pad==ids[1] && Steel()==afterPair,"Continue restores both stages and the paid plate on the rack");
            Require(Grass(-3.15f,0) is >0 and <.4f && Grass(-3.85f,0)==1,"grass tapers only beside laid steel after a load");
            var full=CrewHomes.Encode(site,default,null,null,true);
            var works=RobotCode.Write(site);
            var guest=new HomeLedger();
            var copy=new HomeSite { Id=site.Id, Anchor=site.Anchor };
            Require(HomeCode.Fittings(copy,HomeCode.Fittings(site)) && full.AsSpan(full.Length-works.Length).SequenceEqual(works) && RobotCode.Read(copy,works) &&
                copy.Pads[ids[0]].Full && copy.Crews[Pair().Id].Pad==ids[1],"the guest snapshot retains both stages at handoff");
            guest.Adopt(copy,Free);
            yield return Hurry(50,()=>Laid()>count);
            using(var wire=new System.IO.BinaryReader(new System.IO.MemoryStream(CrewHomes.Robots(site,Pair()))))
            {
                wire.ReadByte();
                Require(Laid()>count && CrewHomes.Hears(guest,wire) && copy.Pads[ids[1]].Laid==site.Pads[ids[1]].Laid && copy.Pads[ids[0]].Full,"live progress updates the right stage for a guest");
            }
            yield return Hurry(360,()=>Laid()==32 && Pair().Idle);
            Debug.Log($"LOOK strip complete {Laid()} {Tell(site)}");
            Require(Laid()==32 && Pair().Idle && Ledger.Stock(0)+site.Stock==0,"the 32 plates take exactly 960 kg and both robots park");
            Require(Grass(3.15f,9.15f) is >0 and <.4f && Grass(0,7)==0 && Grass(4,9)==1,"the outer corner stays clear without stripping its neighbours");
            var eyes=game.eyes;
            var original=(eyes.transform.localPosition,eyes.transform.localRotation,eyes.fieldOfView);
            var helmet=game.suit.GetComponentInChildren<BubbleHelmet>();
            bool Mode(ShadowCastingMode mode) => helmet && helmet.Dome.shadowCastingMode==mode &&
                helmet.Collar.shadowCastingMode==mode && helmet.Head.shadowCastingMode==mode;
            bool visible=false;
            void Inspect(ScriptableRenderContext context,Camera camera)
            {
                if(camera==eyes && !game.enabled) visible=Mode(ShadowCastingMode.On);
            }
            RenderPipelineManager.endCameraRendering+=Inspect;
            try
            {
                yield return View("home-strip",site,first.Position+first.Rotation*new Vector3(-11,8,-5),first.Position+first.Rotation*Vector3.forward*3,52,false);
            }
            finally { RenderPipelineManager.endCameraRendering-=Inspect; }
            Require(visible,"the detached camera sees the helmet, collar and head with shadows");
            Require(game.enabled && Mode(ShadowCastingMode.ShadowsOnly) && eyes.transform.localPosition==original.localPosition &&
                eyes.transform.localRotation==original.localRotation && Mathf.Approximately(eyes.fieldOfView,original.fieldOfView),
                "the camera returns to the wearer with only the helmet shadow");
            // The sensor on an approach sees the top of a high strip. Only
            // its own section is floor. A crate on it remains a real obstacle.
            var view=game.Home.Of(site);
            var probe=site.Pads[first.Id].Place(first,0)-Vector3.up*.325f;
            bool Blocked(ushort floor) => game.Home.Solidly(view,probe,0,new Vector3(.4f,.22f,.3f),true,out _,floor);
            Require(Blocked(second.Id) && !Blocked(first.Id),"a raised plate supports its own builder without hiding another section");
            var crate=new GameObject("Lane obstruction");
            try
            {
                crate.transform.position=view.Root.TransformPoint(probe+Vector3.up*.52f);
                crate.AddComponent<BoxCollider>().size=Vector3.one*.3f;
                Physics.SyncTransforms();
                Require(Blocked(first.Id),"a case on the raised plate still stops the builder");
            }
            finally { UnityEngine.Object.DestroyImmediate(crate); }
            foreach(ushort id in ids)
                Require(Ledger.Commit(new HomeEdit { Action=HomeAction.Remove, Site=site.Id, Fitting=id, Found=HomeKind.Pad },Free,out _)==HomeRefusal.None,"one section comes up");
            Require(Ledger.Stock(0)+site.Stock==afterPair,"taking up the strip returns exactly 32 plates");
            Require(Grass(-3.15f,0)==1 && Grass(0,7)==1,"lifting the strip releases both the rim and the ground under the steel");
        }

        static IEnumerator Robots()
        {
            Clear();
            BinarySystem.Reset(dusk()-900);
            yield return frames(10);
            if(only=="home-robots")
            {
                string requested=Environment.GetEnvironmentVariable("HELIOPAUSE_SHIP");
                Require(string.IsNullOrEmpty(requested) || ShipType.Named(requested)==Fleet.Active,$"asked for {requested}, playing {Fleet.Active.Name}");
                Require(Ledger.Stock(0)==HomeLedger.Issued,$"the starter ship arrived with {Ledger.Stock(0)} kg");
                yield return Tap(RobotBuilderKey());
                yield return frames(18);
                Require(!game.Outside && game.Pack.Held==Tool.Builder,"the builder is available before leaving the cabin");
                yield return hold("home-robots-aboard");
                Require(game.Build.Stock==Ledger.Stock(0),$"the builder shows ship stock aboard, {game.Build.Stock} kg");
                yield return Tap(RobotBuilderKey());
            }
            else Ledger.Provision(0,HomeLedger.Issued);
            var anchor=Find(4,4,.6f,0,0,24,50);
            var draft=new HomeSite { Anchor=anchor };
            var middle=new Vector3(4.5f,0,4.5f);
            place(World(draft,middle+new Vector3(0,0,-11)),0);
            if(only!="home-robots") game.Pack.Reset();
            yield return Settle(30);
            yield return Tap(RobotBuilderKey());
            Require(game.Pack.Held==Tool.Builder,"the belt shortcut draws the Builder");
            if(only=="home-robots") yield return FindRobots(); else yield return Take(HomeKind.Charger);
            Vector3 On(Vector3 local)
            {
                draft.Plan(local,out double e,out double n);
                return World(draft,new Vector3(local.x,game.Home.Ground(OceanWorld.World,e,n,out float y)?y-anchor.Level:0,local.z));
            }
            yield return Aim(On(middle+new Vector3(4.6f,0,-7.2f)));
            yield return frames(12);
            Debug.Log($"LOOK robots card '{game.Build.Card}' note '{game.Build.Note}' why {game.Build.Why} stock {game.Build.Stock}");
            Require(game.Build.Ready,$"the charger fits on open ground without a house, {game.Build.Why}");
            Require(game.Build.Cost==100 && game.Build.Card=="One robot and its charger    100 blocks + 15 steel + 5 wire","the preview names its materials");
            // The crate in his pack pays too, so 99 kg are ship and pack together.
            int carried=game.Build.Stock-Ledger.Stock(0), aboard=99-carried;
            Ledger.Provision(0,aboard);
            yield return Pause(.5f);
            Require(game.Build.Stock==99 && game.Build.Why==HomeRefusal.Stock,$"99 kg are too little, {game.Build.Stock} kg {game.Build.Why}");
            yield return Click();
            yield return frames(6);
            Require(Ledger.Sites.Count==0 && Ledger.Stock(0)==aboard && HomeLedger.Carried(game.Pack.Store)==carried,$"99 kg buy nothing, {Ledger.Sites.Count} sites, {Ledger.Stock(0)} aboard");
            Ledger.Provision(0,HomeLedger.Issued);
            yield return Pause(.5f);
            Require(game.Build.Ready,$"and with the full stock it fits again, {game.Build.Why}");
            if(Wanted("home-robots-ghost")) { game.Build.Draw(); yield return hold("home-robots-ghost"); }
            yield return Click();
            yield return frames(6);
            Require(Ledger.Sites.Count==1 && Yard.Crews.Count==1 && Ledger.Stock(0)==HomeLedger.Issued-100,$"a click sets one robot and its charger for 100 blocks, {Ledger.Stock(0)} left");
            var site=Yard;
            var bay=site.Fittings[site.Crews.Keys.Single()];
            Require(bay.Solo && site.Crews[bay.Id].Units.Length==1 && game.Home.Of(site).Yard.Models[bay.Id].Length==1,"one robot stands on the charger");
            yield return View("home-robots-bought",site,bay.Position+bay.Rotation*new Vector3(-1.8f,3.2f,2.6f),bay.Position+Vector3.up*.3f,50,false);
            Debug.Log("LOOK robots "+Tell(site));
            yield return Aim(game.eyes.transform.position+Vector3.up*4+game.transform.forward);
            yield return Take(HomeKind.Pad);
            Require(!game.Build.Aimed && game.Build.Card.StartsWith("Pad"),"the pad card follows the chosen tool even when looking away");
            yield return Aim(On(middle+new Vector3(-3,0,-3)));
            yield return frames(12);
            Debug.Log($"LOOK robots card '{game.Build.Card}' note '{game.Build.Note}' why {game.Build.Why}");
            var hud=game.GetComponent<Instruments>();
            hud.enabled=true;
            yield return hold("home-robots-corner");
            yield return Push();
            for(int i=1;i<=30;i++) { Look(On(Vector3.Lerp(middle+new Vector3(-3,0,-3),middle+new Vector3(3,0,3),i/30f*.6f))); yield return Push(); }
            Debug.Log($"LOOK robots pulling '{game.Build.Card}' '{game.Build.Note}' why {game.Build.Why}");
            yield return hold("home-robots-pull");
            for(int i=18;i<=30;i++) { Look(On(Vector3.Lerp(middle+new Vector3(-3,0,-3),middle+new Vector3(3,0,3),i/30f))); yield return Push(); }
            yield return frames(3);
            yield return Push();
            Debug.Log($"LOOK robots pulled '{game.Build.Card}' '{game.Build.Note}' why {game.Build.Why}");
            yield return hold("home-robots-pulled");
            Pointer(false);
            yield return frames(3);
            hud.enabled=false;
            Require(site.Pads.Count==1,$"letting go leaves a pad, {game.Build.Last}");
            var id=site.Pads.Keys.First();
            var spot=site.Fittings[id];
            PadWork pad() => site.Pads[id];
            yield return Tap(RobotBuilderKey());
            place(World(site,spot.Position+new Vector3(-7.5f,0,-2)),70);
            yield return frames(5);
            float began=0, last=-1;
            int count=0, picture=0;
            var pair=site.Crews.Values.First();
            int halves=0;
            bool welded=false, resumed=false;
            float[] when={3,9,20,33,52,75,110,150,200};
            for(int second=0;second<900 && !(pad().Full && site.Crews.Values.First().Idle);second++)
            {
                yield return Hurry(1);
                began++;
                for(int i=0;i<pair.Units.Length;i++)
                {
                    var unit=pair.Units[i];
                    if(unit.Laden) halves|=1<<unit.Half;
                    if(welded || pad().Count<4 || unit.Leg>=unit.Legs.Count || unit.Time<1.4f || unit.Time>2.7f) continue;
                    var leg=unit.Legs[unit.Leg];
                    if(leg.Kind!=RobotLeg.Sort.Weld) continue;
                    var bead=leg.Target;
                    var forward=(bead-pair.At[i]).normalized;
                    var side=new Vector2(-forward.y,forward.x);
                    var eye=bead+forward*1.7f+side*1.6f;
                    yield return View("home-robots-weld",site,new Vector3(eye.x,spot.Position.y+1.3f,eye.y),new Vector3(bead.x,spot.Position.y+.36f,bead.y),49,false);
                    welded=true;
                }
                // Continue with a plate on its rack.
                if(!resumed && pad().Count>=6 && pair.Units[0].Laden)
                {
                    resumed=true;
                    int plates=pad().Count, steel=Ledger.Stock(0)+site.Stock;
                    var at=pair.At[0];
                    var half=JsonUtility.FromJson<HomeRecord>(JsonUtility.ToJson(HomeRecord.Capture(Ledger,0)));
                    HomeRecord.Restore(half,Ledger,0,game.Home);
                    site=Yard;
                    pair=site.Crews.Values.Single();
                    yield return frames(3);
                    Require(pair.Solo && pair.Units[0].Laden && pad().Count==plates && Ledger.Stock(0)+site.Stock==steel && (pair.At[0]-at).magnitude<.6f,
                        $"Continue finds the solo, its plate and the steel where they were, {Tell(site)}");
                }
                if(pad().Count!=count) { count=pad().Count; Debug.Log($"LOOK robots {began} s, plate {count}, {began-last:F0} s after the last, stock {Ledger.Stock(0)}+{site.Stock}"); last=began; }
                if(second%10==0) Debug.Log($"LOOK robots {began} s  {Tell(site)}");
                if(picture<when.Length && began>=when[picture])
                {
                    picture++;
                    yield return View($"home-robots-{picture}",site,spot.Position+spot.Rotation*new Vector3(-6.5f,0,-7.5f),spot.Position+new Vector3(0,.3f,-1.5f),50);
                }
            }
            Debug.Log($"LOOK robots done after {began} s  {Tell(site)}  stock {Ledger.Stock(0)}+{site.Stock}");
            Require(halves==3 && welded && resumed,"one robot carried plates to both halves, before and after Continue, and welded a seam");
            Require(pair.Source==game.FreightPeer,$"the charger draws from our ship, source {pair.Source}");
            Require(pad().Full && pair.Idle,"the pad is whole and the robot has parked");
            Require((pair.At[0]-RobotPlan.Bay(site.Fittings[pair.Id],0)).magnitude<.06f,$"it docks on the left, {(pair.At[0]-RobotPlan.Bay(site.Fittings[pair.Id],0)).magnitude:F3} m off");
            Require(Ledger.Stock(0)+site.Stock==HomeLedger.Issued-100-PadWork.Plates*Items.KitKg,"one robot and sixteen plates were paid for");
            var surface=spot.Position+Vector3.up*(pad().Lift*.001f);
            yield return View("home-robots-whole",site,surface+spot.Rotation*new Vector3(-5.5f,5,-6.5f),surface,52,false);
            yield return View("home-robots-plates",site,surface+spot.Rotation*new Vector3(-2.5f,3,-4.3f),surface,60,false);
            yield return View("home-robots-charging",site,site.Fittings[site.Crews.Keys.First()].Position+new Vector3(-3,0,3.4f),site.Fittings[site.Crews.Keys.First()].Position+Vector3.up*.3f,50);
            Stand(World(site,spot.Position+Vector3.up*(pad().Lift*.001f+.05f)));
            yield return Settle(20);
            var feet=game.Home.Into(site,game.transform.position);
            Require(Mathf.Abs(feet.y-pad().Face(spot,new Vector2(feet.x,feet.z)))<.05f,$"boots stand on the plates, {feet.y-pad().Face(spot,new Vector2(feet.x,feet.z)):F3} m off");
            // The same home out of the save.
            var saved=HomeRecord.Capture(Ledger,0);
            HomeRecord.Restore(saved,Ledger,0,game.Home);
            site=Yard;
            Require(site.Pads.Values.First().Full && site.Crews.Count==1,"pad and robots come back out of the save");
            yield return Settle(10);
            int before=Ledger.Stock(0)+site.Stock;
            var no=Ledger.Commit(new HomeEdit { Action=HomeAction.Remove, Site=site.Id, Revision=site.Revision, Fitting=id, Found=HomeKind.Pad },Free,out _);
            Require(no==HomeRefusal.None && Ledger.Stock(0)+(Ledger.Sites.Count>0?Ledger.Sites[0].Stock:0)==before+480,$"taken up it gives 16 crates back, {no} {before} to {Ledger.Stock(0)}");
            no=Ledger.Commit(new HomeEdit { Action=HomeAction.Remove, Site=site.Id, Revision=site.Revision, Fitting=bay.Id, Found=HomeKind.Charger },Free,out _);
            Require(no==HomeRefusal.None && Ledger.Stock(0)+(Ledger.Sites.Count>0?Ledger.Sites[0].Stock:0)==before+600,$"and an idle solo gives 120 kg back, {no}");
        }

        // Ship, trike and boots on finished plates, a home with power beside it, the wheel, snow
        // and a save from the middle of the work.
        static IEnumerator Uses()
        {
            Clear();
            BinarySystem.Reset(0);
            Ledger.Provision(0,20000);
            HomeSite site=null;
            ushort Set(HomeKind kind,Vector3 world,float yaw,bool done)
            {
                var offset=game.Rotation*world;
                var anchor=new HomeAnchor { World=OceanWorld.World, East=game.Latitude*OceanWorld.Radius+offset.x, North=game.SurfaceAngle*OceanWorld.Radius+offset.z, Heading=0 };
                game.Home.Ground(OceanWorld.World,anchor.East,anchor.North,out anchor.Level);
                var f=new HomeFitting { Kind=kind, Mount=HomeMount.Ground };
                if(site!=null)
                {
                    var p=site.Local(anchor.East,anchor.North);
                    f.Set(new Vector3(p.x,anchor.Level-site.Anchor.Level,p.y),yaw);
                }
                var no=Ledger.Commit(new HomeEdit { Action=HomeAction.Place, Site=site?.Id??0, Revision=site?.Revision??0, Kind=kind, Spot=f, Anchor=anchor },Free,out var made);
                Require(no==HomeRefusal.None,$"{kind} stands, {no}");
                site=made;
                if(kind==HomeKind.Charger) Twin(site);
                ushort id=site.Fittings.Keys.Max();
                if(done) for(int i=0;i<16;i++) Ledger.Lay(site,id,i);
                return id;
            }
            var foot=LandingGear.Feet[1];
            place(new Vector3(foot.x+9,0,foot.z),270);
            yield return Settle(20);
            // A parked leg has not moved, but its ground just changed. No input
            // or manual gear refresh should be needed to find or leave the steel.
            var gear=game.weather.GetComponentInChildren<LandingGear>(true);
            Require(gear!=null,"the ship has landing gear");
            Require(gear.Sole(1,out var bare),"the front starboard foot is down");
            float MeshGap(MeshFilter body,ushort id,out int samples)
            {
                float gap=float.PositiveInfinity;
                var pad=site.Pads[id];
                var f=site.Fittings[id];
                samples=0;
                game.Home.Locate(site,out var origin,out var facing);
                var inverse=Quaternion.Inverse(facing);
                foreach(var vertex in body.sharedMesh.vertices)
                {
                    var p=inverse*(body.transform.TransformPoint(vertex)-origin);
                    var q=new Vector2(p.x,p.z);
                    int k=PadWork.At(pad.In(f,q));
                    if(k<0 || !pad.Has(k)) continue;
                    samples++;
                    gap=Mathf.Min(gap,p.y-pad.Face(f,q));
                }
                return gap;
            }
            void Shoe(int index,ushort id,string label)
            {
                var body=gear.Parts(index)[0].GetComponent<MeshFilter>();
                float mesh=MeshGap(body,id,out int hits);
                Require(gear.Sole(index,out var sole),"the shoe stays down "+index);
                var p=game.Home.Into(site,sole);
                var plate=site.Pads[id];
                float gap=p.y-plate.Face(site.Fittings[id],new Vector2(p.x,p.z));
                var solid=game.Home.Of(site).Yard.Pads[id].Floor;
                Require(solid.enabled && solid.sharedMesh,"the laid steel keeps its collision surface");
                Debug.Log($"LOOK 130 {label} shoe {index} samples {hits} logical {gap:F5} mesh {mesh:F5} dent {gear.Sunk(index):F5} lift {plate.Lift} altitude {game.Local.Position.y:F5} seated {game.Local.Seated}");
                Require(hits>0 && mesh>=-.001f && mesh<.004f && gear.Sunk(index)==0,label+" tread rests on steel");
            }
            if(only=="home-pad-landing")
            {
                var station=typeof(Expedition).GetMethod("SetStation",System.Reflection.BindingFlags.NonPublic|System.Reflection.BindingFlags.Instance);
                station.Invoke(game,new object[]{Expedition.Station.Helm});
                game.IsolateDrive();
                var localFlight=game.Local;
                var turn=game.Rotation;
                var foreId=Set(HomeKind.Pad,new Vector3(0,0,LandingGear.Feet[0].z),0,true);
                var fore=site;
                site=null;
                var aftId=Set(HomeKind.Pad,new Vector3(0,0,LandingGear.Feet[2].z),0,true);
                var aft=site;
                localFlight.ManualEntry(game.Latitude,game.SurfaceAngle,localFlight.Position.y+.75f,Vector3.down);
                game.StopTurn(turn);
                game.weather.Simulate(game,.0001f);
                game.Home.Tick(.0001f);
                Physics.SyncTransforms();
                yield return frames(360);
                Debug.Log($"LOOK 130 landing active {localFlight.Active} seated {localFlight.Seated} weight {localFlight.StrutLoad:F4} speed {localFlight.Velocity:F4} intact {game.damage.LegsIntact}");
                Require(!localFlight.Active && localFlight.Seated && localFlight.StrutLoad>.9f && game.damage.LegsIntact==4,"all four legs carry Swift");
                for(int i=0;i<4;i++)
                {
                    site=i<2?fore:aft;
                    Shoe(i,i<2?foreId:aftId,"landed");
                }
                yield return shot("home-pad-landing",foot+new Vector3(2,.45f,1.5f),foot,42);
                yield break;
            }
            if(only=="home-pad-steps")
            {
                // Plate centre, seam, four-way corner and the outer edge.
                var offsets=new[]{new Vector3(.75f,0,.75f),new Vector3(0,0,.75f),Vector3.zero,new Vector3(3,0,.75f)};
                for(int i=0;i<4;i++)
                {
                    var f=LandingGear.Feet[i];
                    site=null;
                    Require(gear.Sole(i,out var start),"foot on soil");
                    float low=game.Local.Position.y, peak=0;
                    var id=Set(HomeKind.Pad,f+offsets[i],0,false);
                    // Taller than Swift's 100 mm compression stop.
                    if(i==2) site.Pads[id].Lift+=120;
                    for(int k=0;k<PadWork.Plates;k++)
                    {
                        Ledger.Lay(site,id,k);
                        if(i==0) yield return frames(3);
                    }
                    for(int frame=0;frame<120;frame++)
                    {
                        yield return null;
                        peak=Mathf.Max(peak,game.Local.Position.y-low);
                    }
                    Debug.Log($"LOOK 130 peak shoe {i} {peak:F5}");
                    Require(peak<.2f,"new steel does not launch the hull");
                    Shoe(i,id,"as-laid");
                    if(i==1)
                    {
                        yield return shot("home-pad-steps",f+new Vector3(1.35f,.35f,1.15f),f,38);
                        HomeRecord.Restore(HomeRecord.Capture(Ledger,0),Ledger,0,game.Home);
                        site=Ledger.Find(site.Id);
                        yield return Settle(90);
                        Shoe(i,id,"restored");
                    }
                    var removed=Ledger.Commit(new HomeEdit { Action=HomeAction.Remove, Site=site.Id, Revision=site.Revision, Fitting=id, Found=HomeKind.Pad },Free,out _);
                    Require(removed==HomeRefusal.None,"pad lifted");
                    yield return Settle(120);
                    Require(gear.Sole(i,out var backOnSoil) && Mathf.Abs(backOnSoil.y-start.y)<.008f,$"shoe {i} returns to soil {backOnSoil.y-start.y:F5}");
                }
                yield break;
            }
            if(only=="home-pad-cable")
            {
                var house=Powered(0);
                var post=PostWay(house);
                var port=game.Home.Into(house,Port.Contact);
                Require(Stand(house,HomeKind.PowerPost,post,Mathf.Round(Mathf.Atan2(port.x-post.x,port.z-post.z)*Mathf.Rad2Deg/15)*15,out _,6),"a post within reach");
                Fill(house,1);
                place(Before(2),0);
                yield return Settle(40);
                void Connect()
                {
                    foreach(var ask in new[]{CableAsk.Take,CableAsk.Connect})
                    {
                        var no=Ledger.Commit(new HomeEdit {Action=HomeAction.Cable,Site=house.Id,Revision=house.Revision,Amount=(int)ask,State=(byte)HomeLever.FromShip},Free,out _);
                        Require(no==HomeRefusal.None,$"cable {ask} {no}");
                    }
                }
                Connect();
                yield return Settle(45);
                MeshFilter CableBody() => game.Home.Of(house).Root.Find("Ship cable").GetComponent<MeshFilter>();
                var undisturbed=CableBody().sharedMesh.vertices;
                var startCharge=house.Power.Stored;
                var aim=Vector3.Lerp(World(house,HomeViews.At(house,HomeKind.PowerPost)),Port.Contact,.83f);
                var id=Set(HomeKind.Pad,aim,15,true);
                yield return Settle(60);
                void CableGap(string label)
                {
                    Require(house.Cable.Plugged,"still connected");
                    var mesh=CableBody();
                    float gap=MeshGap(mesh,id,out int hits);
                    Debug.Log($"LOOK 131 {label} cable samples {hits} gap {gap:F5} power {house.Power.Now.Ship:F2} stored {house.Power.Stored:F5}");
                    Require(hits>0 && gap>=0 && gap<.008f && house.Power.Now.Ship>0 && house.Power.Stored>startCharge,label+" jacket clear and home charging");
                }
                CableGap("new pad");
                yield return shot("home-pad-cable",aim+new Vector3(1.4f,1.4f,4),aim+Vector3.down*.8f,58);
                Connect();
                yield return Settle(30);
                CableGap("reconnected");
                HomeRecord.Restore(HomeRecord.Capture(Ledger,0),Ledger,0,game.Home);
                house=Ledger.Find(house.Id);
                site=Ledger.Find(site.Id);
                game.Home.Recheck();
                yield return Settle(55);
                CableGap("restored");
                var removed=Ledger.Commit(new HomeEdit { Action=HomeAction.Remove, Site=site.Id, Revision=site.Revision, Fitting=id, Found=HomeKind.Pad },Free,out _);
                Require(removed==HomeRefusal.None,"cable pad lifted");
                yield return Settle(35);
                var after=CableBody().sharedMesh.vertices;
                Require(after.Length==undisturbed.Length && house.Cable.Plugged,"cable survives pad removal");
                float error=after.Zip(undisturbed,(a,b)=>(a-b).magnitude).Max();
                Require(error<.002f,$"jacket returns to soil within {error:F5} m");
                yield break;
            }
            ushort under=Set(HomeKind.Pad,new Vector3(foot.x+1.4f,0,foot.z),0,true);
            yield return Settle(60);
            yield return View(only=="home-pad-contact"?only:"home-uses-leg",site,game.Home.Into(site,new Vector3(foot.x+5,foot.y+1.5f,foot.z+3.5f)),game.Home.Into(site,foot),46,false);
            Require(gear.Sole(1,out var sole),"the foot stays down above the plate");
            var local=game.Home.Into(site,sole);
            float steel=site.Pads[under].Face(site.Fittings[under],new Vector2(local.x,local.z));
            float gap=local.y-steel;
            Debug.Log($"LOOK uses before {bare.y:F4} after {sole.y:F4} sole {local.y:F4} plates {steel:F4} gap {gap:F4}");
            if(game.Hull==ShipType.Swift) Shoe(1,under,"contact");
            // Seams can hit a plate's side below the surface or miss both plates.
            game.Home.Locate(site,out var origin,out var facing);
            float Height(float x,float z)
            {
                var start=origin+facing*(site.Fittings[under].Position+new Vector3(x,2,z));
                float top=float.NegativeInfinity;
                foreach(var hit in Physics.RaycastAll(start,facing*Vector3.down,4,Physics.DefaultRaycastLayers,QueryTriggerInteraction.Ignore))
                    if(RobotYard.Floors.Contains(hit.collider)) top=Mathf.Max(top,site.Fittings[under].Position.y+2-hit.distance);
                return top;
            }
            int misses=0;
            void Joint(float x,float z)
            {
                float expected=site.Pads[under].Face(site.Fittings[under],new Vector2(x,z));
                if(Mathf.Abs(Height(x,z)-expected)>.001f) misses++;
            }
            for(int x=-3;x<=3;x++)
            for(int z=-3;z<=3;z++)
            {
                float right=x*PadWork.Plate/2, ahead=z*PadWork.Plate/2;
                Joint(right,ahead);
                if(x%2==0) { Joint(right-.00001f,ahead); Joint(right+.00001f,ahead); }
                if(z%2==0) { Joint(right,ahead-.00001f); Joint(right,ahead+.00001f); }
            }
            Require(misses==0,$"all steel joints within 1 mm of the face, {misses} misses");
            const float outside=PadWork.Half+.0001f;
            Require(!float.IsFinite(Height(outside,0)) && !float.IsFinite(Height(-outside,0)) &&
                !float.IsFinite(Height(0,outside)) && !float.IsFinite(Height(0,-outside)),"no support beyond the four edges");
            var up=Ledger.Commit(new HomeEdit { Action=HomeAction.Remove, Site=site.Id, Revision=site.Revision, Fitting=under, Found=HomeKind.Pad },Free,out _);
            Require(up==HomeRefusal.None,"the pad lifts away");
            yield return Settle(50);
            Require(gear.Sole(1,out var back) && Mathf.Abs(back.y-bare.y)<.008f,$"the foot follows the ground after removal, {back.y-bare.y:F4} m");
            Require(Mathf.Abs(gap)<.01f,$"the foot rests on steel, {gap:F4} m");
            if(only=="home-pad-contact") yield break;
            Clear();
            site=null;
            yield return frames(5);
            var home=Find(4,4,.6f,0,0,24,50);
            Must(ref site,home,HomeKind.Deck,K(0,0));
            Fit(site,HomeKind.Battery,new Vector3(0,0,0),0,HomeMount.Floor);
            site.Power.Set(site.Fittings.Values.First().Id,true,9);
            Vector3 At(float x,float z)
            {
                site.Plan(new Vector3(x,0,z),out double e,out double n);
                return World(site,new Vector3(x,game.Home.Ground(OceanWorld.World,e,n,out float y)?y-site.Anchor.Level:0,z));
            }
            place(At(1,13),180);
            yield return Settle(20);
            float power=site.Power.Percent;
            ushort charger=Set(HomeKind.Charger,At(-3.4f,5),90,false);
            ushort pad=Set(HomeKind.Pad,At(5,6),0,false);
            yield return Hurry(2);
            Require(site.Crews[charger].Source==RobotCrew.Home,"the charger draws from the home");
            yield return View("home-uses-charger",site,new Vector3(-6.2f,0,2.2f),new Vector3(-3.8f,.4f,5),50);
            yield return Hurry(65);
            // In the middle of it the flight is saved and read again.
            Debug.Log("LOOK uses before "+Tell(site));
            int before=site.Pads[pad].Count;
            float x0=site.Crews[charger].At[0].x;
            var saved=JsonUtility.FromJson<HomeRecord>(JsonUtility.ToJson(HomeRecord.Capture(Ledger,0)));
            HomeRecord.Restore(saved,Ledger,0,game.Home);
            site=Ledger.Sites.First(s=>s.Pads.Count>0);
            yield return frames(3);
            Debug.Log("LOOK uses after "+Tell(site));
            Require(site.Pads[pad].Count==before && Mathf.Abs(site.Crews[charger].At[0].x-x0)<.6f,"after Continue they are where they were");
            // The same as a guest hears it.
            var copy=new HomeSite { Id=site.Id };
            foreach(var f in site.Fittings) copy.Fittings[f.Key]=f.Value;
            var ask=new HomeEdit { Action=HomeAction.Place, Kind=HomeKind.Pad, Anchor=site.Anchor, Spot=site.Fittings[pad] };
            using(var r=new System.IO.BinaryReader(new System.IO.MemoryStream(CrewHomes.Encode(ask))))
            {
                r.ReadByte();
                Require(CrewHomes.Decode(r,out var heard) && heard.Kind==HomeKind.Pad && heard.Site==0 && heard.Spot.Equals(ask.Spot),"a host reads a guest's wish for a pad");
            }
            Require(RobotCode.Read(copy,RobotCode.Write(site)) && copy.Pads[pad].Laid==site.Pads[pad].Laid && copy.Crews[charger].Units[0].Task==site.Crews[charger].Units[0].Task,"a guest reads the same");
            for(int i=0;i<4;i++)
            {
                yield return Hurry(20,()=>site.Crews[charger].Units.Any(u=>u.Leg<u.Legs.Count && u.Legs[u.Leg].Kind==RobotLeg.Sort.Weld && u.Time>1.5f));
                int who=Array.FindIndex(site.Crews[charger].Units,u=>u.Leg<u.Legs.Count && u.Legs[u.Leg].Kind==RobotLeg.Sort.Weld);
                if(who>=0)
                {
                    var bead=site.Crews[charger].Units[who].Legs[site.Crews[charger].Units[who].Leg].Target;
                    var from=bead+(bead-site.Crews[charger].At[who]).normalized*1.6f+new Vector2(1.6f,0);
                    var f=site.Fittings[pad];
                    yield return View($"home-uses-weld-{i}",site,new Vector3(from.x,f.Position.y+1.25f,from.y),new Vector3(bead.x,f.Position.y+.25f,bead.y),52,false);
                }
                yield return Hurry(3);
            }
            yield return Hurry(300,()=>site.Pads[pad].Full);
            yield return Hurry(2);
            yield return View("home-uses-watch",site,new Vector3(1,0,1.5f),new Vector3(5,.3f,6),58);
            yield return Hurry(60,()=>site.Crews[charger].Idle);
            var bike=game.Vehicles.Count>0?game.Vehicles[0]:null;
            if(bike!=null)
            {
                var f=site.Fittings[pad];
                var middle=World(site,new Vector3(f.Position.x,site.Pads[pad].Face(f,new Vector2(f.Position.x,f.Position.z))+.05f,f.Position.z));
                Debug.Log("LOOK uses trike stands "+bike.Place(middle,Quaternion.Euler(0,40,0)));
                yield return Settle(40);
                Debug.Log($"LOOK uses trike {game.Home.Into(site,bike.Root.position).y-site.Pads[pad].Face(f,new Vector2(f.Position.x,f.Position.z)):F3} m over the plates");
                yield return View("home-uses-trike",site,new Vector3(1.5f,0,1.8f),new Vector3(5,.4f,6),50);
            }
            if(bike!=null)
            {
                var c=site.Crews[charger];
                // As near as its own hull lets it come.
                for(float d=3;d>1;d-=.05f)
                {
                    var b=RobotPlan.Bay(site.Fittings[charger],0,d);
                    if(!bike.Place(World(site,new Vector3(b.x,site.Fittings[charger].Position.y+.4f,b.y)),Quaternion.Euler(0,40,0))) { Debug.Log($"LOOK uses trike touches at {d:F2}"); break; }
                }
                typeof(Vehicle).GetField("speed",System.Reflection.BindingFlags.Instance|System.Reflection.BindingFlags.NonPublic).SetValue(bike,5f);
                game.Home.Tick(1/30f);
                Debug.Log($"LOOK uses trike available {bike.Available} speed {bike.Speed} at {game.Home.Into(site,bike.Root.position)} "+Tell(site));
                Require(!c.Units[0].Stands,"a trike at speed throws one over");
                bike.Place(World(site,new Vector3(5,.6f,6)),Quaternion.identity);
                yield return Hurry(12);
                Require(c.Units[0].Stands,"and it gets up by itself");
            }
            game.weather.DebugPanel.Set(game,WeatherPreset.Rain);
            yield return Settle(260);
            yield return View("home-uses-rain",site,new Vector3(1.5f,0,1.8f),new Vector3(5,.2f,6),50);
            game.weather.DebugPanel.Set(game,WeatherPreset.Clear);
            BinarySystem.Reset(Dark());
            Ledger.Provision(0,20000);
            Set(HomeKind.Pad,At(-1,15),30,false);
            yield return Settle(20);
            yield return Hurry(55);
            {
                var f=site.Fittings[site.Crews[charger].Pad];
                yield return View("home-uses-night",site,Vector3.up*(f.Position.y+1.6f)+Flat(f.Position+f.Rotation*new Vector3(-6,0,-7)),f.Position,54,false);
                yield return Hurry(5);
                yield return View("home-uses-night-2",site,Vector3.up*(f.Position.y+1.6f)+Flat(f.Position+f.Rotation*new Vector3(5,0,-7.5f)),f.Position,54,false);
            }
            BinarySystem.Reset(0);
            game.Pack.Reset();
            place(At(1,24),180);
            yield return Settle(30);
            yield return Tap(RobotBuilderKey());
            yield return Settle(20);
            press(new[]{Key.Q});
            yield return frames(1);
            Debug.Log($"LOOK uses wheel open {game.Build.Choosing} held {game.Pack.Held}");
            HomeWheel.Find(HomeKind.Pad,out int page,out _);
            for(int i=0;i<8 && game.Build.Wheel.Page!=page;i++) yield return Click();
            yield return frames(30);
            var hud=game.GetComponent<Instruments>();
            hud.enabled=true;
            yield return frames(60);
            yield return hold("home-uses-wheel");
            hud.enabled=false;
            press(Array.Empty<Key>());
            yield return frames(3);
        }

        static IEnumerator Mishaps()
        {
            Clear();
            BinarySystem.Reset(0);
            Ledger.Provision(0,240+10*30);
            var anchor=Find(4,4,.6f,0,0,24,50);
            var middle=new Vector3(4.5f,0,4.5f);
            HomeSite site=null;
            void Set(HomeKind kind,Vector3 at,float yaw)
            {
                var draft=site??new HomeSite { Anchor=anchor };
                draft.Plan(at,out double e,out double n);
                game.Home.Ground(OceanWorld.World,e,n,out float y);
                var f=new HomeFitting { Kind=kind, Mount=HomeMount.Ground };
                f.Set(new Vector3(at.x,y-anchor.Level,at.z),yaw);
                var no=Ledger.Commit(new HomeEdit { Action=HomeAction.Place, Site=site?.Id??0, Revision=site?.Revision??0, Kind=kind, Spot=f, Anchor=anchor },Free,out var made);
                Require(no==HomeRefusal.None,$"{kind} stands, {no}");
                site=made;
                if(kind==HomeKind.Charger) Twin(site);
            }
            place(World(new HomeSite { Anchor=anchor },middle+new Vector3(-12,0,0)),90);
            yield return Settle(10);
            Set(HomeKind.Charger,middle+new Vector3(9,0,-4),270);
            Set(HomeKind.Pad,middle,0);
            var crew=site.Crews.Values.First();
            var pad=site.Pads.Values.First();
            var f=site.Fittings[crew.Pad!=0?crew.Pad:site.Pads.Keys.First()];
            yield return Hurry(200,()=>crew.Units[0].Laden && crew.Units[0].Legs[crew.Units[0].Leg].Kind==RobotLeg.Sort.Move);
            Debug.Log("LOOK mishaps "+Tell(site));
            // A pilot steps in front of it.
            var u=crew.Units[0];
            var leg=u.Legs[u.Leg];
            var ahead=leg.To+(leg.To-leg.From).normalized*.6f;
            place(World(site,new Vector3(ahead.x,f.Position.y,ahead.y)),0);
            yield return Hurry(6);
            Require(u.Held && u.Pace==0,"it stops for a pilot in its way: "+Tell(site));
            float gap=(crew.At[0]-new Vector2(game.Home.Into(site,game.transform.position).x,game.Home.Into(site,game.transform.position).z)).magnitude;
            Debug.Log($"LOOK mishaps stopped {gap:F2} m before him");
            yield return View("home-mishap-waits",site,new Vector3(ahead.x-3.5f,0,ahead.y-3),new Vector3(ahead.x,f.Position.y+.6f,ahead.y),50);
            place(World(site,middle+new Vector3(-12,0,0)),90);
            yield return Hurry(3);
            Require(!u.Held,"and goes on when he is gone");
            typeof(HomeField).GetMethod("Topple",System.Reflection.BindingFlags.Static|System.Reflection.BindingFlags.NonPublic).Invoke(null,new object[]{crew,1,Vector2.right,.35f});
            yield return Hurry(1);
            yield return View("home-mishap-over",site,new Vector3(crew.At[1].x-3,0,crew.At[1].y-3),new Vector3(crew.At[1].x,f.Position.y+.3f,crew.At[1].y),45);
            yield return Hurry(4);
            yield return View("home-mishap-rises",site,new Vector3(crew.At[1].x-3,0,crew.At[1].y-3),new Vector3(crew.At[1].x,f.Position.y+.3f,crew.At[1].y),45);
            yield return Hurry(5);
            Require(crew.Units[1].Stands,"it rights itself: "+Tell(site));
            typeof(HomeField).GetMethod("Topple",System.Reflection.BindingFlags.Static|System.Reflection.BindingFlags.NonPublic).Invoke(null,new object[]{crew,1,Vector2.left,.35f});
            yield return Hurry(18,()=>crew.Units[1].Stands && !crew.Units[1].Displaced);
            Require(crew.Units[1].Stands && !crew.Units[1].Displaced,"it also recovers from the second fall: "+Tell(site));
            typeof(HomeField).GetMethod("Topple",System.Reflection.BindingFlags.Static|System.Reflection.BindingFlags.NonPublic).Invoke(null,new object[]{crew,1,Vector2.right,.35f});
            yield return Hurry(.5f);
            // Walks up, looks at it and presses E.
            var lies=new Vector3(crew.At[1].x,f.Position.y,crew.At[1].y);
            place(World(site,lies+new Vector3(0,.1f,-2)),0);
            game.Pack.Stow();
            yield return Settle(15);
            var solid=game.Home.Of(site).Yard.Solid[crew.Id][1];
            yield return Aim(solid.bounds.center);
            yield return frames(3);
            Debug.Log($"LOOK mishaps prompt '{game.Prompt}'");
            yield return Tap(Key.E);
            Require(crew.Units[1].Rising || crew.Units[1].Stands,$"E sets it up, {game.Prompt}");
            yield return Hurry(4);
            Require(crew.Units[1].Stands,"and it stands again");
            place(World(site,middle+new Vector3(-12,0,0)),90);
            for(int i=0;i<40 && !crew.Idle;i++) { yield return Hurry(10); Debug.Log("LOOK mishaps "+Tell(site)); }
            Require(pad.Count==10 && crew.Idle && !crew.Units[0].Help,$"ten crates make ten plates, then they park: {Tell(site)}");
            yield return View("home-mishap-short",site,middle+new Vector3(-6,0,-8),middle,55);
            Ledger.Provision(0,600);
            for(int i=0;i<40 && !(pad.Full && crew.Idle);i++) yield return Hurry(10);
            Require(pad.Full,"new crates bring them out again");
            // Taken up under their tracks.
            Set(HomeKind.Pad,middle+new Vector3(0,0,14),0);
            ushort second=site.Pads.Keys.Max();
            yield return Hurry(200,()=>crew.Units.Any(o=>o.Laden) && site.Pads[second].Count>2);
            int laid=site.Pads[second].Count, held=crew.Units.Count(o=>o.Laden), had=Ledger.Stock(0)+site.Stock;
            var up=Ledger.Commit(new HomeEdit { Action=HomeAction.Remove, Site=site.Id, Revision=site.Revision, Fitting=second, Found=HomeKind.Pad },Free,out _);
            Require(up==HomeRefusal.None && Ledger.Stock(0)+site.Stock==had+30*(laid+held),$"{laid} plates and {held} on the racks come back, {up} {had} to {Ledger.Stock(0)+site.Stock}");
            yield return Hurry(60,()=>crew.Idle);
            Require(crew.Idle && !crew.Units.Any(o=>o.Laden || o.Help),"and the robots drive home: "+Tell(site));
            had=Ledger.Stock(0)+site.Stock;
            up=Ledger.Commit(new HomeEdit { Action=HomeAction.Remove, Site=site.Id, Revision=site.Revision, Fitting=crew.Id, Found=HomeKind.Charger },Free,out _);
            yield return frames(3);
            Require(up==HomeRefusal.None && Ledger.Stock(0)+site.Stock==had+240 && game.Home.Of(site).Yard.Models.Count==0,"robots and charger give their weight back");
            Debug.Log("LOOK mishaps "+Tell(site));
        }
    }
}
#endif
