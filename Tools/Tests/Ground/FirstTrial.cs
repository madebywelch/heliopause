#if UNITY_EDITOR
using System;
using System.Collections;
using System.Collections.Generic;
using System.Linq;
using System.Reflection;
using UnityEngine;
using UnityEngine.InputSystem;
using Tool=Heliopause.Inventory.Tool;

namespace Heliopause
{
    public sealed partial class Expedition
    {
        internal bool FurnaceAdviceVisible => Answer.Length==0 && advice is { Seen:true, Furnace:true } && advice.Live();
        internal bool CanFillWithOre => ActionChoices && !PlantChoices && second==Alternative.Fill;
        internal bool CanPlaceBox(Shipment box) => focus==Use.Freight && freightSlot==box.Slot &&
            (freightAction==FreightAction.Secure || freightAction==FreightAction.SetDown && freightBed==0);
        internal bool CanTakeCable(HomeSite site,in HomeFitting post) => LooseCableInReach==site ||
            !Full && site.Cable.Carrier<0 && !site.Cable.Plugged && !site.Cable.Lies && PointingAtCable(site,post,stow:false);
        internal bool CanUnplugCable(HomeSite site) => focus==Use.Home && portShip>=0 && homeView?.Site==site &&
            site.Cable.Plugged && site.Cable.Ship==portShip;
        internal bool CanReelCable(HomeSite site) => focus==Use.Home && homeView?.Site==site &&
            (atShelter || promptMachine==HomeKind.PowerPost) && !atPlug && site.Cable.Lies;
    }

    // The first two hours of a new journey in one go, on foot and with keys, by somebody who has
    // never seen the game. No jump from place to place: every metre is walked and every lump dug.
    // HELIOPAUSE_LOOK_VIEWS=power-first, HELIOPAUSE_SHIP=Swift, HELIOPAUSE_SITE_SEED=987735 and a HELIOPAUSE_SAVE_ROOT.
    // power-first-1 and -2 begin at the second and third place, -ore unfolds the crate at the iron.
    public static partial class HomeViews
    {
        static float began, walked, dug, idle;
        static int shots;
        static void Note(FormattableString text) => Debug.Log($"LOOK first {TimeSpan.FromSeconds(onStopwatch ? Time.realtimeSinceStartupAsDouble-wallStart+startMinute*60 : Time.time-began):h\\:mm\\:ss} {FormattableString.Invariant(text)}");

        // What the game says, when it says it.
        sealed class Ear : MonoBehaviour
        {
            string message="", prompt="";
            void LateUpdate()
            {
                if(game.Message!=message && (message=game.Message).Length>0 && !message.Contains(" grade    ")) Note($"    says '{message}'");
                if(game.Prompt!=prompt && (prompt=game.Prompt??"").Length>0) Note($"    offers '{prompt}'");
            }
        }

        static float Flat(Vector3 a,Vector3 b) => new Vector2(a.x-b.x,a.z-b.z).magnitude;
        static Vector3 Ground(double east,double north) => Quaternion.Inverse(game.Rotation)*new Vector3((float)(east-game.Latitude*OceanWorld.Radius),
            (float)(OceanWorld.IntactHeight(0,east,north,0)-game.Local.Position.y),(float)(north-game.SurfaceAngle*OceanWorld.Radius));

        // Whether a body fits through that way. Slopes that one walks up are no wall.
        static bool Free1(float yaw,float far)
        {
            var way=Quaternion.Euler(0,yaw,0)*Vector3.forward;
            return !Physics.CapsuleCast(game.transform.position+Vector3.up*.75f,game.transform.position+Vector3.up*1.6f,.3f,way,out var hit,far,Physics.DefaultRaycastLayers,QueryTriggerInteraction.Ignore) || hit.normal.y>.6f;
        }

        // Runs there as a hand would: straight on, and round whatever stands in the way.
        static IEnumerator Go(string what,Func<Vector3> goal,float until,bool run=true,float limit=900,bool quiet=false)
        {
            if(!quiet && !game.Outside) yield return LeaveShip1();
            if(!quiet && game.Home.Indoors) yield return Leave();
            float t=Time.time, far=Flat(goal(),game.transform.position), mark=Time.time, evade=0, side=1, round=0, best=far, better=Time.time;
            var stood=game.transform.position;
            var last=stood;
            int snags=0;
            float way=0;
            while(Flat(goal(),game.transform.position)>until && Time.time-t<limit)
            {
                float d=Flat(goal(),game.transform.position);
                if(d<best-1) (best,better)=(d,Time.time);
                if(!quiet && game.transform.position.sqrMagnitude>game.Hull.Reach*game.Hull.Reach && Time.time-better>9 && Lands(out float deep) && deep>.9f && dugout++<4)
                {
                    yield return Climb1(goal,deep);
                    better=Time.time;
                    continue;
                }
                if(Time.time-better>45) { Note($"    gives up on the way to {what} at {game.transform.position:F1}, {d:F0} m off"); break; }
                if(!onStopwatch) Time.captureDeltaTime=d>30?1/15f:1/30f;
                var at=goal()-game.transform.position;
                float straight=Mathf.Atan2(at.x,at.z)*Mathf.Rad2Deg, yaw=straight;
                if(!quiet)
                {
                    float look=Mathf.Min(3.5f,Mathf.Max(.6f,d-.4f));
                    if(!Free1(straight,look))
                    {
                        // The side that he began with, as long as he goes round this thing.
                        if(Time.time>round) side=Enumerable.Range(1,14).Select(k=>k*12f).FirstOrDefault(a=>Free1(straight+a,look)) is var r && Enumerable.Range(1,14).Select(k=>k*12f).FirstOrDefault(a=>Free1(straight-a,look)) is var l && (r==0 || l!=0 && l<r)?-1:1;
                        round=Time.time+2.5f;
                        for(int k=1;k<15;k++) if(Free1(straight+side*12*k,look)) { yaw=straight+side*12*k; break; }
                    }
                }
                face(yaw,3);
                var keys=new List<Key>{ Key.W };
                if(run && d>4) keys.Add(Key.LeftShift);
                if(Time.time<evade) { keys.Add(side>0?Key.D:Key.A); if(snags%2==0) keys.Add(Key.Space); }
                if(game.Feet.EdgeInReach && Time.time%1<.2f) keys.Add(Key.Space);
                press(keys.ToArray());
                yield return frames(1);
                way+=Flat(game.transform.position,last);
                last=game.transform.position;
                if(Time.time-mark<1) continue;
                if(Flat(stood,last)<.35f*Mathf.Max(.15f,game.Load.Pace) && Time.time>evade)
                {
                    if(snags++%3==2) side=-side;
                    evade=Time.time+1.1f;
                }
                (stood,mark)=(last,Time.time);
            }
            press(Array.Empty<Key>());
            if(!onStopwatch) Time.captureDeltaTime=1/30f;
            yield return frames(4);
            walked+=Time.time-t;
            if(!quiet) Note($"to {what}: {far:F0} m in {Time.time-t:F0} s with {game.Load.Kg:F0} kg, {way:F0} m on the way, {snags} snags, now {Flat(goal(),game.transform.position):F1} m off");
        }

