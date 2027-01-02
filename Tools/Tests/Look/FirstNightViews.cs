using System;
using System.Collections;
using UnityEngine;

namespace Heliopause
{
    public static partial class LookViews
    {
        [LookView("vesper-stars")]
        static IEnumerator VesperStars(Vector3 spot,Vector3 light)
        {
            game.enabled=true;
            yield return Home();
            Helmet(false);
            game.GetComponent<Instruments>().enabled=false;
            game.Pack.Reset();
            var land=LandingSite.Current;
            double epoch=GridHour(-.6f,false);
            BinarySystem.Reset(epoch);
            game.weather.Airflow.Seek((float)epoch,land.Deck,OceanWorld.Point(land.Latitude,land.Longitude));
            game.weather.DebugPanel.Set(game,WeatherPreset.Live);
            if(!game.weather.DebugPanel.Set(game,WeatherPreset.Clear))
                throw new InvalidOperationException("Cannot set clear night");
            Stand(Ground(new Vector3(6,0,-5))+Vector3.up*.05f,-76,-23);
            yield return Frames(180);
            Save("vesper-stars");
        }

        [LookView("first-night")]
        static IEnumerator FirstNight(Vector3 spot,Vector3 light)
        {
            game.enabled=true;
            yield return Home();
            Helmet(false);
            game.GetComponent<Instruments>().enabled=false;
            game.Pack.Reset();
            var land=LandingSite.Current;
            var site=HomeViews.FirstNightShelter(game);
            yield return Frames(90);
            game.Home.Locate(site,out var home,out var axes);
            var outward=axes*Vector3.back;
            var door=home+outward*1.9f;
            // Two intersections of the 50 m circles around Swift and the kit.
            // Prefer the one with a clear line of sight to both.
            var span=Vector3.ProjectOnPlane(home,Vector3.up);
            var side=Vector3.Cross(span.normalized,Vector3.up)*Mathf.Sqrt(2500-span.sqrMagnitude/4);
            var far=Vector3.zero;
            int best=-1;
            foreach(var p in new[]{span/2+side,span/2-side})
            {
                var feet=Ground(p);
                var eye=feet+Vector3.up*1.65f;
                int score=0;
                foreach(var target in new[]{home+Vector3.up*1.5f,Vector3.up*2})
                    if(!Physics.Raycast(eye,target-eye,(target-eye).magnitude-6,Physics.DefaultRaycastLayers,QueryTriggerInteraction.Ignore)) score++;
                if(score>best) (best,far)=(score,feet);
            }

            double clear=0,moon=0;
            float lowest=1,quality=-1;
            Vector3 lunar=default;
            for(double t=0;t<SolarSystem.Period;t+=300)
            {
                var sun=SolarSystem.Surface(land.World,land.Latitude,land.Longitude,land.Deck,t).Direction;
                if(sun.y>-.3f) continue;
                var (toward,radius)=Overhead(4,land.Latitude,land.Longitude,t);
                if(toward.y<lowest) (lowest,clear)=(toward.y,t);
                // A high phase is no use if the doorway fills the picture.
                var local=Quaternion.Inverse(game.Rotation)*toward;
                if(toward.y<.15f || Vector3.Dot(outward,local)<0) continue;
                float value=radius*(1-Vector3.Dot(toward,sun))/(1+5*Mathf.Abs(toward.y-.32f));
                if(value>quality) (quality,moon,lunar)=(value,t,toward);
            }
            if(quality<0) throw new InvalidOperationException("No moon above the landing at night");
            foreach(var sky in new[]{"clear","moon","overcast"})
            {
                double epoch=sky=="moon"?moon:clear;
                BinarySystem.Reset(epoch);
                game.weather.Airflow.Seek((float)epoch,land.Deck,OceanWorld.Point(land.Latitude,land.Longitude));
                game.weather.DebugPanel.Set(game,WeatherPreset.Live);
                if(!game.weather.DebugPanel.Set(game,sky=="overcast"?WeatherPreset.Rain:WeatherPreset.Clear))
                    throw new InvalidOperationException("Cannot set "+sky);
                yield return Frames(180);
                foreach(bool away in new[]{false,true})
                {
                    var from=away?far:Ground(door);
                    var direction=away?home/2-from:-from;
                    if(sky=="moon") direction=Quaternion.Inverse(game.Rotation)*lunar;
                    float yaw=Mathf.Atan2(direction.x,direction.z)*Mathf.Rad2Deg;
                    Stand(from+Vector3.up*.05f,yaw,sky=="moon"?-Mathf.Asin(lunar.y)*Mathf.Rad2Deg*.75f:2);
                    yield return Frames(60);
                    var name=$"first-night-{sky}-{(away?"50m":"door")}";
                    Log($"{name} {game.Hull.Name} hour {epoch/3600:F1} sun {Shader.GetGlobalVector("_LocalSun"):F3} lamp {game.Pack.LampOn} home {Vector3.Distance(home,game.transform.position):F1} ship {game.transform.position.magnitude:F1}");
                    Save(name);
                }
            }
        }
    }
}
