using System.Collections;
using System.IO;
using UnityEngine;

namespace Heliopause
{
    public static partial class LookViews
    {
        // Pick without replacement, then face the strongest rise within
        // crown range. Neither the site nor the bearing depends on plants.
        static Vector3 Uphill(int x,int z)
        {
            float best=float.NegativeInfinity;
            Vector3 way=Vector3.forward;
            for(int i=0;i<48;i++)
            {
                var dir=Quaternion.Euler(0,i*7.5f,0)*Vector3.forward;
                float score=0;
                for(int d=96;d<=352;d+=64)
                    score+=OceanWorld.IntactHeight(x+d*dir.x,z+d*dir.z);
                if(score>best) (best,way)=(score,dir);
            }
            return way;
        }

        static (int x,int z)[] TreelineSites() => LandingSite.Clearings.ToArray();

        [LookView("vesper-treeline")]
        static IEnumerator TreelineViews(Vector3 spot,Vector3 light)
        {
            game.enabled=false;
            Helmet(false);
            game.SelectTerrain(4);
            var plants=game.weather.GetComponent<FloraField>();
            var sites=TreelineSites();
            var random=new System.Random(7321);
            Time.captureDeltaTime=1f/30;
            game.StopTurn(Quaternion.identity);
            game.weather.DebugPanel.Set(game,WeatherPreset.Clear);
            for(int i=0;i<3;i++)
            {
                int pick=random.Next(i,sites.Length);
                (sites[i],sites[pick])=(sites[pick],sites[i]);
                var (x,z)=sites[i];
                var way=Uphill(x,z);
                var shore=new Strand{East=x,North=z,Out=new Vector2(way.x,way.z)};
                double hour=Hour(shore,.38f,.62f,-.45f);
                float Bed(int d)=>OceanWorld.IntactHeight(x+d*way.x,z+d*way.z);
                float height=Bed(0)+23;
                float pitch=Mathf.Clamp((Bed(220)-height)/220,-.18f,.32f);
                var rotation=Quaternion.LookRotation(way+Vector3.up*pitch);
                game.Local.ManualEntry(x/OceanWorld.Radius,z/OceanWorld.Radius,height,Vector3.zero);
                // With the game paused, prepare the Pocketbill survey that
                // fern patches need along the full flight before either view.
                for(int dx=-10;dx<=10;dx++)
                for(int dz=-10;dz<=10;dz++)
                {
                    var deme=LifeAtlas.DemeAt(x+dx*FloraField.ShrubSide,z+dz*FloraField.ShrubSide);
                    if(!LifeAtlas.Ready(deme)) LifeAtlas.Survey(deme);
                }
                Debug.Log($"LOOK treeline {i+1} at {x},{z} facing {way} rise {Bed(220)-Bed(0)}");
                foreach(string preset in new[]{"High","Low"})
                {
                    if(preset=="Low" && i!=2) continue;
                    var settings=FlightSettings.Parse(game.Settings.Write());
                    settings.Choose(preset);
                    settings.Revision++;
                    game.Settings=settings;
                    PictureOptions.Forced=true;
                    yield return Frames(4);
                    PictureOptions.Forced=false;
                    foreach(bool old in new[]{true,false})
                    {
                        BinarySystem.Reset(hour);
                        Habitat.OldTreeline=old;
                        Call(plants,"ResetSites");
                        game.eyes.fieldOfView=56;
                        game.eyes.transform.SetPositionAndRotation(Vector3.zero,rotation);
                        for(int frame=0;frame<240;frame++)
                        {
                            game.weather.Simulate(game,1f/30);
                            if(frame%30==0) HideShip(true);
                            yield return Frames(1);
                        }
                        string label=$"treeline-{i+1}-{preset}-{(old?"before":"after")}";
                        yield return Settle(label);
                        Debug.Log($"LOOK {label} trees {plants.Count(0)} of {plants.Population(0)} ferns {plants.Count(1)} mats {plants.Count(2)} triangles {UnityEditor.UnityStats.triangles} draws {UnityEditor.UnityStats.drawCalls}");
                    }
                }
                if(i!=2) continue;
                // Fly through several 64 m patch boundaries on Low.
                using var film=File.Create(Path.Combine(Folder,"treeline.mjpeg"));
                var floor=new float[301];
                for(int d=0;d<floor.Length;d++) floor[d]=Bed(d);
                for(int d=0;d<270;d++)
                {
                    float y=0;
                    for(int k=-30;k<=30;k++) y+=floor[Mathf.Max(0,d+k)];
                    y=Mathf.Max(y/61+23,floor[d]+15);
                    game.Local.ManualEntry((x+d*way.x)/OceanWorld.Radius,(z+d*way.z)/OceanWorld.Radius,y,way*30);
                    game.weather.Simulate(game,1f/30);
                    game.eyes.transform.SetPositionAndRotation(Vector3.zero,Quaternion.LookRotation(way+Vector3.down*.14f));
                    if(d%20==0) HideShip(true);
                    yield return Frames(1);
                    film.Write(Jpeg());
                }
            }
            HideShip(false);
            game.enabled=true;
        }
    }
}