        static int dugout;
        // Metres under the old ground.
        static float Under1(Vector3 at)
        {
            var p=game.Rotation*at;
            return (float)(OceanWorld.IntactHeight(game.Latitude*OceanWorld.Radius+p.x,game.SurfaceAngle*OceanWorld.Radius+p.z)-game.Local.Position.y-p.y);
        }
        // How deep he stands under the old ground.
        static bool Lands(out float deep)
        {
            var p=game.Rotation*game.transform.position;
            deep=(float)(OceanWorld.IntactHeight(game.Latitude*OceanWorld.Radius+p.x,game.SurfaceAngle*OceanWorld.Radius+p.z)-game.Local.Position.y-p.y);
            return game.Outside;
        }
        // Out of his own pit: the tool ahead, the feet behind it, and up.
        static IEnumerator Climb1(Func<Vector3> goal,float deep)
        {
            // The first owned box can be secured aboard while a later one fills both hands.
            press(Array.Empty<Key>());
            var carried=game.Manifest.CarriedBy(0);
            if(carried!=null) yield return SetBoxDown(carried,FreightStage.Ground);
            yield return HandsFree();
            yield return JourneyDig();
            yield return frames(10);
            Require(game.Manifest.CarriedBy(0)==null,"hands free for the earth mover");
            float t=Time.time;
            while(Time.time-t<40 && Lands(out float now) && now>.4f)
            {
                var at=goal()-game.transform.position;
                // As high as there is still a wall to look at.
                float yaw=Mathf.Atan2(at.x,at.z)*Mathf.Rad2Deg, up=34;
                while(up>15 && !Physics.Raycast(game.eyes.transform.position,Quaternion.Euler(-up,yaw,0)*Vector3.forward,4.4f)) up-=2;
                face(yaw,-Mathf.Min(up,29));
                if(game.Feet.EdgeInReach) { Pointer(false); press(new[]{Key.W,Key.Space}); yield return frames(3); press(new[]{Key.W}); yield return frames(20); continue; }
                press(new[]{Key.W});
                Pointer(true);
                yield return frames(1);
            }
            Pointer(false);
            press(Array.Empty<Key>());
            Lands(out float left);
            Note($"    in his own pit, {deep:F1} m deep. Dug for {Time.time-t:F0} s, {left:F1} m left");
            if(shots++<9) Snap("first-pit-"+shots);
            if(carried!=null) yield return PickBoxUp(carried);
        }

        // The richest ore of a kind that he can point at from where he stands.
        static bool Spy(Matter ore,out Vector3 best,float reach=4.4f,float deepest=1.2f)
        {
            var eye=game.eyes.transform.position;
            float top=0;
            best=default;
            for(int i=0;i<500;i++)
            {
                var way=Quaternion.Euler(Mathf.Lerp(-15,80,(i+.5f)/500),i*137.508f,0)*Vector3.forward;
                if(!Physics.Raycast(eye,way,out var hit,reach,Physics.DefaultRaycastLayers,QueryTriggerInteraction.Ignore) || !GroundBed.Terrain(hit.collider)) continue;
                var p=game.Rotation*(hit.point+way*.12f);
                if(Under1(hit.point)>deepest || Flat(hit.point,game.transform.position)<1.4f) continue;
                if(Strata.Identify(OceanWorld.World,game.Latitude*OceanWorld.Radius+p.x,game.SurfaceAngle*OceanWorld.Radius+p.z,game.Local.Position.y+p.y,out float grade)!=ore || grade<=top) continue;
                (best,top)=(hit.point,grade);
            }
            return top>0;
        }
        // The next piece of it that shows in the open round him.
        static bool Shows(Matter ore,out Vector3 near,float range=30,float least=0)
        {
            near=default;
            float best=float.PositiveInfinity;
            var me=game.transform.position;
            for(float x=-range;x<=range;x+=1.5f) for(float z=-range;z<=range;z+=1.5f)
            {
                float d=new Vector2(x,z).magnitude;
                if(d>=best || d<least || !Physics.Raycast(new Vector3(me.x+x,me.y+30,me.z+z),Vector3.down,out var hit,80,Physics.DefaultRaycastLayers,QueryTriggerInteraction.Ignore) || !GroundBed.Terrain(hit.collider)) continue;
                var p=game.Rotation*(hit.point+Vector3.down*.15f);
                if(Under1(hit.point)>1f) continue;
                if(Strata.Identify(OceanWorld.World,game.Latitude*OceanWorld.Radius+p.x,game.SurfaceAngle*OceanWorld.Radius+p.z,game.Local.Position.y+p.y,out _)!=ore) continue;
                (near,best)=(hit.point,d);
            }
            return best<float.PositiveInfinity;
        }

        static int Lumps(Matter ore) => game.Pack.Store.Holds(Stuff.Item(ore));

        static IEnumerator Dig(Matter ore,int want,Func<int> count=null)
        {
            count??=()=>Lumps(ore);
            float t=Time.time;
            int had=count(), moves=0;
            yield return JourneyDig();
            yield return frames(15);
            float limit=Time.time+(want-had)*4+60, fed=Time.time;
            int had2=had;
            bool beforeCut=only=="power-first-pin";
            while(count()<want && Time.time<limit)
            {
                if(count()>had2) (had2,fed)=(count(),Time.time);
                bool dry=Time.time-fed>9;
                if(!Spy(ore,out var at) || dry)
                {
                    if(dry) { Note($"    nothing for 9 s, aims at {at-game.transform.position:F1}, feet {game.transform.position.y:F1}"); fed=Time.time; if(shots++<6) Snap("first-dry-"+shots); }
                    Pointer(false);
                    if(!Shows(ore,out var near,30,dry?5:0) || moves>25) { Note($"    no {ore} to be seen any more"); break; }
                    moves++;
                    var from=near;
                    yield return Go("the next piece",()=>from,2.4f,false,14,true);
                    continue;
                }
                yield return Aim(at);
                if(beforeCut) { Snap("01-first-iron"); beforeCut=false; }
                yield return Push();
                for(int i=0;i<55 && count()<want;i++) yield return frames(1);
            }
            Pointer(false);
            yield return frames(30);
            dug+=Time.time-t;
            int got=count()-had;
            Note($"dug {got} lumps of {ore}, {got*3} kg, in {Time.time-t:F0} s, {got*180/Mathf.Max(1,Time.time-t):F0} kg a minute, {moves} steps aside, {game.Load.Kg:F0} kg on him at {100*game.Load.Pace:F0}% pace, feet {game.transform.position.y:F1}");
        }

