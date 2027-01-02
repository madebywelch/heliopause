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
            game.Equip(true);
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

            IEnumerator Card(string name,int row)
            {
                foreach(int h in new[]{720,1080})
                {
                    Resize(h*16/9,h);
                    yield return Frames(12);
                    var plan=game.QuestText((int)Quest.Orbit);
                    Debug.Log($"LOOK coast {name} {h} {plan.Current} done {game.QuestDone(Quest.Orbit)}");
                    Expect(row<0?game.QuestDone(Quest.Orbit):plan.Current==plan.Steps[row] && !plan.Checked(row),name+" card");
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
            yield return Card("02-door",1);
            Call(game,"RequestHatch",false);
            yield return Frames(55);
            Stand(game.Hull.Deck.Spawn,0,5);
            game.Feet.Reset();
            yield return Card("03-helm",2);
            Call(game,"SetStation",Expedition.Station.Helm);
            yield return Frames(45);
            yield return Card("04-start",3);
            game.HelmAction("Engine");
            yield return Frames(90);
            yield return Card("05-climb",4);
            var sun=Sunlight(0);
            Orbit Park() => new Orbit(Math.Atan2(sun.z,sun.y)+.9,0,0);
            var high=Park();
            high.Thrust(Vector3.up*3900);
            Fly(high);
            game.StopTurn(Quaternion.Euler(0,25,0));
            yield return Card("06-brake",5);
            var path=Park();
            path.Burn(-500);
            Fly(path);
            yield return Card("07-horizon",5);
            Fly(Park());
            yield return Card("08-cut",6);
            Expect(!game.QuestDone(Quest.Orbit),"stable under power");
            game.HelmAction("Engine");
            yield return Frames(9);
            yield return Card("09-stop",6);
            for(int i=0;i<200 && !game.QuestDone(Quest.Orbit);i++) yield return Frames(1);
            yield return Card("10-coast",-1);

            var record=new JourneyRecord();
            game.CaptureQuests(record);
            game.BeginQuests(JsonUtility.FromJson<JourneyRecord>(JsonUtility.ToJson(record)));
            Expect(game.QuestDone(Quest.Orbit) && game.QuestDone(Quest.Seat) && game.QuestPin==Quest.Orbit,"continued personal orbit");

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
