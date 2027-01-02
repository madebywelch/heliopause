using System;
using System.Collections;
using UnityEngine;

namespace Heliopause
{
    public static partial class LookViews
    {
        [LookView("quest-cards")]
        static IEnumerator QuestCards(Vector3 spot,Vector3 light)
        {
            var hud=game.GetComponent<Instruments>();
            hud.enabled=true;
            game.Settings.hud=true;
            typeof(Instruments).GetProperty("ShowFps").SetValue(hud,false);
            Helmet(false);
            var site=HomeViews.Cabin(game);
            game.BeginQuests(null);
            game.Equip(true);
            var door=game.steps.HatchBounds;
            Stand(new Vector3(door.min.x-1.85f,.05f,door.center.z),90,8);
            game.Feet.Reset();
            yield return Frames(100);
            Call(game,"RequestHatch",true);
            yield return Frames(180);
            // Replay the four reported instructions through the pinned card renderer.
            string[] lines={KeyMap.Cap("E")+"   Pick up the power cable.",KeyMap.Cap("W")+"   Walk out through the side door.",
                "Print the Hand lamp aboard Swift.",Heliopause.Hands.LeftClick+"   Place the furnace on the floor."};
            foreach(int h in new[]{720,1080})
            {
                Resize(h*16/9,h);
                Stand(new Vector3(door.min.x-1.85f,.05f,door.center.z),90,8);
                game.Feet.Reset();
                yield return Frames(30);
                for(int i=0;i<4;i++)
                {
                    if(i==3)
                    {
                        game.Home.Locate(site,out var at,out var turn);
                        Stand(at+turn*new Vector3(4.7f,.05f,1.95f),turn.eulerAngles.y-65,29);
                        game.Feet.Reset();
                    }
                    game.QuestPin=i==3?Quest.Furnace:Quest.Lamp;
                    yield return Frames(25);
                    var plan=new QuestPlan(false,i==3?"A furnace at home":"A light to carry","",null,
                        i<2?"You still need 1 glass and 1 wire.":"","","",(false,new QuestStep(lines[i])));
                    typeof(Instruments).GetField("visorPlan",Instance).SetValue(hud,plan);
                    typeof(Instruments).GetField("refreshQuest",Instance).SetValue(hud,float.PositiveInfinity);
                    yield return Frames(5);
                    Save($"quest-card-{h:D4}-{i+1}");
                }
            }
        }

        // A guest exists only while the frame is painted. The network and the game
        // tick never meet a crew without a link.
        [DefaultExecutionOrder(32000)]
        sealed class PaintedGuest : MonoBehaviour
        {
            internal CrewSession Crew;
            internal CrewPilot[] Roster;
            readonly CrewPilot host=new() { Name="Anna" },me=new() { Peer=1,Aboard=1,Leader=1,Dock=1,Name="Robin" };
            readonly WaitForEndOfFrame painted=new();

            void LateUpdate()
            {
                if(Roster!=null) Set(Roster[1],Roster);
                else Set(me,new[]{host,me});
                StartCoroutine(Leave());
            }

            IEnumerator Leave()
            {
                yield return painted;
                Set(null,Array.Empty<CrewPilot>());
            }

            void Set(CrewPilot self,CrewPilot[] all)
            {
                typeof(CrewSession).GetProperty("Me").SetValue(Crew,self);
                typeof(CrewSession).GetProperty("Pilots").SetValue(Crew,all);
            }
        }