        static IEnumerator Wait(string what,Func<bool> done,float limit)
        {
            float t=Time.time;
            if(!onStopwatch) Time.captureDeltaTime=1/12f;
            while(!done() && Time.time-t<limit) yield return frames(1);
            if(!onStopwatch) Time.captureDeltaTime=1/30f;
            idle+=Time.time-t;
            Note($"waited {Time.time-t:F0} s for {what}{(done()?"":", in vain")}");
        }

        // Out of the pack or the stores with a shift click on every slot that fits.
        static IEnumerator Shift(Func<Tool,bool> fit,bool fromPack=true)
        {
            for(int i=fromPack?0:Inventory.SlotCount;i<(fromPack?Inventory.SlotCount:Inventory.Total);i++)
                if(fit(game.Pack.At(i).Item)) yield return Slot(i);
        }

        // On foot between the cabin and the ground, through the hatch.
        static Vector3 Lobby => game.Hull.Side.Landing;
        static Vector3 Yard1 => game.Hull.Side.Sill + game.Hull.Side.Out*4.1f;
        static Vector3 Step => game.Hull.Side.Sill;
        static Vector3 Hatch1 => new(game.Hull.Entry.Out*game.Hull.Entry.Seal,1.2f,game.Hull.Entry.Z);
        static IEnumerator LeaveShip1()
        {
            if(game.Outside) yield break;
            yield return Go("the hatch",()=>Lobby,.5f,false,20,true);
            if(!game.SideHatchOpen)
            {
                yield return Aim(Hatch1);
                yield return frames(3);
                yield return Tap(Key.E);
                yield return frames(75);
            }
            yield return Go("the ground",()=>Yard1,1,false,20,true);
            Note($"outside {game.Outside} at {game.transform.position:F1}");
        }
        static IEnumerator In()
        {
            if(!game.Outside) yield break;
            // The slings and hatch are on opposite sides. Go round the stern to
            // stay clear of the landing legs before lining up with the narrow steps.
            if(game.Hull.Slings!=null && game.transform.position.x*game.Hull.Entry.Out<0 && Flat(game.transform.position,Step)<12)
            {
                float behind=-game.Hull.Reach-1;
                yield return Go("behind the slings",()=>new Vector3(-Yard1.x,0,behind),.7f,false,15,true);
                yield return Go("round the stern",()=>new Vector3(Yard1.x,0,behind),.7f,false,15,true);
            }
            yield return Go("the steps",()=>Yard1,.25f,true,200);
            Require(Flat(Yard1,game.transform.position)<2,$"reached the steps at {game.transform.position:F1}");
            yield return Go("the door",()=>Step,.35f,false,9,true);
            if(!game.SideHatchOpen) { yield return Aim(Hatch1); yield return frames(4); yield return Tap(Key.E); yield return frames(75); }
            if(only is "home-hour-oil" or "home-quest")
            {
                // At the lip, line up with the centre of the doorway and jump if walking stalls.
                for(int i=0;i<4 && game.Outside;i++)
                {
                    yield return Aim(Hatch1);
                    yield return PlayFor(1,()=>!game.Outside,Key.W);
                    if(!game.Outside) break;
                    Note($"at sill {Step:F2}, feet {game.transform.position:F2}, open {game.SideHatchOpen}");
                    // A high sill can leave us under the hull. Return outside
                    // the steps, then take the climb prompt as soon as it appears.
                    yield return Go("line up",()=>Yard1,.18f,false,5,true);
                    yield return Go("jump point",()=>Step+game.Hull.Side.Out*1.3f,.15f,false,5,true);
                    yield return Aim(Hatch1);
                    bool Climb()=>game.ClimbOffered;
                    yield return PlayFor(.9f,()=>!game.Outside || Climb(),Key.W,Key.Space);
                    if(game.Outside && Climb()) yield return Tap(Key.E);
                }
            }
            yield return Go("the cabin",()=>Lobby,.6f,false,20,true);
            Note($"aboard {!game.Outside} at {game.transform.position:F1}");
            Require(!game.Outside,$"boarded the ship at {game.transform.position:F1}");
        }

        static HomeSite Home1 => Ledger.Sites.Count>0?Ledger.Sites[0]:null;
        static HomeFitting Hearth => Home1.Fittings.Values.First(f=>f.Kind==HomeKind.Furnace);
        static ItemStore Fire => Home1.Lockers[Hearth.Id];

        // The door of the shelter, which faces the ship, and so many metres out of it.
        static Vector3 Door(float beyond,float high=0)
        {
            var at=(Vector3)game.Home.Of(Home1).Doors[0].Pose.GetColumn(3);
            var way=new Vector3(at.x,0,at.z).normalized;
            return World(Home1,new Vector3(at.x,0,at.z)+way*beyond+Vector3.up*high);
        }
        static IEnumerator Pull()
        {
            if(game.Home.Of(Home1).Doors[0].Aperture>.5f) yield break;
            yield return Aim(Door(0,1.2f));
            yield return frames(4);
            yield return Tap(Key.E);
            yield return frames(25);
        }
        static IEnumerator Enter()
        {
            if(game.Home.Indoors) yield break;
            yield return Go("the shelter",()=>Door(1.9f),.4f);
            for(int i=0;i<3 && !game.Home.Indoors;i++)
            {
                yield return Pull();
                yield return Go("inside",()=>Door(-1.1f),.35f,false,5,true);
            }
        }
        static IEnumerator Leave()
        {
            for(int i=0;i<3 && game.Home.Indoors;i++)
            {
                yield return Go("the door",()=>Door(-.9f),.3f,false,5,true);
                yield return Pull();
                yield return Go("the way out",()=>Door(2.2f),.6f,false,6,true);
            }
        }

        static IEnumerator Stoke(string picture=null)
        {
            yield return Enter();
            yield return HandsFree();
            yield return Aim(World(Home1,Hearth.Position+Vector3.up*.7f));
            yield return frames(6);
            yield return Tap(Key.E);
            yield return frames(6);
            Require(game.Pack.Oven!=null,$"the furnace opens, prompt '{game.Prompt}'");
            yield return Shift(Stuff.IsMaterial,false);
            yield return Shift(Stuff.IsOre);
            yield return frames(20);
            if(picture!=null) Snap(picture);
            Note($"furnace holds {Holds(Fire)}; pack {Holds(game.Pack.Store)}; {HomeField.Fire(Home1,Hearth.Id)}");
            yield return Tap(Key.Tab);
        }
        static IEnumerator Empty()
        {
            yield return Enter();
            yield return Aim(World(Home1,Hearth.Position+Vector3.up*.7f));
            yield return frames(6);
            yield return Tap(Key.E);
            yield return frames(6);
            yield return Shift(Stuff.IsMaterial,false);
            yield return Tap(Key.Tab);
            Note($"took the bars: {Holds(game.Pack.Store)}, left {Holds(Fire)}");
        }
        static bool Melting => Furnaces.Of(Home1,Hearth.Id).Busy(Fire,true);
        static int Bars(Substance s) => Fire.Holds(Stuff.Item(s));

