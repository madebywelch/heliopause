#if UNITY_EDITOR
using System;
using System.Collections;
using System.Collections.Generic;
using System.Linq;
using UnityEngine;
using UnityEngine.InputSystem;
using Tool=Heliopause.Inventory.Tool;

namespace Heliopause
{
    public readonly partial struct LandingSite
    {
        internal static IEnumerable<(int place,string name,int east,int north,int offsetEast,int offsetNorth)> TrialMarks()
        {
            var starts=Starts;
            for(int i=0;i<starts.Length;i++)
                foreach(var (name,x,z) in starts[i].Marks)
                    yield return (i,name,starts[i].East,starts[i].North,x,z);
        }

        internal static void TryStart(int east,int north,Action land)
        {
            var starts=Starts;
            var saved=starts[0];
            starts[0]=new Start(east,north,default,default,default);
            try { land(); }
            finally { starts[0]=saved; }
        }
    }

    // The first hour of a new journey, with real keys where a hand would press them.
    // HELIOPAUSE_LOOK_VIEWS=power-journey, HELIOPAUSE_SITE_SEED=987735 and a HELIOPAUSE_SAVE_ROOT.
    public static partial class HomeViews
    {
        // Where a journey could begin, seen from the ship. HELIOPAUSE_LOOK_VIEWS=power-journey-places.
        static readonly (int east,int north)[] legacyPlaces={ (-11392,50992), (3636,-39132), (-24152,-52632), (5796,-23432), (31260,53320), (-17068,38816), (-11688,51032), (27364,-28056), (15824,18600), (59028,-5204) };
        static IEnumerator Places()
        {
            const System.Reflection.BindingFlags any=System.Reflection.BindingFlags.NonPublic|System.Reflection.BindingFlags.Static|System.Reflection.BindingFlags.Instance;
            var move=typeof(Expedition).GetMethod("MoveSite",any);
            var tries=legacyPlaces.Union(LandingSite.TrialMarks().Select(mark=>(mark.east,mark.north))).ToArray();
            bool captured=false;
            for(int n=0;n<tries.Length;n++)
            {
                Clear();
                LandingSite.TryStart(tries[n].east,tries[n].north,()=>move.Invoke(game,new object[]{LandingSite.First}));
                var here=LandingSite.Current;
                bool fit=Math.Abs(here.East-tries[n].east)<1 && Math.Abs(here.North-tries[n].north)<1;
                Tell($"place {n}: {tries[n]} {(fit?"is fit":"is not fit")}");
                if(!fit) continue;
                game.weather.DebugPanel.Set(game,WeatherPreset.Clear);
                place(new Vector3(9,0,9),0);
                yield return Settle(260);
                place(new Vector3(9,0,9),0);
                yield return frames(20);
                var near=new List<Lode>();
                Strata.Near(0,here.East,here.North,300,near);
                var at=Reef(near,here,null,out float far,out var ore);
                Tell($"place {n}: {ore} {far:F0} m away at {at:F0}");
                yield return Aim(at+Vector3.up*.5f);
                yield return hold($"journey-place-{n}-out");
                yield return shot($"journey-place-{n}-in",KestrelHelm.Seat+KestrelHelm.Eye,at+Vector3.up*.5f,52);
                captured=true;
            }
            Require(captured,"at least one fit landing seen from outside and the helm");
        }

        // Where a body stands out of the ground nearest to the ship, ahead of it.
        static Vector3 Reef(List<Lode> near,LandingSite here,Matter? want,out float far,out Matter ore) =>
            Reef(near,here.East,here.North,want,out far,out ore);