        [LookView("crew-search")]
        static IEnumerator CrewSearch(Vector3 spot,Vector3 light)
        {
            yield return Home();
            var hud=game.GetComponent<Instruments>();
            hud.enabled=true;
            typeof(Instruments).GetProperty("ShowFps").SetValue(hud,false);
            Place(game.Hull.Side.Sill+game.Hull.Side.Out*7,135);
            yield return Frames(75);
            var guest=game.gameObject.AddComponent<PaintedGuest>();
            guest.Crew=game.Crew;
            var pilots=guest.Roster=new CrewPilot[300];
            string[] friends={"Juniper","Robin","Ada","Finn","Kai","Jules"};
            for(int i=0;i<pilots.Length;i++)
            {
                string name=i<friends.Length?friends[i]:i switch
                {
                    210=>"Mira",253=>"Amir",299=>"Miranda",_=>"Pilot "+i
                };
                var pilot=pilots[i]=new CrewPilot { Peer=i,Leader=i,Aboard=i,Dock=i,Name=name,
                    Ship=game.Hull.Id,Heard=true,Frame=game.CaptureShip() };
                pilot.Frame.Latitude+=i*37/OceanWorld.Radius;
            }
            game.Crew.Address="192.168.1.24";
            typeof(CrewSession).GetProperty("MenuOpen").SetValue(game.Crew,true);
            foreach(int width in new[]{1920,2560})
            {
                Resize(width,1080);
                var pad=typeof(Hands).GetProperty("OnPad");
                pad.SetValue(game.Hands,false);
                yield return Frames(15);
                Call(hud,"FilterCrew","mir");
                yield return Frames(5);
                Save("crew-search-"+width);
                pad.SetValue(game.Hands,true);
                Call(hud,"OpenCrewKeys",(object)pilots);
                yield return Frames(5);
                Save("crew-search-pad-"+width);
                pad.SetValue(game.Hands,false);
            }
            game.Crew.CloseMenu();
            UnityEngine.Object.Destroy(guest);
            Resize(1920,1080);
        }

        // Joining after a friend made steel: before the own iron, and after it.
        [LookView("quest-crew")]
        static IEnumerator QuestCrew(Vector3 spot,Vector3 light)
        {
            void Expect(bool ok,string what) { if(!ok) throw new InvalidOperationException("LOOK quest crew: "+what); }
            var hud=game.GetComponent<Instruments>();
            hud.enabled=true;
            game.Settings.hud=true;
            typeof(Instruments).GetProperty("ShowFps").SetValue(hud,false);
            var site=HomeViews.Cabin(game);
            yield return Frames(90);
            game.Home.Locate(site,out var at,out var turn);
            Stand(at+turn*new Vector3(4.7f,.05f,1.95f),turn.eulerAngles.y,17);
            var store=game.Pack.Store;
            for(int i=0;i<store.Slots.Length;i++)
                if(QuestBits.Acquisition(store.Slots[i].Item)!=0) store.Slots[i]=default;
            game.BeginQuests(new JourneyRecord { HasQuestHistory=true, WorkshopQuests=1<<(int)Quest.Room | 1<<(int)Quest.Furnace |
                1<<(int)Quest.Power | 1<<(int)Quest.Steel });
            Expect(game.QuestPin==Quest.Iron && !game.QuestDone(Quest.Iron) && game.QuestTick(Quest.Steel)=="Done","alone a tick stays Done");
            var guest=game.gameObject.AddComponent<PaintedGuest>();
            guest.Crew=game.Crew;
            game.OpenQuests();
            hud.QuestInput(Instruments.MenuStep.Down);
            yield return Frames(20);
            Save("quest-crew-arrival");
            game.CloseQuests();

            store.Add(Stuff.Lump(Matter.Iron,.75f),8);
            for(int i=0;i<900 && game.QuestPin==Quest.Iron;i++) yield return Frames(1);
            Expect(game.QuestPin==Quest.Graphite,"own iron leads to graphite, not "+game.QuestPin);
            game.OpenQuests();
            hud.QuestInput(Instruments.MenuStep.Down);
            hud.QuestInput(Instruments.MenuStep.Down);
            yield return Frames(20);
            Save("quest-crew-own-iron");
            for(int i=0;i<5;i++) hud.QuestInput(Instruments.MenuStep.Up);
            Resize(2560,1080);
            typeof(Hands).GetProperty("OnPad").SetValue(game.Hands,true);
            yield return Frames(20);
            Save("quest-crew-own-iron-wide");
            game.CloseQuests();
            Resize(1920,1080);
            UnityEngine.Object.Destroy(guest);
            yield return Frames(2);
        }
    }
}