        static IEnumerator Printed(Tool thing,string picture=null)
        {
            Require(MakerPlaces.Of(game.Hull,out var pose),"the ship has a printer");
            var front=pose.position+pose.forward*1.1f;
            yield return Go("the printer",()=>front,.45f,false,15,true);
            var middle=pose.position+pose.up*.33f+pose.forward*.2f;
            game.Pack.Stow();
            yield return Aim(middle);
            yield return frames(6);
            yield return Tap(Key.E);
            yield return frames(8);
            if(picture!=null) Snap(picture);
            Require(game.Pack.Printer!=null,$"printer opened at {game.transform.position:F1}, '{game.Prompt}'");
            bool on=game.Goods.Begin(Heliopause.Print.Row(thing)-1);
            Note($"prints {thing}: {on}");
            yield return Tap(Key.Tab);
            Require(on,$"printer started {thing}");
            yield return Wait("the "+thing,()=>game.Goods.Own.Finished,120);
            Require(game.Goods.Own.Finished,$"printer finished {thing}");
            yield return Aim(middle);
            yield return frames(5);
            yield return Tap(Key.E);
            yield return frames(8);
        }

        static void State(string when) => Note($"{when}: {(game.Outside?"outside":"aboard")} at {game.transform.position:F1}, {Holds(game.Pack.Store)}; stores {Holds(game.Stores)}; {(Box is null?"no box":$"box {Box.Stage} with {Box.Filled}")}; load {game.Mass.LoadKg:F0} of {game.Mass.RatedKg:F0}; {(Home1==null?"no home":$"home with {Home1.Fittings.Count} fittings, plugged {Home1.Cable.Plugged}, furnace {(Home1.Has(HomeKind.Furnace)?Holds(Fire)+" "+HomeField.Fire(Home1,Hearth.Id):"none")}")}; map {string.Join(", ",Enumerable.Range(0,game.Map.SurfacePinCount(0)).Select(i=>game.Map.Place(0,i).Name))}; clues {game.clues}; stock {Ledger.Stock(0)}");

        // Quit yesterday, Continue today. Needs the save folder of an earlier run, FROM in jlook.sh.
        static IEnumerator Again()
        {
            Page(true);
            Clear();
            Stand(cabin);
            game.OpenTitle();
            yield return frames(60);
            began=Time.time;
            game.gameObject.AddComponent<Ear>();
            Require(Journey.Available,"there is a flight to continue");
            Note($"the menu says '{Journey.Summary}'");
            yield return hold("first-40-menu");
            game.RequestContinue();
            for(int i=0;i<9000 && game.Boarding && game.Way?.Fault==null;i++) yield return frames(1);
            yield return frames(60);
            State("continued");
            Snap("first-41-continued");
            Require(game.Poor && game.Mass.RatedKg==Expedition.PoorLoad,"still a new journey with a ship for 1 t");
            if(only=="power-first-continue-full")
            {
                var cases=Enumerable.Range(0,game.Manifest.Capacity).Select(i=>game.Manifest[i]).Where(job=>job is {Own:true}).ToArray();
                Require(cases.Length==5 && cases.All(box=>box.Stage==FreightStage.Slung && box.Filled==Shipment.Most && LoadSlings.Borne(box)),
                    "all five full ore boxes remain slung");
                Require(game.Mass.LoadKg>=game.Mass.RatedKg && Home1?.Cable.Plugged==true && Home1.Has(HomeKind.Furnace) &&
                    game.Pack.Store.Holds(Tool.Lamp)==1 && game.Pack.Store.Holds(Tool.Foam)==0,
                    "the load, home, cable, hand lamp and absence of unearned tools survived");
            }
            yield return LeaveShip1();
            if(Home1!=null && Home1.Has(HomeKind.Furnace)) { yield return Enter(); yield return Aim(World(Home1,Hearth.Position+Vector3.up*.7f)); yield return frames(30); Note($"at the furnace '{game.Prompt}'"); Snap("first-42-furnace"); }
            yield return frames(200);
            State("a little later");
            Times();
        }
        static void Times()
        {
            string root=Environment.GetEnvironmentVariable("HELIOPAUSE_SAVE_ROOT"), text=root==null?"":System.IO.Path.Combine(root,"Journey times.txt");
            if(System.IO.File.Exists(text)) foreach(var line in System.IO.File.ReadAllLines(text)) Debug.Log("LOOK times "+line);
        }

        // Where each ore lies nearest to the grass, so that a mark does not stand over metres of soil.
        static IEnumerator Finds()
        {
            foreach(var (p,name,siteEast,siteNorth,east,north) in LandingSite.TrialMarks())
            {
                var ore=Enum.Parse<Matter>(name);
                var seen=new List<(float score,string line)>();
                float Deep(double e,double n,out int thick,out float rich)
                {
                    float y=OceanWorld.IntactHeight(e,n), first=99;
                    thick=0;
                    rich=0;
                    if(y<1) return 99;
                    for(float d=.1f;d<8;d+=.3f)
                    {
                        if(Strata.Identify(0,e,n,y-d,out float grade)!=ore) { if(first<99) break; if(d>7) break; continue; }
                        if(first==99) first=d;
                        thick++;
                        rich=Mathf.Max(rich,grade);
                    }
                    return first;
                }
                double e0=siteEast+east, n0=siteNorth+north;
                Note($"place {p} {name} now at {east},{north}: {Deep(e0,n0,out int was,out float good):F1} m of soil, {was*.3f:F1} m of ore, grade {good:F2}");
                for(int x=-240;x<=240;x+=4)
                {
                    for(int z=-240;z<=240;z+=4)
                    {
                        float deep=Deep(e0+x,n0+z,out int thick,out float rich);
                        if(deep>1.6f || thick<5) continue;
                        float far=new Vector2(east+x,north+z).magnitude;
                        seen.Add((deep*60+far*.4f-rich*60,FormattableString.Invariant($"{east+x},{north+z}: {deep:F1} m of soil, {thick*.3f:F1} m of ore, grade {rich:F2}, {far:F0} m from the ship")));
                    }
                    if(x%40==0) yield return frames(1);
                }
                foreach(var (_,line) in seen.OrderBy(v=>v.score).Take(6)) Note($"    {line}");
            }
        }

        static IEnumerator HandsFree()
        {
            if(!onStopwatch) game.Pack.Stow();
            else if(game.Pack.Held==Tool.Builder) yield return Tap(Key.Digit1+BuilderSlot());
            else if(game.Pack.Held==Tool.Grip) yield return Tap(Key.Digit1+game.Pack.GripIndex);
        }

        // A saved journey from before the separate Builder can have it in any free slot.
        static int BuilderSlot()
        {
            int slot=Array.FindIndex(game.Pack.Store.Slots,0,Inventory.BeltSize,s=>s.Item==Tool.Builder);
            Require(slot>=0,"Builder on belt");
            return slot;
        }