        static Vector3 Reef(List<Lode> near,double east,double north,Matter? want,out float far,out Matter ore)
        {
            Vector3 found=default;
            (far,ore)=(float.PositiveInfinity,Matter.Air);
            for(int x=-80;x<=80;x+=2) for(int z=14;z<=160;z+=2)
            {
                float d=new Vector2(x,z).magnitude;
                if(d>=far) continue;
                double e=east+x,n=north+z;
                float y=OceanWorld.IntactHeight(0,e,n,0);
                foreach(var l in near)
                {
                    if(l.show<=0 || want!=null && l.ore!=want || l.ore is not (Matter.Quartz or Matter.Iron or Matter.Copper) || !l.Holds(new Unity.Mathematics.float3((float)(e-l.x),y-.25f-l.y,(float)(n-l.z)),.25f)) continue;
                    (far,ore,found)=(d,l.ore,Quaternion.Inverse(game.Rotation)*new Vector3(x,y-(float)game.Local.Position.y,z));
                }
            }
            return found;
        }

        // From the menu into the cabin, back to the menu and on, as a player goes. power-journey-menu.
        static IEnumerator Menu()
        {
            const System.Reflection.BindingFlags any=System.Reflection.BindingFlags.NonPublic|System.Reflection.BindingFlags.Instance;
            var hud=game.GetComponent<Instruments>();
            Clear();
            typeof(Expedition).GetMethod("MoveSite",any).Invoke(game,new object[]{5u});
            game.OpenTitle();
            for(int i=0;i<200;i++) yield return frames(1);
            yield return hold("journey-menu");
            yield return Tap(Key.Enter);
            Require(game.Boarding,"the menu lets go");
            for(int i=0;i<9000 && game.Boarding && game.Way?.Fault==null;i++) yield return frames(1);
            Require(!game.Boarding && !game.AtTitle,"the pilot stands in the ship, "+game.Waiting);
            var here=LandingSite.Current;
            Tell($"arrived at {here.East:F0},{here.North:F0}, poor {game.Poor}, {Holds(game.Pack.Store)}, stock {Ledger.Stock(0)}, says '{game.Message}', sun {game.Sun.Direction.y:F2}");
            Require(game.Poor && game.Hull==Fleet.Starter && Ledger.Stock(0)==180 && game.Pack.Store.Slots.Count(t=>!t.Empty)==4,
                "a new pilot has the starter ship, four items and 180 kg of stock");
            Require(game.Stores.Slots.All(slot=>slot.Empty),"a new journey starts with empty ship stores");
            yield return hold("journey-arrival");
            for(int i=0;i<300;i++) yield return frames(1);
            game.OpenTitle();
            for(int i=0;i<200;i++) yield return frames(1);
            yield return hold("journey-menu-saved");
            typeof(Instruments).GetMethod("RequestNew",any).Invoke(hud,new object[]{true});
            yield return hold("journey-menu-confirm");
            Require(Journey.Available,"it is saved");
            Tell($"summary '{Journey.Summary}'");
            string root=Environment.GetEnvironmentVariable("HELIOPAUSE_SAVE_ROOT");
            Journey.Save(game);
            game.BeginSession();
            Require(!game.Poor,"a free flight is not poor");
            Journey.Start(game,5);
            Require(!game.Poor && Ledger.Stock(0)==HomeLedger.Issued && game.Pack.Store.Slots.Count(t=>!t.Empty)>4,
                "free flight restores the full kit and building stock");
            for(int i=1;i<Stuff.Kinds;i++)
            {
                var item=Stuff.Item((Substance)i);
                Require(game.Stores.Holds(item)==50,$"free flight starts with 50 bars of {item}");
            }
            Require(System.IO.Directory.GetFiles(root,"Journey before *.sav").Length>0,"the old flight was backed up");
            Tell($"free flight: poor {game.Poor}, {Holds(game.Pack.Store)}, stock {Ledger.Stock(0)}, files {string.Join(", ",System.IO.Directory.GetFiles(root).Select(System.IO.Path.GetFileName))}");
        }

        static IEnumerator JourneyBuilder()
        {
            if(game.Pack.Held==Tool.Builder) yield break;
            yield return Tap(Key.Digit2);
            Require(game.Pack.Held==Tool.Builder,"key 2 draws the Builder");
        }

