using System.Linq;
using UnityEngine;

namespace Heliopause
{
    public static partial class HomeChecks
    {
        static void Nursery()
        {
            var elapsed=System.Diagnostics.Stopwatch.StartNew();
            var hill=new Hill { Level=19 };
            var ledger=Built(hill,out var site,4,2);
            Quiet(Do(ledger,hill,site,HomeKind.Door,K(0,0,2,HomeShape.South))==HomeRefusal.None &&
                Do(ledger,hill,site,HomeKind.Window,K(4,1,2,HomeShape.West))==HomeRefusal.None,"nursery door and glass");
            void Place(HomeKind kind,float x,float y,float z,bool wall=false)
            {
                var no=Fit(ledger,hill,site,kind,new Vector3(x,y,z),wall?180:0,wall?HomeMount.Wall:HomeMount.Floor);
                Quiet(no==HomeRefusal.None,$"nursery {kind} at {x},{y},{z}: {no}");
            }
            Place(HomeKind.SandBed,6,0,3);
            Place(HomeKind.SandBed,9,0,3);
            Place(HomeKind.Heater,6.5f,1.95f,4.45f,true);
            Place(HomeKind.Thermometer,5.6f,1.95f,4.45f,true);
            Place(HomeKind.AirUnit,9.8f,0,-1.1f);
            Place(HomeKind.Battery,8.5f,0,-1.1f);
            Place(HomeKind.Locker,3,0,3);
            for(int x=0;x<4;x++) for(int z=0;z<2;z++) Place(HomeKind.Solar,3*x,3,3*z);

            var heater=site.Fittings.Values.Single(f=>f.Kind==HomeKind.Heater);
            var gauge=site.Fittings.Values.Single(f=>f.Kind==HomeKind.Thermometer);
            void Set(ushort id,byte state,int grams=0)
            {
                var no=ledger.Commit(new HomeEdit { Action=HomeAction.SetState, Site=site.Id, Revision=site.Revision,
                    Fitting=id, State=state, Kind=grams>0?HomeKind.SandBed:HomeKind.None, Amount=grams },hill,out _);
                Quiet(no==HomeRefusal.None,$"nursery setting {id}: {no}");
            }
            Set(heater.Id,27);
            Quiet(site.Facing(gauge)?.Target==27,"thermometer faces another room");
            var locker=site.Lockers.Values.Single();
            locker.Put(Inventory.Tool.PaneSkin,2*KeeperSupply.Ration,-1);
            foreach(var id in site.Beds.Keys.ToArray()) Set(id,0,KeeperSupply.Ration);
            var spot=HomePower.Spot(site);

            var owner=new GameObject("Keeper");
            owner.SetActive(false);
            try
            {
                var game=owner.AddComponent<Expedition>();
                var pans=site.Beds.Keys.OrderBy(id=>id).ToArray();
                var pair=new FounderBed {id="389aa664693d4e478af82e046ad6e447",visits=2,departing=true,sealedBed=true};
                var cargo=new FounderCargo {town=3196677835,bed=pair,site=site.Id,fitting=pans[0]};
                game.FounderCases.Add(pair.id,cargo);
                Quiet(game.ChangeSleep(site,ref cargo)!=null && !cargo.Awake,"keep the unprepared pair sealed");
                // Vesper at the equator, from an empty battery through the first rain.
                float runoff=0;
                int t=0;
                for(;t<3600;t+=30)
                {
                    site.Clock(t,t);
                    var sky=new HomeSky(spot,t,t);
                    var load=HomeField.Loads(site,true);
                    load.Outside=HomePower.Outside(site,t);
                    HomeField.Produce(ledger,site,sky,load,30,0,30,ref runoff);
                    site.Air.Step(30,HomeAir.Standard,System.Array.Empty<HomeAir.Door>(),site.Power.Share);
                    FloraStarterTray.Step(site,30);
                    if(game.InspectFounders(site,cargo,out _).Issue==null) break;
                }
                var issue=game.ChangeSleep(site,ref cargo,pans[1]);
                Quiet(issue==null && cargo.Awake,"wake on the adjoining pan: "+issue);
                Quiet(ledger.FeedStarter(site,ref cargo) && !ledger.FeedStarter(site,ref cargo),"one ration only");
                ledger.FeedYoung(site,ref cargo);
                // Advance one productive ration, without waiting an hour in the editor.
                var reading=game.InspectFounders(site,cargo,out _);
                cargo.Attend(true,1,reading.Pair);
                cargo.growing=reading.Issue==null;
                cargo.Tend(3600);
                game.FounderCases[pair.id]=cargo;
                var save=new JourneyRecord {FounderCases=game.SaveCases(),Homes=HomeRecord.Capture(ledger,0)};
                var back=JsonUtility.FromJson<JourneyRecord>(JsonUtility.ToJson(save));
                HomeRecord.Restore(back.Homes,ledger,0,hill);
                game.RestoreCases(back.FounderCases);
                var family=game.FounderCases[pair.id];
                var restored=ledger.Sites.Single();
                Debug.Log($"HOME nursery ready after {t+30}s, restored {restored.Facing(gauge).Celsius:F1} C, {restored.Power.Stored:F2} kWh, check {elapsed.ElapsedMilliseconds} ms");
                Check(family.Valid && family.Awake && family.Hatched && !family.Grown && family.Bread && game.FoundersAt(site.Id,pans[1])==pair.id &&
                    KeeperSupply.Skins(restored.Fittings[pans[0]])==0 &&
                    KeeperSupply.Skins(restored.Fittings[pans[1]])==KeeperSupply.Ration/2,"a fed Cellarer pair and one young come back with their own sand and unused skins");
            }
            finally { UnityEngine.Object.DestroyImmediate(owner); }
        }
    }
}