        static IEnumerator DrawBuilder()
        {
            if(!onStopwatch) yield return JourneyBuilder();
            else if(game.Pack.Held!=Tool.Builder) yield return Tap(Key.Digit1+BuilderSlot());
        }

        static IEnumerator UnfoldCrate()
        {
            int kit=Array.FindIndex(game.Pack.Store.Slots,s=>s.Item==Tool.Kit);
            yield return Tap(Key.Digit1+kit);
            float t=Time.time;
            for(int i=0,tries=0;i<48 && Ledger.Sites.Count==0;i++)
            {
                float a=(i*30)*Mathf.Deg2Rad, r=5+i/12*1.0f;
                yield return Aim(game.transform.position+new Vector3(Mathf.Cos(a)*r,0,Mathf.Sin(a)*r));
                yield return frames(8);
                if(!game.Build.Ready) { if(tries++<4) Note($"    crate: {game.Build.Why} '{game.Build.Note}' '{game.Build.Card}'"); continue; }
                Snap("first-07-crate");
                yield return Click();
                yield return frames(5);
            }
            Require(Home1!=null,"the crate unfolds");
            Note($"found room for the crate in {Time.time-t:F0} s, {Flat(World(Home1,Vector3.zero),game.Hull.Port.Contact):F0} m from the port of the ship");
            yield return Wait("the shelter",()=>game.Home.Of(Home1).Rising.Count==0,20);
        }

        static IEnumerator CraftAndHold(HomeKind kind)
        {
            var pack=game.Pack;
            int Slot() => Array.FindIndex(pack.Store.Slots,s=>s.Fitting==kind);
            void Step(QuestStage stage)
            {
                if(!FirstFive) return;
                var plan=game.QuestText((int)game.QuestPin);
                Note($"{game.QuestPin} {Hands.Spell(plan.Current,true)}");
                Require(plan.Machine==kind && plan.Stage==stage && plan.Slot==Slot(),"quest follows "+kind+" at "+stage);
            }
            yield return Tap(Key.Tab);
            Require(pack.Open,"open the pack");
            pack.SelectPackPage(true);
            if(Slot()<0)
            {
                Require(HomeRecipe.Known(kind),"craftable in pack: "+kind);
                Step(QuestStage.Craft);
                int index=Array.IndexOf(HomeRecipe.Choices,kind);
                if(pack.RecipeKind!=kind) yield return Choose(new Vector2(694+index%5*100,143+index/5*123));
                Require(pack.RecipeKind==kind,"select "+kind);
                if(FirstFive) { yield return frames(4); Snap("pack-craft-"+kind); }
                yield return Choose(new Vector2(998,688));
                Require(Slot()>=0,"craft "+kind+" in pack, "+game.Build.Recipe(kind).Why);
            }
            if(Slot()>=Inventory.BeltSize)
            {
                Step(QuestStage.Belt);
                pack.Use(game,Slot());
                yield return frames(3);
            }
            Require(Slot()>=0 && Slot()<Inventory.BeltSize,kind+" on belt");
            if(FirstFive) { yield return frames(4); Snap("pack-belt-"+kind); }
            yield return Tap(Key.Tab);
            Step(QuestStage.Select);
            yield return Tap(Key.Digit1+Slot());
            Require(pack.HeldFitting==kind,"holding "+kind);
            Step(QuestStage.Place);
        }

        static IEnumerator FirstShelter()
        {
            yield return DrawBuilder();
            yield return Down(Key.Q);
            yield return frames(20);
            Note($"wheel page {HomeWheel.Pages[game.Build.Wheel.Page].name}");
            Snap("first-06-wheel");
            press(Array.Empty<Key>());
            yield return frames(3);
            yield return UnfoldCrate();
            if(only=="home-quest")
            {
                Require(Home1.Power.Dark && !game.QuestDone(Quest.Room),"shelter waits for power");
                yield return HandsFree();
                yield return Cable();
                yield return PlayFor(4,()=>game.QuestDone(Quest.Room));
                CheckFinish(Quest.Room);
                yield return ReadPlan(Quest.Furnace);
            }
            else if(onStopwatch)
            {
                yield return TryLeg("pad",CheckPad());
                yield return TryLeg("charger",CheckCharger());
            }
            yield return Enter();
            Note($"in the shelter {game.Home.Indoors}");
            yield return CraftAndHold(HomeKind.Furnace);
            var inward=game.Home.Into(Home1,Door(-1))-game.Home.Into(Home1,Door(0));
            foreach(var at in new[]{0f,25,-25,45,-45,70,-70}.Select(a=>Quaternion.Euler(0,a,0)*inward.normalized*.85f+Vector3.up*.02f))
            {
                yield return Aim(World(Home1,at));
                yield return frames(6);
                if(game.Build.Ready) break;
            }
            yield return Click();
            yield return frames(30);
            Require(Home1.Has(HomeKind.Furnace),"the furnace stands");
            Note($"the furnace stands, {Ledger.Stock(0)} kg of stock left");
            if(only=="home-quest")
            {
                CheckFinish(Quest.Room);
                CheckFinish(Quest.Furnace);
            }
            yield return Stoke("first-08-furnace");
            if(only=="home-quest") yield break;
            yield return Aim(World(Home1,Hearth.Position+Vector3.up*.7f));
            if(onStopwatch) yield return PlayFor(14,()=>game.FurnaceAdviceVisible);
            else yield return frames(100);
            Snap("first-09-cold");
            Note($"in front of it: '{game.Prompt}'");

            yield return FitPost();
        }

        static IEnumerator FitPost()
        {
            // The post, outside the door on the side of the ship.
            yield return Leave();
            yield return CraftAndHold(HomeKind.PowerPost);
            var port=game.Hull.Port.Contact;
            for(int i=0;i<40 && !Home1.Has(HomeKind.PowerPost);i++)
            {
                var toward=(port-game.transform.position); toward.y=0;
                var way=Quaternion.Euler(0,(i%8)*45,0)*toward.normalized;
                yield return Aim(game.transform.position+way*(2.6f+i/8*.6f));
                yield return frames(6);
                if(!game.Build.Ready) { if(i<4) Note($"    post: {game.Build.Why} '{game.Build.Note}'"); continue; }
                yield return Click();
                yield return frames(10);
            }
            Require(Home1.Has(HomeKind.PowerPost),"the post stands");
            Note($"the post stands, {Ledger.Stock(0)} kg of stock left");
            yield return HandsFree();
            yield return Cable();
            Snap("first-10-plugged");
            if(only=="home-quest") yield break;
            yield return Enter();
            yield return Aim(World(Home1,Hearth.Position+Vector3.up*.7f));
            yield return frames(60);
            Snap("first-11-hungry");
            Note($"with power: '{game.Prompt}', {Home1.Power.Now.Heat:F1} kW of heat");
            yield return Leave();
        }

