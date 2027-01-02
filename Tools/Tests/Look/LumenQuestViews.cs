using System;
using System.Collections;
using UnityEngine;

namespace Heliopause
{
    public static partial class LookViews
    {
        static LandingSite CheckLumenArrivals()
        {
            LandingSite best=default;
            float light=0;
            double start=BinarySystem.Time;
            var route=new Transfer();
            var vector=typeof(Unity.Mathematics.double3).MakeByRefType();
            var daylight=typeof(Transfer).GetMethod("Daylight",Instance,null,
                new[]{typeof(int),typeof(int),typeof(double),vector,vector},null);
            var insertion=typeof(Transfer).GetMethod("Insertion",Static);
            for(int i=0;i<20;i++)
            {
                double epoch=start+i*SolarSystem.DayOf(2)/20;
                object[] args={0,2,epoch,null,null};
                // Forecast waits for the eclipse to pass. A blocked launch is
                // not an arrival point, so advance to the first open interval.
                int wait=0;
                while(!(bool)daylight.Invoke(route,args))
                {
                    if((wait+=10)>9600) throw new InvalidOperationException("Lumen still blocked at "+epoch);
                    args[2]=epoch+=10;
                }
                var orbit=(Orbit)insertion.Invoke(null,new object[]{args[3],2,args[4]});
                LumenSearch search=default;
                int frames=0;
                while(!search.Site.Valid && frames++<300) search.Step(orbit.Latitude,orbit.Angle,epoch,game.Flora);
                var site=search.Site;
                if(!site.Valid || !LandingSite.Fits((int)site.East,(int)site.North,out _) || !LumenSearch.Low(site.Deck+2))
                    throw new InvalidOperationException("No dry Lumen landing at "+epoch);
                var sun=SolarSystem.Surface(2,site.Latitude,site.Longitude,site.Deck,start);
                if(!best.Valid || sun.Direction.y*sun.Visibility>light)
                    (best,light)=(site,sun.Direction.y*sun.Visibility);
                Debug.Log($"LOOK Lumen arrival {i} wait {wait}s frames {frames} deck {site.Deck:F1} m");
            }
            return best;
        }

        [LookView("lumen-quests")]
        static IEnumerator LumenQuests(Vector3 spot,Vector3 light)
        {
            var hud=game.GetComponent<Instruments>();
            hud.enabled=game.Settings.hud=true;
            typeof(Instruments).GetProperty("ShowFps").SetValue(hud,false);
            Helmet(false);
            IEnumerator Pictures(string step)
            {
                foreach(int height in new[]{720,1080})
                {
                    Resize(height*16/9,height);
                    yield return Frames(14);
                    Save($"lumen-{step}-{height}");
                }
            }
            var old=new JourneyRecord { PersonalQuests=1<<(int)Quest.Lamp | 1<<(int)Quest.Iron,
                SplitQuests=true,HasQuestHistory=true,PinnedQuest=(int)Quest.Horizon };
            game.BeginQuests(old);
            Expect(game.QuestDone(Quest.Iron) && game.QuestDone(Quest.Lamp) && !game.QuestDone(Quest.Horizon),"old receipts");
            game.OpenQuests();
            yield return Pictures("01-course");
            game.CloseQuests();
            OceanWorld.World=2;
            var site=CheckLumenArrivals();
            game.Local.Park(site);
            game.StopTurn(site.Pose);
            game.Atmosphere.Reset(101.3f,100);
            var door=game.steps.HatchBounds;
            var inside=new Vector3(door.min.x-1.85f,.05f,door.center.z);
            Stand(inside,90,8);
            game.Feet.Reset();
            yield return Frames(180);
            Expect(game.QuestDone(Quest.Horizon) && !game.QuestDone(Quest.Breath),"alternative landing");
            game.QuestPin=Quest.Breath;
            game.Wear(Outfit.Cabin);
            typeof(Expedition).GetField("suitSeconds",Instance).SetValue(game,Outfits.Of(Outfit.Cabin).Tank);
            yield return Frames(20);
            game.OpenQuests();
            yield return Pictures("02-walk");
            game.CloseQuests();
            yield return Pictures("03-door");
            Call(game,"RequestHatch",true);
            yield return Frames(100);
            yield return Pictures("04-steps");
            Place(new Vector3(game.steps.RampTip.x+4,0,-4),-65);
            game.Feet.Reset();
            yield return Frames(60);
            yield return Pictures("05-return");
            var saved=new JourneyRecord();
            game.CaptureQuests(saved);
            Expect(saved.LumenWalk && !game.QuestDone(Quest.Breath) && game.AirTime(game.SuitSeconds)>Spacewalk.Caution(game.Outfit),
                $"suited on land, reserve {game.SuitSeconds}, grounded {game.Feet.Grounded}, dry {game.Feet.OnDryLand}");
            game.BeginQuests(JsonUtility.FromJson<JourneyRecord>(JsonUtility.ToJson(saved)));
            Expect(game.QuestPin==Quest.Breath && game.QuestText((int)Quest.Breath).Checked(3),"continue on foot");
            Stand(inside,90,8);
            game.Feet.Reset();
            yield return Frames(25);
            game.SpendAir(45);
            yield return Pictures("06-seal");
            Call(game,"RequestHatch",false);
            yield return Frames(80);
            Expect(!game.QuestDone(Quest.Breath),"wait for full air");
            yield return Pictures("07-refill");
            for(int i=0;i<900 && !game.QuestDone(Quest.Breath);i++) yield return null;
            game.CaptureQuests(saved);
            game.BeginQuests(saved);
            Expect(game.QuestDone(Quest.Breath) && game.QuestDone(Quest.Horizon) && game.QuestDone(Quest.Iron),"continued full aboard");
            // A guest resumes their own walk without pinning either quest.
            var crew=game.Crew;
            var guest=new CrewPilot { Peer=1,Aboard=1,Leader=1,Dock=1 };
            typeof(CrewSession).GetProperty("Me").SetValue(crew,guest);
            try
            {
                old.LumenWalk=true;
                old.PinnedQuest=(int)Quest.Lamp;
                game.BeginQuests(old);
                Call(game,"TrackLumen");
                Expect(game.QuestTick(Quest.Horizon)=="You" && game.QuestTick(Quest.Breath)=="You","guest personal receipts");
            }
            finally { typeof(CrewSession).GetProperty("Me").SetValue(crew,null); }
            Debug.Log("LOOK Lumen quests checked");
        }
    }
}
