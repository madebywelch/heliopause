using System;
using System.Collections;
using UnityEngine;

namespace Heliopause
{
    public static partial class LookViews
    {
        [LookView("quest-coast")]
        static IEnumerator OrbitQuest(Vector3 spot,Vector3 light)
        {
            var hud=game.GetComponent<Instruments>();
            hud.enabled=true;
            game.enabled=true;
            game.Settings.hud=game.Settings.markers=true;
            typeof(Instruments).GetProperty("ShowFps").SetValue(hud,false);
            Helmet(false);
            // Give the look flight a private solo checkpoint, including the ship and workshop.
            var profile=System.IO.Path.Combine(Application.temporaryCachePath,Guid.NewGuid().ToString("N"));
            System.IO.Directory.CreateDirectory(profile);
            Environment.SetEnvironmentVariable("HELIOPAUSE_SAVE_ROOT",profile);
            var store=typeof(Journey).GetField("store",Static);
            store.SetValue(null,null);
            Set(game,"TestFlight",false);
            var seed=(uint)Get(game,"siteSeed");
            Journey.Start(game,seed,true);
            var old=new JourneyRecord { HasQuestHistory=true,PersonalQuests=1<<(int)Quest.Lamp,
                WorkshopQuests=1<<(int)Quest.Seat };
            game.BeginQuests(old);
            Expect((bool)Call(hud,"Offered",Quest.Orbit) && game.QuestDone(Quest.Seat),"lamp opens orbit and old table survives");
            game.QuestPin=Quest.Orbit;
            game.QuestsHidden=false;
            game.IsolateDrive();
            Call(game,"SetStation",Expedition.Station.Walking);
            var door=game.steps.HatchBounds;
            Place(game.Hull.Side.Sill+game.Hull.Side.Out*5,270);
            game.Feet.Reset();

            IEnumerator Card(string name,int row,string line=null)
            {
                foreach(int h in new[]{720,1080})
                {
                    Resize(h*16/9,h);
                    yield return Frames(12);
                    var plan=game.QuestText((int)Quest.Orbit);
                    // DrawQuestPin caches the line for 0.2 seconds, longer than 12 fast frames.
                    if(row>=0)
                    {
                        string Displayed() => ((QuestPlan)Get(hud,"visorPlan")).Current;
                        float deadline=Time.unscaledTime+1;
                        while(Displayed()!=plan.Current && Time.unscaledTime<deadline)
                            yield return Frames(1);
                        Expect(Displayed()==plan.Current,$"{name} visor {h} showed {Displayed()}, expected {plan.Current}");
                    }
                    Debug.Log($"LOOK coast {name} {h} {plan.Current} done {game.QuestDone(Quest.Orbit)}");
                    Expect(row<0?game.QuestDone(Quest.Orbit):plan.Current==plan.Steps[row] &&
                        !plan.Checked(row) && (line==null || plan.Current==KeyMap.Told+line),name+" card "+h);
                    Save($"coast-{name}-{h}");
                }
            }

            yield return Frames(90);
            yield return Card("01-board",0);
            Call(game,"RequestHatch",true);
            yield return Frames(50);
            Stand(new Vector3(door.min.x-1.85f,.05f,door.center.z),90,8);
            game.Feet.Reset();
            yield return Frames(20);
            yield return Card("02-door",1,"Close the side door.");
            Call(game,"RequestHatch",false);
            yield return Frames(55);
            Stand(game.Hull.Deck.Spawn,0,5);
            game.Feet.Reset();
            yield return Card("03-helm",2);
            // Freeze simulation while presenting the visitor's view in another Swift.
            game.enabled=false;
            Set(game.Crew,"Me",new CrewPilot { Peer=1,Aboard=0,Leader=0,Dock=0 });
            try { yield return Card("03-visitor",0,"Return to your ship."); }
            finally { Set(game.Crew,"Me",null); game.enabled=true; }
            Call(game,"SetStation",Expedition.Station.Helm);
            yield return Frames(45);
            yield return Card("04-start",3);
            game.HelmAction("Engine");
            yield return Frames(90);
            yield return Card("05-climb",4);
            var sun=Sunlight(0);
            Orbit Park() => new Orbit(Math.Atan2(sun.z,sun.y)+.9,0,0);
            Fly(new Orbit(Math.Atan2(sun.z,sun.y)+.9,0,1));
            yield return Card("05-return",4,"Fly back to Vesper.");
            var high=Park();
            high.Thrust(Vector3.up*3900);
            Fly(high);
            game.StopTurn(Quaternion.Euler(0,25,0));
            yield return Card("06-brake",5,"Brake and hold.");
            var path=Park();
            path.Burn(-500);
            Fly(path);
            game.SetLimiter(Expedition.LimiterAt(1500));
            yield return Card("06-limit",5,"Raise the speed limit.");
            game.SetLimiter(1);
            yield return Card("07-horizon",5,"Follow Flight along the horizon.");
            Fly(Park());
            yield return Card("08-cut",6,"Switch off the engines.");
            Expect(!game.QuestDone(Quest.Orbit),"stable under power");
            game.HelmAction("Engine");
            yield return Frames(9);
            yield return Card("09-stop",6,"Wait for the engines to stop.");
            for(int i=0;i<200 && !game.QuestDone(Quest.Orbit);i++) yield return Frames(1);
            yield return Card("10-coast",-1);

            Expect(Journey.ParkForTest(game),"save orbit to disk");
            store.SetValue(null,null);
            game.BeginQuests(null);
            game.Home.Ledger.Workshop=0;
            Expect(!game.QuestDone(Quest.Orbit) && !game.QuestDone(Quest.Seat),"clear in-memory ticks");
            bool resumed=Journey.Resume(game);
            Debug.Log($"LOOK coast continue {resumed} seed {Journey.Seed} orbit {game.QuestDone(Quest.Orbit)} lamp {game.QuestDone(Quest.Lamp)} seat {game.QuestDone(Quest.Seat)} pin {game.QuestPin}");
            Expect(resumed && Journey.Seed==seed && game.InOrbit && game.QuestDone(Quest.Orbit) &&
                game.QuestDone(Quest.Lamp) && game.QuestDone(Quest.Seat) && game.QuestPin==Quest.Orbit,"continued personal orbit");

            // Evaluate the two paths before a physics step can shift either low point.
            game.BeginQuests(old);
            var guest=new CrewPilot { Peer=1,Aboard=1,Leader=1,Dock=1 };
            Set(game.Crew,"Me",guest);
            try
            {
                foreach(int offset in new[]{-1,1})
                {
                    path=Park();
                    double r=OceanWorld.Radius+path.Altitude, low=OceanWorld.Radius+Squall.TopFor(0)+offset;
                    path.Burn(Math.Sqrt(2*BinarySystem.Mu(0)*low/(r*(r+low)))-path.Speed);
                    Fly(path);
                    Call(game,"AnnounceQuests");
                    Debug.Log($"LOOK coast guest air {Squall.TopFor(0)} low {path.Apsides().low:F3} speed {path.Speed:F5} target {path.AirClearSpeed:F5} tick {game.QuestDone(Quest.Orbit)}");
                    Expect(game.QuestDone(Quest.Orbit)==(offset>0) && (path.Speed>path.AirClearSpeed)==(offset>0),"guest low point "+offset);
                }
            }
            finally { Set(game.Crew,"Me",null); }
        }
    }
}