        static IEnumerator First()
        {
            if(only=="power-first-finds") { yield return Finds(); yield break; }
            if(only is "power-first-continue" or "power-first-continue-full") { yield return Again(); yield break; }
            const BindingFlags any=BindingFlags.NonPublic|BindingFlags.Static|BindingFlags.Instance;
            Type.GetType("Heliopause.LookViews,Assembly-CSharp-Editor").GetField("deadline",any).SetValue(null,UnityEditor.EditorApplication.timeSinceStartup+4200);
            var starts=(Array)typeof(LandingSite).GetProperty("Starts",any).GetValue(null);
            int which=only.Contains("first-1")?1:only.Contains("first-2")?2:0;
            if(which>0) { var first=starts.GetValue(0); starts.SetValue(starts.GetValue(which),0); starts.SetValue(first,which); }
            // Another ship would load the scene anew, and this run would end with the old one in silence.
            Require(Fleet.Starter==Fleet.Active,"HELIOPAUSE_SHIP=Swift, the ship of a new journey");
            Clear();
            Page(true);
            typeof(Expedition).GetMethod("MoveSite",any).Invoke(game,new object[]{5u});
            Stand(cabin);
            game.OpenTitle();
            yield return frames(60);
            began=Time.time;
            game.gameObject.AddComponent<Ear>();
            game.RequestJourney();
            float real=Time.realtimeSinceStartup;
            for(int i=0;i<9000 && game.Boarding && game.Way?.Fault==null;i++) yield return frames(1);
            game.weather.DebugPanel.Set(game,WeatherPreset.Clear);
            Note($"in the cabin after {Time.realtimeSinceStartup-real:F0} real seconds, at {game.transform.position:F1}, {Holds(game.Pack.Store)}, stock {Ledger.Stock(0)}");
            yield return frames(60);
            if(only!="power-first-pin") Snap("first-01-cabin");
            var here=LandingSite.Current;
            var near=new List<Lode>();
            Strata.Near(0,here.East,here.North,300,near);
            var iron=Reef(near,here,Matter.Iron,out float far,out _);
            double ironE, ironN;
            { var p=game.Rotation*iron; (ironE,ironN)=(here.East+p.x,here.North+p.z); }
            used.Clear();
            used.Add((ironE,ironN));
            Vector3 Mark(string name) { foreach(var f in here.Finds) if(f.name==name) return Ground(here.East+f.east,here.North+f.north); return default; }
            Note($"iron {far:F0} m, copper {Mark("Copper").magnitude:F0}, quartz {Mark("Quartz").magnitude:F0}, graphite {Mark("Graphite").magnitude:F0} m from the ship");
            yield return frames(120);

            if(only.EndsWith("-pad")) { yield return ByPad(()=>Ground(ironE,ironN)); yield break; }
            yield return LeaveShip1();
            if(only!="power-first-pin") Snap("first-02-yard");
            yield return Go("the iron",()=>Ground(ironE,ironN),2.6f);
            if(only=="power-first-pin")
            {
                yield return CheckQuestPin();
                yield break;
            }
            Snap("first-03-iron");
            yield return Dig(Matter.Iron,25);
            Snap("first-04-dug");
            yield return Tap(Key.Tab);
            yield return frames(10);
            Snap("first-05-pack");
            yield return Tap(Key.Tab);

            if(only.EndsWith("-pit"))
            {
                // Holds the button and looks down, until he stands deep in his own hole with a load.
                for(int n=0;n<40 && Under1(game.transform.position)<4;n++)
                {
                    var a=n*1.1f;
                    yield return Aim(game.transform.position+new Vector3(Mathf.Cos(a)*.9f,-.3f,Mathf.Sin(a)*.9f));
                    yield return Push();
                    yield return frames(50);
                }
                Pointer(false);
                Burden(75);
                yield return frames(330);
                Snap("first-pit-0");
                Note($"stands {Under1(game.transform.position):F1} m deep with {game.Load.Kg:F0} kg");
                yield return Go("back to the ship",()=>new Vector3(17,0,-3),1.5f);
                Snap("first-pit-out");
                yield break;
            }
            // Where he unfolds the crate: beside the ship, or right where he stands.
            bool there=only.EndsWith("-ore");
            if(!there) yield return Go("back to the ship",()=>new Vector3(17,0,-3),1.5f);
            yield return FirstShelter();

            // Iron alone does nothing. Out for the rest. He cannot know which is which, so the nearest comes first.
            var left=here.Finds.ToList();
            while(left.Count>0)
            {
                var f=left.OrderBy(o=>Flat(Ground(here.East+o.east,here.North+o.north),game.transform.position)).First();
                left.Remove(f);
                var ore=Enum.Parse<Matter>(f.name);
                double e=here.East+f.east, n=here.North+f.north;
                yield return Go(f.name.ToLowerInvariant(),()=>Ground(e,n),3,true,700);
                Snap("first-12-"+f.name.ToLowerInvariant());
                yield return Dig(ore,ore==Matter.Graphite?12:8);
                Snap("first-13-dug-"+f.name.ToLowerInvariant());
                if(ore!=Matter.Graphite) continue;
                // He wants to see something for his way first.
                yield return Stoke("first-14-steel");
                yield return Wait("the first steel",()=>Bars(Substance.Steel)>=4,200);
                Snap("first-15-steel");
                yield return Wait("some carbon",()=>Bars(Substance.Carbon)>=1 || !Melting,300);
                yield return Empty();
                yield return Leave();
                yield return In();
                yield return Printed(Tool.Box,"first-16-printer");
                Note($"in his hands {game.Load.Kg:F0} kg, {(Box is null?"no box":Box.Stage.ToString())}");
                Snap("first-17-box");
                yield return LeaveShip1();
                { var at=Fresh1(near); yield return Fill(at.e,at.n,"first"); }
                yield return Aboard();
            }
            yield return Stoke("first-20-all");
            yield return frames(150); // The fire waits four seconds for a second hand.
            yield return Wait("glass and wire",()=>Bars(Substance.Glass)>0 && Bars(Substance.Wire)>0 || !Melting,300);
            yield return Empty();
            yield return Leave();
            yield return In();
            yield return Printed(Tool.Lamp,"first-21-lamp");
            // The rest of the load, one box after the other.
            for(int round=2;round<9 && game.Mass.LoadKg<950;round++)
            {
                yield return In();
                yield return Printed(Tool.Box);
                var at=Fresh1(near);
                yield return Fill(at.e,at.n,"round "+round);
                yield return Aboard();
            }
            Snap("first-30-full");
            Require(game.Mass.LoadKg>=.95f*game.Mass.RatedKg,$"ship full at {game.Mass.LoadKg:F0} of {game.Mass.RatedKg:F0} kg");
            Note($"the ship has {game.Mass.LoadKg:F0} of {game.Mass.RatedKg:F0} kg. On foot {walked:F0} s, digging {dug:F0} s, waiting {idle:F0} s");
            Times();
            State("at the end");
            Journey.Save(game);
        }