        static IEnumerator JourneyDig()
        {
            if(game.Pack.Held==Tool.Grip && game.Pack.Mode==GripMode.Dig) yield break;
            yield return Down(Key.Backquote);
            Require(game.Hands.ToolRing,"the multi-tool ring opens");
            Pointer(false,90*Vector2.up);
            yield return frames(1);
            Pointer(false);
            press(Array.Empty<Key>());
            yield return frames(4);
            Require(game.Pack.Held==Tool.Grip && game.Pack.Mode==GripMode.Dig,"multi-tool in Dig");
        }

        static IEnumerator Settler()
        {
            Page(true);
            if(only=="power-journey-menu") { yield return Menu(); yield break; }
            if(only=="power-journey-places") { yield return Places(); yield break; }
            Clear();
            var here=LandingSite.Current;
            Tell($"place {here.East:F0},{here.North:F0} seed {LandingSite.First}, sun {game.Sun.Direction.y:F2} up, wind {game.weather.Airflow.Wind.magnitude:F1} m/s");
            Journey.Start(game,LandingSite.First,true);
            Tell($"poor {game.Poor}, pack {Holds(game.Pack.Store)}, stock {Ledger.Stock(0)}, stores {Holds(game.Stores)}, message '{game.Message}'");
            var near=new List<Lode>();
            Strata.Near(0,here.East,here.North,1500,near);
            var spots=new Dictionary<Matter,Vector3>();
            foreach(var l in near)
            {
                if(l.show<=0 || spots.ContainsKey(l.ore)) continue;
                spots[l.ore]=new Vector3((float)(l.x-here.East),0,(float)(l.z-here.North));
                Tell($"nearest middle of {l.ore}: {spots[l.ore].x:F0},{spots[l.ore].z:F0}, {l.half*2:F1} m wide, {l.reach*2:F0} long");
            }
            // The marks on the map stand where the ore is.
            for(int i=0;i<game.Map.SurfacePinCount(0);i++)
            {
                game.Map.TrySurfacePin(0,i,out double lat,out double lon);
                double e=lat*OceanWorld.Radius,n=lon*OceanWorld.Radius;
                float least=float.PositiveInfinity;
                string mark=game.Map.Place(0,i).Name;
                Require(mark==Expedition.Unknown,"the next ore is unnamed before discovery");
                var showing=LandingSite.Showings(here).OrderBy(s=>Math.Abs(s.latitude-lat)+Math.Abs(s.longitude-lon)).First();
                Require((Math.Abs(showing.latitude-lat)+Math.Abs(showing.longitude-lon))*OceanWorld.Radius<1,"the ore mark is in place");
                var ore=Enum.Parse<Matter>(showing.name);
                for(int x=-24;x<=24;x+=1) for(int z=-24;z<=24;z+=1)
                {
                    float y=OceanWorld.IntactHeight(0,e+x,n+z,0), d=new Vector2(x,z).magnitude;
                    if(d<least && near.Any(l=>l.ore==ore && l.show>0 && l.Holds(new Unity.Mathematics.float3((float)(e+x-l.x),y-.25f-l.y,(float)(n+z-l.z)),.25f))) least=d;
                }
                Tell($"mark {ore} at {e-here.East:F0},{n-here.North:F0}: ore {least:F0} m from it");
                yield return shot($"journey-mark-{ore}".ToLowerInvariant(),Quaternion.Inverse(game.Rotation)*new Vector3((float)(e-here.East),0,(float)(n-here.North))+new Vector3(-14,OceanWorld.IntactHeight(0,e-14,n-14,0)-(float)game.Local.Position.y+6,-14),
                    Quaternion.Inverse(game.Rotation)*new Vector3((float)(e-here.East),OceanWorld.IntactHeight(0,e,n,0)-(float)game.Local.Position.y,(float)(n-here.North)),60);
            }
            // The reef in front of the ship: where rock of that kind lies at the surface nearest to the bow.
            var reef=Reef(near,here,null,out float best,out var lead);
            Tell($"{lead} comes out {best:F0} m away at {reef:F0}");
            yield return shot("journey-from-helm",KestrelHelm.Seat+KestrelHelm.Eye,reef+Vector3.up*.5f,52);
            place(new Vector3(9,0,9),0);
            yield return Settle(60);
            yield return Aim(reef+Vector3.up*.4f);
            yield return hold("journey-from-the-ship");
            // Out to it, and the first lumps.
            var way=new Vector3(reef.x,0,reef.z).normalized;
            place(reef-way*3.2f,0);
            yield return Settle(60);
            yield return Aim(reef+Vector3.up*.2f);
            yield return hold("journey-reef");
            yield return Tap(Key.Digit1);
            Require(game.Pack.Held==Tool.Grip && game.Pack.Mode==GripMode.Dig,"key 1 draws the multi-tool in Dig");
            yield return Push();
            int took=0;
            for(int i=0;i<900 && game.Pack.Store.Holds(Stuff.Item(lead))<8;i++,took++)
            {
                yield return frames(1);
                if(i%60==59) yield return Aim(reef+Vector3.Cross(Vector3.up,way)*(((i/60)%5-2)*.5f)+Vector3.down*(.15f*(i/120)));
                if(i%60==0 && game.Message.Contains("You can now")) Tell($"says '{game.Message}'");
            }
            yield return Drop();
            Tell($"{game.Pack.Store.Holds(Stuff.Item(lead))} lumps of {lead} after {took/30f:F0} s, says '{game.Message}'");
            yield return hold("journey-first-ore");
            Tell($"first in the pack: {Holds(game.Pack.Store)}, knows {string.Join(", ",game.Goods.Held)}");
            if(only=="power-journey-short")
            {
                yield return Tap(Key.M);
                yield return frames(60);
                yield return hold("journey-map");
                yield break;
            }
            // The crate, beside the ship on the side of its port.
            var anchor=Find(1,1,1.2f,0,0,14,26);
            var draft=new HomeSite { Anchor=anchor };
            var middle=World(draft,Vector3.zero);
            place(middle+new Vector3(0,0,-5.5f),0);
            yield return Settle(30);
            yield return JourneyBuilder();
            yield return Down(Key.Q);
            yield return frames(20);
            Tell($"wheel before the shelter: '{game.Build.Wheel.Line}', wants {game.Build.Wheel.Wanted}");
            yield return hold("journey-wheel-none");
            press(Array.Empty<Key>());
            yield return frames(3);
            yield return Tap(Key.Digit3);
            Require(game.Pack.Held==Tool.Kit,"key 3 draws the building crate");
            yield return Aim(middle);
            yield return frames(12);
            Tell($"crate: aimed {game.Build.Aimed} {game.Build.Why} '{game.Build.Card}' '{game.Build.Note}' '{game.Build.Keys}'");
            yield return Click();
            yield return Settle(330);
            Require(Ledger.Sites.Count==1,"one crate, one shelter");
            var site=Ledger.Sites[0];
            Stand(World(site,new Vector3(.8f,.05f,-.7f)));
            yield return Settle(20);
            yield return JourneyBuilder();
            yield return Down(Key.Q);
            yield return frames(20);
            Tell($"wheel in the shelter: '{game.Build.Wheel.Line}', wants {game.Build.Wheel.Wanted}, page {game.Build.Wheel.Page}");
            yield return hold("journey-wheel-furnace");
            press(Array.Empty<Key>());
            yield return frames(3);
            yield return Take(HomeKind.Furnace);
            foreach(var at in new[]{new Vector3(-.75f,.02f,.75f),new Vector3(-.6f,.02f,.6f),new Vector3(0,.02f,.8f),new Vector3(-.8f,.02f,0)})
            {
                yield return Aim(World(site,at));
                yield return frames(6);
                Tell($"furnace at {at:F2}: ready {game.Build.Ready} {game.Build.Why} '{game.Build.Card}' '{game.Build.Note}'");
                if(game.Build.Ready) break;
            }
            yield return Click();
            yield return Settle(60);
            Require(site.Has(HomeKind.Furnace),"the furnace stands in the shelter");
            Tell($"stock left {Ledger.Stock(0)} kg");
            yield return Down(Key.Q);
            yield return frames(20);
            Tell($"wheel after the furnace: '{game.Build.Wheel.Line}', wants {game.Build.Wheel.Wanted}");
            yield return hold("journey-wheel-post");
            press(Array.Empty<Key>());
            yield return frames(3);
            game.Pack.Stow();
            var oven=site.Fittings.Values.First(f=>f.Kind==HomeKind.Furnace);
            var store=site.Lockers[oven.Id];
            void Feed(Matter ore,int n) { for(int i=0;i<n;i++) store.Add(Stuff.Lump(ore,.25f)); }
            // What the gear of the ladder asks for: 59 steel, 11 wire, 22 carbon, 1 glass, out of poor surface ore.
            Feed(Matter.Quartz,1); Feed(Matter.Copper,11);
            for(int i=0;i<600 && !game.Message.Contains("Almost no power");i++) yield return frames(1);
            Tell($"at the furnace: '{game.Message}', heat {site.Power.Now.Heat:F2} kW");
            yield return Aim(World(site,oven.Position+Vector3.up*.7f));
            yield return frames(10);
            Require(game.Message.Contains("Almost no power"),"a hungry furnace points to the ship cable");
            yield return hold("journey-no-power");
            Tell($"prompt '{game.Prompt}'");
            var port=game.Home.Into(site,game.Hull.Port.Contact);
            var post=new Vector3(port.x,0,port.z).normalized*Mathf.Min(5,new Vector2(port.x,port.z).magnitude*.5f);
            Require(Stand(site,HomeKind.PowerPost,post,Mathf.Round(Mathf.Atan2(port.x-post.x,port.z-post.z)*Mathf.Rad2Deg/15)*15,out var id,6),"the post finds ground");
            Tell($"stock left {Ledger.Stock(0)} kg");
            var column=site.Fittings[id];
            yield return Settle(60);
            place(World(site,column.Position+column.Rotation*new Vector3(0,0,1.7f)),0);
            yield return Settle(20);
            yield return Aim(World(site,column.Position+new Vector3(0,.6f,0)));
            yield return frames(20);
            Tell($"post: prompt '{game.Prompt}', says '{game.Message}'");
            yield return hold("journey-plug");
            yield return Tap(Key.E);
            yield return frames(10);
            yield return hold("journey-plug-hand");
            place(game.Hull.Port.Contact+game.Hull.Port.Facing*Vector3.forward*1.5f,0);
            yield return Settle(20);
            yield return Aim(game.Hull.Port.Seat);
            Tell($"port: prompt '{game.Prompt}'");
            yield return Tap(Key.E);
            yield return frames(10);
            Require(site.Cable.Plugged,"the ship feeds the home");
            yield return hold("journey-plugged");
            Stand(World(site,oven.Position+oven.Rotation*new Vector3(.2f,.05f,1.5f)));
            yield return Settle(30);
            yield return Aim(World(site,oven.Position+Vector3.up*.7f));
            for(int i=0;i<900 && store.Slots.Skip(Furnace.Half).All(s=>s.Item!=Tool.Wire);i++) yield return frames(1);
            Feed(Matter.Graphite,24); Feed(Matter.Iron,42);
            int run=0, shots=0;
            for(;run<30*60*20 && Furnaces.Of(site,oven.Id).Busy(store,true);run++)
            {
                yield return frames(1);
                if(run==60) Tell($"full heat: {site.Power.Now.Heat:F1} kW from the ship {site.Power.Now.Ship:F1}, prompt '{game.Prompt}'");
                if(only=="power-journey-cable" && run==90)
                {
                    Require(site.Power.Now.Heat>19.9 && site.Power.Now.Heat<=20.001 && site.Power.Now.Ship>0,"the ship supplies the full 20 kW to the furnace");
                    yield break;
                }
                if(shots<5 && run==300+140*shots) yield return hold($"journey-fire-{++shots}");
                if(run==1000)
                {
                    yield return Tap(Key.E);
                    yield return frames(10);
                    yield return hold("journey-furnace-page");
                    yield return Tap(Key.Tab);
                }
            }
            Require(only!="power-journey-cable","the powered furnace ran");
            Tell($"melted for {run/30f/60:F1} minutes at full heat: {Holds(store)}");
            // The same fire on one sun panel.
            Ledger.Commit(new HomeEdit { Action=HomeAction.Cable, Site=site.Id, Revision=site.Revision, Amount=(int)CableAsk.Lever, State=(byte)HomeLever.Off, FoundState=(byte)site.Cable.Lever },Free,out _);
            Ledger.Provision(0,300);
            Stand(site,HomeKind.Solar,new Vector3(-6,0,-1.5f),0,out _);
            Feed(Matter.Copper,6);
            yield return Settle(600);
            yield return Aim(World(site,oven.Position+Vector3.up*.7f));
            Tell($"one panel: heat {site.Power.Now.Heat:F2} kW, '{HomeField.Fire(site,oven.Id)}', says '{game.Message}'");
            yield return hold("journey-fire-sun");
            // The printer, with too little in hand first.
            foreach(var (s,n) in new[]{(Substance.Glass,1),(Substance.Wire,2),(Substance.Carbon,2)}) for(int i=0;i<n;i++) game.Pack.Store.Add(Stuff.Item(s),Inventory.BeltSize);
            Require(MakerPlaces.Of(game.Hull,out var pose),"the ship has a printer");
            var front=pose.position+pose.forward*1.15f;
            Stand(new Vector3(front.x,.06f,front.z));
            yield return frames(40);
            yield return Aim(pose.position+pose.up*.33f+pose.forward*.2f);
            yield return frames(10);
            yield return Tap(Key.E);
            yield return frames(10);
            yield return hold("journey-printer-missing");
            for(int i=0;i<8;i++) game.Pack.Store.Add(Stuff.Item(Substance.Steel),Inventory.BeltSize);
            yield return frames(10);
            yield return hold("journey-printer-next");
            Require(game.Goods.Begin(Heliopause.Print.Row(Tool.Lamp)-1),"the lamp prints");
            int ticks=0;
            for(;ticks<900 && !game.Goods.Own.Finished;ticks++) yield return frames(1);
            Tell($"a lamp of three bars in {ticks/30f:F0} s");
            yield return Tap(Key.Tab);
            // Four minutes without a hand, then a step.
            for(int i=0;i<30*200;i++) yield return frames(1);
            place(new Vector3(18,0,4),0);
            yield return Settle(90);
            var state=Journey.Portrait(game);
            var back=JsonUtility.FromJson<JourneyRecord>(JsonUtility.ToJson(state));
            game.RestoreJourney(back);
            yield return frames(10);
            Tell($"after a reload: poor {game.Poor}, {Holds(game.Pack.Store)}, stock {Ledger.Stock(0)}");
            game.CrashKilled();
            yield return frames(5);
            string root=Environment.GetEnvironmentVariable("HELIOPAUSE_SAVE_ROOT"), text=root==null?"":System.IO.Path.Combine(root,"Journey times.txt");
            Require(System.IO.File.Exists(text),"the times are written");
            foreach(var line in System.IO.File.ReadAllLines(text)) Debug.Log("LOOK times "+line);
        }
    }
}
#endif
