using System;
using System.Collections;
using UnityEngine;

namespace Heliopause
{
    public static partial class LookViews
    {
        [LookView("lumen-thawfold")]
        static IEnumerator LumenThawfold(Vector3 spot,Vector3 light)
        {
            OceanWorld.World=2;
            BinarySystem.Reset();
            Helmet(false);
            Set("InOrbit",false);
            game.StopTurn(Quaternion.identity);
            double east=0,north=0,r=OceanWorld.Radius;
            bool alongNorth=false;
            bool Bank(double x,double z)
            {
                if(!OceanWorld.TryLand(x,z,out float deck,out var up)) return false;
                float y=deck+LandingGear.Feet[0].y;
                var bed=Habitat.Sample(x,z,y,up);
                if(bed.Grass<.72f || bed.Moisture<.61f || bed.Zone.Celsius is < -2 or >2) return false;
                var cycle=WorldClimate.DayAt(2,x/r,z/r,y,0);
                if(cycle.Now<2.4f || cycle.Low>-.6f || !FloraField.Channel(x,z,y,out alongNorth)) return false;
                for(int i=-2;i<=2;i++)
                {
                    double e=x+(alongNorth?0:i),n=z+(alongNorth?i:0);
                    if(!Bare(e,n,out float h) || !FloraField.Channel(e,n,h,out _) ||
                       Habitat.Sample(e,n,h,up).Moisture<.61f) return false;
                }
                return true;
            }
            game.weather.Airflow.Seek(0,game.Local.Position.y,OceanWorld.Point(game.Latitude,game.SurfaceAngle));
            yield return Settle(36,Bank,16,2.6f,(x,z)=>(east,north)=(x,z));
            if(!OceanWorld.TryFloor(east,north,out float floor)) throw new InvalidOperationException("Missing channel");
            var day=WorldClimate.DayAt(2,east/r,north/r,floor,0);
            var root=Place(east,north,floor);
            // The ship is east of the channel. Look away from it and
            // centre the trough between the two four-metre bank samples.
            var axis=alongNorth?Vector3.forward:Vector3.left;
            var across=alongNorth?Vector3.right:Vector3.forward;
            float lowest=floor;
            var trough=root;
            for(int i=-12;i<=12;i++)
            {
                var offset=across*(i*.25f);
                if(OceanWorld.TryFloor(east+offset.x,north+offset.z,out float h) && h<lowest)
                {
                    lowest=h;
                    trough=root+offset+Vector3.up*(h-floor);
                }
            }
            var eye=trough-axis*2.6f+Vector3.up*1.45f+across*.85f;
            var plants=game.weather.GetComponent<FloraField>();
            IEnumerator Shot(string label,double epoch)
            {
                BinarySystem.Reset(epoch);
                Set("Sun",SolarSystem.Observe(game));
                var snow=game.weather.Snow;
                int waited=0;
                while(!snow.SettleMaps())
                {
                    if(++waited>=1800) throw new TimeoutException($"Snow maps still pending for {label} at {epoch}");
                    yield return Frames(1);
                }
                plants.RegrowAtOnce();
                for(int i=0;i<45;i++)
                {
                    game.weather.Simulate(game,1f/60);
                    plants.Refresh(false);
                    yield return Frames(1);
                }
                Debug.Log(FormattableString.Invariant($"LOOK {label} {east:F3},{north:F3} epoch {epoch:F1} air {WorldClimate.Celsius(2,east/r,north/r,floor,floor,epoch):F2} snow {snow.On(east,north,floor,Vector3.up).depth:F6} waited {waited}"));
                yield return Still(label,eye,trough+axis*.42f+Vector3.up*.14f,Vector3.up,48);
            }
            yield return Shot("thawfold-day",0);
            // The orbit changes during this long day. Day.Until predicts
            // with a fixed sun path, so check the actual air before shooting.
            double freeze=day.Until(-.5f,false);
            while(freeze<day.Length && WorldClimate.Celsius(2,east/r,north/r,floor,floor,freeze)>-.3f)
                freeze+=day.Length/256;
            if(freeze>=day.Length) throw new InvalidOperationException("Channel stayed above freezing");
            double dusk=plants.FanDusk(game.Rotation*trough,axis,day.Until(2,false),freeze);
            yield return Shot("thawfold-dusk",dusk);
            yield return Shot("thawfold-freeze",freeze);
            BinarySystem.Reset();
            game.enabled=true;
        }
    }
}