        // The same beginning with a controller: out of the ship, the first ore, the shelter and its furnace.
        static Gamepad pad;
        static IEnumerator Thumb(Vector2 left,int n,Vector2 right=default,float r2=0,params UnityEngine.InputSystem.LowLevel.GamepadButton[] with)
        {
            for(int i=0;i<n;i++)
            {
                var state=new UnityEngine.InputSystem.LowLevel.GamepadState { leftStick=left, rightStick=right, rightTrigger=r2 };
                foreach(var b in with) state=state.WithButton(b);
                InputSystem.QueueStateEvent(pad,state);
                InputSystem.Update();
                yield return frames(1);
            }
        }
        static IEnumerator Tip(UnityEngine.InputSystem.LowLevel.GamepadButton b) { yield return Thumb(default,2,default,0,b); yield return Thumb(default,4); }
        static IEnumerator Roll(Func<Vector3> goal,float until,float limit)
        {
            var stood=game.transform.position;
            float mark=Time.time, side=1, evade=0;
            for(float t=Time.time;Flat(goal(),game.transform.position)>until && Time.time-t<limit;)
            {
                var at=goal()-game.transform.position;
                face(Mathf.Atan2(at.x,at.z)*Mathf.Rad2Deg,3);
                yield return Thumb(Time.time<evade?new Vector2(side,.3f):Vector2.up,1);
                if(Time.time-mark<1) continue;
                if(Flat(stood,game.transform.position)<.3f) { evade=Time.time+.9f; side=-side; }
                (stood,mark)=(game.transform.position,Time.time);
            }
            yield return Thumb(default,4);
        }
        static IEnumerator Trigger() { yield return Thumb(default,3,default,1); yield return Thumb(default,4); }
        static IEnumerator ByPad(Func<Vector3> rock)
        {
            const UnityEngine.InputSystem.LowLevel.GamepadButton use=UnityEngine.InputSystem.LowLevel.GamepadButton.West, next=UnityEngine.InputSystem.LowLevel.GamepadButton.RightShoulder;
            pad=InputSystem.AddDevice<Gamepad>();
            yield return Thumb(default,10);
            yield return Roll(()=>Lobby,.5f,20);
            yield return Aim(Hatch1);
            yield return Thumb(default,3);
            Note($"pad {game.Hands.OnPad}, at the hatch '{game.Prompt}'");
            yield return Tip(use);
            yield return frames(75);
            yield return Roll(()=>Yard1,1,20);
            Require(game.Outside,"a stick walks out of the ship");
            yield return Roll(()=>new Vector3(14,0,14),1,20);
            yield return Roll(rock,2.6f,60);
            for(int i=0;i<9 && game.Pack.Held!=Tool.Grip;i++) yield return Tip(next);
            Require(game.Pack.Held==Tool.Grip && game.Pack.Mode==GripMode.Dig,"R1 draws the multi-tool in Dig");
            for(int i=0;i<12 && Lumps(Matter.Iron)<8;i++) { if(Spy(Matter.Iron,out var at)) yield return Aim(at); yield return Thumb(default,60,default,1); }
            yield return Thumb(default,40);
            Require(Lumps(Matter.Iron)>3,"R2 digs ore");
            Note($"{Lumps(Matter.Iron)} lumps, says '{game.Message}'");
            Snap("first-pad-ore");
            // L1 from Dig passes empty hands and reaches the crate without drawing the Builder.
            const UnityEngine.InputSystem.LowLevel.GamepadButton previous=UnityEngine.InputSystem.LowLevel.GamepadButton.LeftShoulder;
            yield return Tip(previous);
            yield return Tip(previous);
            Require(game.Pack.Held==Tool.Kit,"L1 selects the shelter");
            yield return Roll(()=>new Vector3(17,0,-1),1.5f,60);
            for(int i=0;i<24 && Ledger.Sites.Count==0;i++)
            {
                float a=i*30*Mathf.Deg2Rad;
                yield return Aim(game.transform.position+new Vector3(Mathf.Cos(a)*5,0,Mathf.Sin(a)*5));
                yield return Thumb(default,8);
                if(i==0) { Note($"crate in hand: '{game.Build.Card}' '{game.Build.Note}' '{game.Build.Keys}'"); Snap("first-pad-crate"); }
                if(game.Build.Ready) yield return Trigger();
            }
            Require(Home1!=null,"R2 unfolds the crate");
            yield return Wait("the shelter",()=>game.Home.Of(Home1).Rising.Count==0,20);
            yield return Roll(()=>Door(1.9f),.4f,20);
            yield return Aim(Door(0,1.2f));
            yield return Thumb(default,4);
            Note($"at the door '{game.Prompt}'");
            yield return Tip(use);
            yield return frames(25);
            yield return Roll(()=>Door(-1.1f),.35f,8);
            Require(game.Home.Indoors,"and Square opens the door");
            Require(game.Build.Craft(HomeKind.Furnace)==HomeRefusal.None,"assemble the furnace from pack stock");
            yield return Tip(previous);
            Require(game.Pack.HeldFitting==HomeKind.Furnace,"L1 selects the crafted furnace");
            var inward=(game.Home.Into(Home1,Door(-1))-game.Home.Into(Home1,Door(0))).normalized;
            foreach(int turn in new[]{0,25,-25,45,-45,70,-70})
            {
                yield return Aim(World(Home1,Quaternion.Euler(0,turn,0)*inward*.85f+Vector3.up*.02f));
                yield return Thumb(default,6);
                if(!game.Build.Ready) continue;
                yield return Trigger();
                break;
            }
            Require(Home1.Has(HomeKind.Furnace),"R2 sets it down");
            for(int i=0;i<9 && game.Pack.Held!=Tool.None;i++) yield return Tip(UnityEngine.InputSystem.LowLevel.GamepadButton.East);
            yield return Aim(World(Home1,Hearth.Position+Vector3.up*.7f));
            yield return Thumb(default,8);
            Note($"at the furnace '{game.Prompt}'");
            yield return Tip(use);
            Require(game.Pack.Oven!=null,"Square opens the furnace");
            yield return Thumb(default,10);
            yield return Tip(UnityEngine.InputSystem.LowLevel.GamepadButton.North);
            Note($"after Triangle: {Holds(Fire)}, pack {Holds(game.Pack.Store)}");
            Snap("first-pad-furnace");
        }

