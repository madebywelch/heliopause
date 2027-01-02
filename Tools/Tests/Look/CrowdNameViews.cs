using System;
using System.Collections;
using UnityEngine;

namespace Heliopause
{
    public static partial class LookViews
    {
        [DefaultExecutionOrder(32000)]
        sealed class WalkingCrowd : MonoBehaviour
        {
            internal CrewDisplay display;
            internal CrewPilot[] pilots;
            void LateUpdate()
            {
                pilots[0].Frame=game.CaptureShip();
                display.Tick(pilots,pilots[0],Time.deltaTime);
                display.Crowd(Time.deltaTime);
            }
        }

        [LookView("quest-fifty")]
        static IEnumerator CrowdNames(Vector3 spot,Vector3 light)
        {
            yield return Home();
            Resize(1920,1080);
            var hud=game.GetComponent<Instruments>();
            hud.enabled=true;
            typeof(Instruments).GetProperty("ShowFps").SetValue(hud,false);
            game.Settings.hud=game.Settings.markers=true;
            Helmet(false);
            game.Equip(true);
            game.BeginQuests(null);
            Place(game.Hull.Side.Sill+game.Hull.Side.Out*7,135);
            yield return Frames(75);
            var start=game.transform.position;
            var direction=hud.StarterRock(out var iron)?iron-start:game.Hull.Side.Out;
            float yaw=Mathf.Atan2(direction.x,direction.z)*Mathf.Rad2Deg-12;
            Face(yaw,6);
            var turn=Quaternion.Euler(0,yaw,0);
            void Mark(float x,PlaceKind kind,string label)
            {
                var offset=game.Rotation*(start+turn*new Vector3(x,0,32));
                game.Map.AddPlace(OceanWorld.World,game.Latitude+offset.x/OceanWorld.Radius,
                    game.SurfaceAngle+offset.z/OceanWorld.Radius,label,kind);
            }
            Mark(-16,PlaceKind.Home,"Home");
            Mark(21,PlaceKind.Ship,"Swift");
            var pilots=new CrewPilot[51];
            var mine=game.CaptureShip();
            string[] names={"Robin","Ada","Finn","Mira","Ivo","Sol","Kai","Lin","Sam","Jules"};
            var random=new System.Random(42);
            for(int i=0;i<pilots.Length;i++)
            {
                var pilot=pilots[i]=new CrewPilot { Peer=i,Leader=i==3 || i==4?0:i,Aboard=0,
                    Name=i<names.Length?names[i]:"Pilot "+i,Ship=game.Hull.Id,Heard=true,Frame=mine };
                if(i==0) continue;
                int j=i-5;
                float z=6.5f+j/10*2.2f+(float)random.NextDouble();
                float x=(j%10-4.5f)*z*.18f+(float)random.NextDouble()-.5f;
                var offset=i switch {
                    1=>new Vector3(-1.7f,0,3),2=>new Vector3(2,0,3.5f),
                    3=>new Vector3(-.9f,0,5),4=>new Vector3(3.9f,0,5.3f),
                    _=>new Vector3(x,0,z)
                };
                var frame=mine;
                frame.Lost=true; // No other hulls in the clearing.
                frame.Deck=0;
                frame.Outside=true;
                frame.Seated=false;
                frame.Feet=Ground(start+turn*offset);
                frame.Facing=turn*Quaternion.Euler(0,110+(float)random.NextDouble()*160,0);
                frame.Walking=Vector3.zero;
                frame.Stand(mine,false);
                pilot.Frame=frame;
            }
            var stage=game.gameObject.AddComponent<WalkingCrowd>();
            stage.pilots=pilots;
            stage.display=new CrewDisplay(game);
            var field=typeof(CrewSession).GetField("display",Instance);
            field.SetValue(game.Crew,stage.display);
            yield return Frames(60);
            Save("quest-fifty");
            field.SetValue(game.Crew,null);
            stage.enabled=false;
            stage.display.Dispose();
            UnityEngine.Object.Destroy(stage);
        }

