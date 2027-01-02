using System;
using System.Collections;
using UnityEngine;

namespace Heliopause
{
    public static partial class LookViews
    {
        // The highest hill around the first landing, from the ground where the
        // blind plays hp-2he5t and hp-iteic saw it: by the ship and by the door.
        [LookView("vesper-hill")]
        static IEnumerator VesperHill(Vector3 spot,Vector3 light) => HillFromLanding(false);

        [LookView("vesper-woods")]
        static IEnumerator VesperWoods(Vector3 spot,Vector3 light) => HillFromLanding(true);

        static IEnumerator HillFromLanding(bool census)
        {
            const string flag="HELIOPAUSE_VARIED_LANDINGS";
            string previous=Environment.GetEnvironmentVariable(flag);
            try
            {
                if(census)
                {
                    Environment.SetEnvironmentVariable(flag,"1");
                    game.SelectTerrain(4);
                }
                Call(game,"MoveSite",LandingSite.First);
            }
            finally { if(census) Environment.SetEnvironmentVariable(flag,previous); }
            var site=LandingSite.Current;
            if(site.World!=0 || !site.Valid) throw new InvalidOperationException("No Vesper landing");
            if(census) Debug.Log($"LOOK woods First at {site.East},{site.North}");
            game.weather.DebugPanel.Set(game,WeatherPreset.Live);
            game.weather.DebugPanel.Set(game,WeatherPreset.Clear);
            yield return Frames(150);
            Helmet(false);
            game.enabled=false;
            HideShip(true);
            game.weather.GetComponent<FloraField>().Refresh(true);
            var inverse=Quaternion.Inverse(game.Rotation);
            var up=inverse*Vector3.up;
            foreach(var (name,x,z) in new[]{("ship",4f,-22f),("door",24f,3f)})
            {
                double east=site.East+x,north=site.North+z;
                float eye=OceanWorld.Height(east,north)+1.7f,best=0,bearing=0;
                for(int turn=0;turn<360;turn+=3)
                {
                    float s=Mathf.Sin(turn*Mathf.Deg2Rad),c=Mathf.Cos(turn*Mathf.Deg2Rad);
                    for(int away=300;away<=1600;away+=50)
                    {
                        float rise=(OceanWorld.Height(east+s*away,north+c*away)-eye)/away;
                        if(rise>best) (best,bearing)=(rise,turn);
                    }
                }
                float e=Mathf.Sin(bearing*Mathf.Deg2Rad),n=Mathf.Cos(bearing*Mathf.Deg2Rad);
                for(int away=100;away<=1600;away+=100)
                {
                    double a=east+e*away,b=north+n*away;
                    var ground=ReliefMap.Sample(a,b,4);
                    float dx=ReliefMap.Sample(a+4,b,4).height-ground.height,dz=ReliefMap.Sample(a,b+4,4).height-ground.height;
                    Debug.Log($"LOOK hill {name} land {ReliefMap.Revision} bearing {bearing} away {away} height {ground.height:F1} floor {ground.floor:F1} grade {Mathf.Sqrt(dx*dx+dz*dz)/4:F2} cut {ground.cut:F2} flow {ground.flow:F2}");
                }
                var from=Place(east,north,eye);
                yield return Still(census?"vesper-woods":"vesper-hill-"+name,from,from+inverse*(Quaternion.Euler(-3,bearing,0)*Vector3.forward),up,58);
                if(census) break;
            }
            HideShip(false);
            game.enabled=true;
        }
    }
}