        static IEnumerator Cable()
        {
            var site=Home1;
            Require(site.CableOutlet(out var column),"power cable outlet");
            if(column.Kind==HomeKind.FieldDoor)
            {
                // Follow the loose plug marker after takeoff. The ship can land
                // behind the shelter, so allow the walker to skirt its walls.
                if(FirstFive && site.Cable.Lies && game.Home.End(site,out var plug,out _,out _))
                {
                    yield return Go("loose power cable",()=>World(site,plug),1.1f,true,25);
                    yield return Aim(World(site,plug));
                    yield return frames(8);
                    Note($"at the plug '{game.Prompt}'");
                }
                if(game.LooseCableInReach!=site && game.ShelterCableInReach!=site)
                {
                    yield return Go("shelter socket",()=>Door(1.6f),.35f,false,25,!site.Cable.Lies);
                    yield return Aim(World(site,HomeField.DoorPort(column).Seat));
                }
            }
            else
            {
                yield return Go("the post",()=>World(site,column.Position+column.Rotation*new Vector3(0,0,1.7f)),.6f,false,20,true);
                yield return Aim(World(site,column.Position+new Vector3(0,.6f,0)));
            }
            yield return frames(8);
            Note($"at the outlet '{game.Prompt}'");
            if(only=="home-quest" && game.CanReelCable(site))
            {
                yield return Tap(Key.E);
                yield return PlayFor(1);
                Note($"reeled in '{game.Prompt}'");
            }
            if(FirstFive) Require(game.CanTakeCable(site,column),"power cable in reach");
            yield return Tap(Key.E);
            yield return frames(5);
            var front=game.Hull.Port.Contact+game.Hull.Port.Facing*Vector3.forward*1.5f;
            yield return Go("the port of the ship",()=>front,.4f,false,40);
            yield return Aim(game.Hull.Port.Seat);
            yield return frames(8);
            Note($"at the port '{game.Prompt}'");
            yield return Tap(Key.E);
            yield return frames(20);
            Require(site.Cable.Plugged && game.Home.Carried==null,$"plugged the cable into {game.Hull.Name}");
        }

        // Fresh iron at the surface, seven metres from every place where he has dug.
        static readonly List<(double e,double n)> used=new();
        static (double e,double n) Fresh1(List<Lode> near)
        {
            var here=LandingSite.Current;
            (double e,double n) best=used.Count>0?used[0]:default;
            float far=float.PositiveInfinity;
            for(int x=-80;x<=80;x+=2) for(int z=14;z<=160;z+=2)
            {
                double e=here.East+x, n=here.North+z;
                float d=new Vector2(x,z).magnitude, y=OceanWorld.IntactHeight(e,n);
                if(d>=far || used.Any(u=>Math.Abs(u.e-e)+Math.Abs(u.n-n)<8) || Strata.Identify(0,e,n,y-.4f,out _)!=Matter.Iron || Strata.Identify(0,e,n,y-1.4f,out _)!=Matter.Iron) continue;
                (far,best)=(d,(e,n));
            }
            used.Add(best);
            return best;
        }

        // The box to the iron, full, and the pack too as far as it pays.
        static IEnumerator Fill(double e,double n,string what)
        {
            var box=game.Manifest.CarriedBy(0);
            Require(box is { Own:true, Stage:FreightStage.Carried },$"carrying the printed box for {what}");
            yield return Go("the iron with the box",()=>Ground(e,n),4);
            yield return SetBoxDown(box,FreightStage.Ground);
            yield return Dig(Matter.Iron,Shipment.Most,()=>box.Filled+Lumps(Matter.Iron));
            Snap("first-18-full-box");
            yield return PickBoxUp(box);
        }

        static IEnumerator SetBoxDown(Shipment box,FreightStage destination)
        {
            Require(box is { Own:true, Stage:FreightStage.Carried } && game.Manifest.CarriedBy(0)==box,"carrying the expected ore box");
            bool aboard=destination==FreightStage.Secured;
            for(int i=0;i<12 && box.Stage==FreightStage.Carried;i++)
            {
                yield return Aim(game.transform.position+Quaternion.Euler(0,(aboard?180:0)+i*30,0)*Vector3.forward*(aboard?1.4f:1.5f));
                yield return frames(4);
                if(game.CanPlaceBox(box)) yield return Tap(Key.E);
                yield return frames(4);
            }
            Note($"the box is {box.Stage}");
            Require(box.Stage==destination && game.Manifest.CarriedBy(0)==null,$"box {box.Slot} set down at {destination}, got {box.Stage}");
        }

        static IEnumerator PickBoxUp(Shipment box)
        {
            Require(box.Stage==FreightStage.Ground && box.Spot.Locate(game,out _),$"box {box.Slot} is on the ground");
            yield return Go("the box",()=>box.Spot.Locate(game,out var p)?p.position:game.transform.position,1.5f,false,30);
            game.Pack.Stow();
            for(int i=0;i<6 && box.Stage==FreightStage.Ground;i++)
            {
                Require(box.Spot.Locate(game,out var p),$"located box {box.Slot}");
                if(i>0)
                {
                    var offset=game.transform.position-p.position;
                    offset.y=0;
                    var side=Quaternion.Euler(0,i==1?0:i%2==0?65:-105,0)*offset.normalized;
                    var target=p.position+side*.85f;
                    yield return Go("a clear side of the box",()=>target,.3f,false,3,true);
                }
                yield return Aim(p.position+p.rotation*Vector3.up*.06f);
                yield return frames(5);
                if(!game.AimingAtFreight(box.Slot))
                {
                    Note($"box {box.Slot} at {p.position:F2}, eye {game.eyes.transform.position:F2}, prompt '{game.Prompt}'");
                    continue;
                }
                if(game.CanFillWithOre) { yield return ChooseOther(); yield return frames(10); }
                yield return Tap(Key.E);
                yield return frames(6);
            }
            Note($"box in hand {box.Stage==FreightStage.Carried}, {game.Load.Kg:F0} kg, {100*game.Load.Pace:F0}% pace");
            Require(game.Manifest.CarriedBy(0)==box && box.Stage==FreightStage.Carried,$"picked up box {box.Slot} at {game.transform.position:F1}");
        }

        // Up the steps and out of the hands into the ship.
        static IEnumerator Aboard()
        {
            var box=game.Manifest.CarriedBy(0);
            Require(box is { Own:true, Stage:FreightStage.Carried },"the full ore box is in hand");
            if(game.Hull.Slings is { } bay)
            {
                Require(game.SlingPoint(out var marker),"a free sling for the box");
                var side=new Vector3(bay.Side*(bay.Flank+1.75f),0,marker.z);
                yield return Go("the slings",()=>side,.48f);
                yield return Aim(marker);
                yield return frames(5);
                Require(game.AimingAtFreight(box.Slot),$"the sling is in reach, got {game.Prompt}");
                yield return Tap(Key.E);
                yield return Wait("a secure sling",()=>box.Stage==FreightStage.Slung && box.Haul>=1,10);
                Require(LoadSlings.Borne(box) && box.Haul>=1 && game.Manifest.CarriedBy(0)==null,"the same ore box is secured below the hull");
                yield return In();
            }
            else
            {
                yield return In();
                yield return SetBoxDown(box,FreightStage.Secured);
            }
            yield return Tap(Key.Tab);
            yield return frames(6);
            if(game.Pack.Beside==game.Stores) yield return Shift(Stuff.IsOre);
            Snap("first-19-stores");
            yield return Tap(Key.Tab);
            Note($"stores {Holds(game.Stores)}, load {game.Mass.LoadKg:F0} of {game.Mass.RatedKg:F0} kg");
        }
    }
}
#endif