        // Two friends in cabin suits at 5, 20 and 60 m, by day and at night, then
        // a hundred of them for the number of draws.
        [LookView("friend-colours")]
        static IEnumerator FriendColours(Vector3 spot,Vector3 light)
        {
            deadline+=600;
            yield return Home();
            Resize(1920,1080);
            var hud=game.GetComponent<Instruments>();
            hud.enabled=true;
            typeof(Instruments).GetProperty("ShowFps").SetValue(hud,false);
            game.Settings.hud=true;
            game.Settings.markers=false;
            Helmet(false);
            Place(game.Hull.Side.Sill+game.Hull.Side.Out*7,135);
            yield return Frames(60);
            var own=game.Outfit;
            game.Wear(Outfit.Cabin);
            var cabin=game.Pack.CaptureGear(game);
            game.Wear(own);
            var start=game.transform.position;
            var eye=game.eyes.transform.position;
            float[] ranges={5,20,60};
            Vector3 Spot(float yaw,float range,int side) => Ground(start+Quaternion.Euler(0,yaw,0)*new Vector3(side*(.5f+range*.03f),0,range));
            float open=-1;
            for(int k=0;k<72 && open<0;k++)
            {
                bool clear=true;
                foreach(float range in ranges)
                    for(int side=-1;side<=1 && clear;side+=2)
                    {
                        var hits=Physics.RaycastAll(start+Quaternion.Euler(0,k*5,0)*new Vector3(side*(.5f+range*.03f),30,range),Vector3.down,80);
                        clear=hits.Length>0;
                        if(!clear) break;
                        var feet=Spot(k*5,range,side);
                        clear=!Physics.Linecast(eye,feet+Vector3.up*1.6f) && !Physics.Linecast(eye,feet+Vector3.up*.8f);
                    }
                if(clear) open=k*5;
            }
            if(open<0) throw new InvalidOperationException("LOOK friend-colours: no open line of 60 m");
            var turn=Quaternion.Euler(0,open,0);
            var mine=game.CaptureShip();
            CrewPilot Friend(int peer,string name,Vector3 feet,float facing)
            {
                var frame=mine;
                frame.Lost=true;
                frame.Deck=0;
                (frame.Outside,frame.Seated)=(true,false);
                frame.Feet=feet;
                frame.Facing=turn*Quaternion.Euler(0,facing,0);
                frame.Walking=Vector3.zero;
                frame.Stand(mine,false);
                return new CrewPilot { Peer=peer,Leader=0,Aboard=0,Name=name,Ship=game.Hull.Id,Heard=true,Frame=frame };
            }
            var me=new CrewPilot { Name="Robin",Ship=game.Hull.Id,Heard=true,Frame=mine };
            using var gear=new CrewGear(game.Crew,game);
            using var chat=new CrewChat(game.Crew,game);
            var active=(IDictionary)typeof(CrewGear).GetField("active",Instance).GetValue(gear);
            for(int i=1;i<=100;i++) active[i]=cabin;
            var heard=(IDictionary)typeof(CrewChat).GetField("heard",Instance).GetValue(chat);
            var channels=typeof(CrewSession).GetField("channels",Instance);
            var display=typeof(CrewSession).GetField("display",Instance);
            var saved=channels.GetValue(game.Crew);
            var stage=game.gameObject.AddComponent<WalkingCrowd>();
            stage.pilots=new[]{me};
            stage.display=new CrewDisplay(game);
            channels.SetValue(game.Crew,new CrewReplica[]{gear,chat});
            display.SetValue(game.Crew,stage.display);
            void Look(Vector3 at)
            {
                var way=Quaternion.LookRotation(at-game.eyes.transform.position).eulerAngles;
                Face(way.y,Mathf.DeltaAngle(0,way.x));
            }
            try
            {
                // The crowd figure of the cabin suit is cut on a spare core.
                stage.pilots=new[]{me,Friend(1,"Kit",Spot(open,5,-1),165)};
                for(int i=0;i<900 && !game.Throng.ReadyToWalk(Outfit.Cabin);i++) yield return Frames(1);
                foreach(string hour in new[]{"day","night"})
                {
                    if(hour=="night")
                    {
                        double night=BinarySystem.Time, end=night+SolarSystem.Period;
                        while(SolarSystem.Surface(OceanWorld.World,game.Latitude,game.SurfaceAngle,game.Local.Position.y,night).Direction.y>-.4f)
                            if((night+=SolarSystem.Period/2000)>end) throw new InvalidOperationException("The sun never sets here");
                        BinarySystem.Reset(night);
                        yield return Frames(90);
                        mine=game.CaptureShip();
                    }
                    foreach(float range in ranges)
                    {
                        var left=Spot(open,range,-1);
                        var right=Spot(open,range,1);
                        stage.pilots=new[]{me,Friend(1,"Kit",left,165),Friend(2,"Ada",right,200)};
                        // Between the two, and then straight at one of them.
                        Look(.5f*(left+right)+Vector3.up*(range<10?1.1f:3));
                        yield return Frames(30);
                        Save($"friend-{hour}-{range:00}");
                        Look(left+Vector3.up*1.2f);
                        heard[1]=Time.unscaledTimeAsDouble+60;
                        yield return Frames(6);
                        Save($"friend-{hour}-{range:00}-looked");
                        heard.Clear();
                    }
                }
                var all=new CrewPilot[101];
                all[0]=me;
                for(int i=1;i<all.Length;i++)
                    all[i]=Friend(i,"Pilot "+i,Ground(start+turn*new Vector3(((i-1)%10-4.5f)*1.4f,0,6+(i-1)/10*2)),180);
                foreach(var outfit in new[]{Outfit.Field,Outfit.Cabin})
                {
                    cabin.Outfit=outfit;
                    for(int i=1;i<=100;i++) active[i]=cabin;
                    stage.pilots=all;
                    Look(start+turn*Vector3.forward*15+Vector3.up);
                    yield return Frames(45);
                    Debug.Log($"LOOK friend-colours 100 in {outfit}: {game.Throng.Submitted} draws, {game.Throng.Triangles} triangles");
                }
            }
            finally
            {
                channels.SetValue(game.Crew,saved);
                display.SetValue(game.Crew,null);
                stage.enabled=false;
                stage.display.Dispose();
                UnityEngine.Object.Destroy(stage);
            }
        }
    }
}
