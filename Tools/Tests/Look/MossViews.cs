using System;
using System.Collections;
using System.Linq;
using UnityEngine;

namespace Heliopause
{
    // Lumen's moss: under snow, in daylight, in frost and in the wet.
    public static partial class LookViews
    {
        // Moss under the snow of landing place 1, deep and then thinner.
        [LookView("lumen-snowbed")]
        static IEnumerator LumenSnowbed(Vector3 spot,Vector3 light)
        {
            OceanWorld.World=2;
            Helmet(false);
            game.Local.Park(LandingSite.Find(1));
            game.StopTurn(LandingSite.Current.Pose);
            float Depth(float x,float z)
            {
                double e=game.Latitude*OceanWorld.Radius+x,n=game.SurfaceAngle*OceanWorld.Radius+z;
                return OceanWorld.TryFloor(e,n,out float y) ? game.weather.Snow.On(e,n,y,Vector3.up).depth : -1;
            }
            IEnumerator Shot(string label)
            {
                Debug.Log(FormattableString.Invariant($"LOOK {label} clock {BinarySystem.Time:F0} snow {Depth(14,16):F2} {Depth(18,20):F2} {Depth(8,14):F2} C {game.weather.Snow.Air.Celsius:F1}"));
                yield return Still(label,new(20,2.2f,23),new(0,1.3f,0),Vector3.up,45);
                yield return Still(label+"-near",new(18,.9f,21),new(12,0,14),Vector3.up,50);
            }
            const double pictured=953179;
            BinarySystem.Reset(pictured);
            yield return Frames(300);
            yield return Shot("lumen-snowbed-deep");
            var watch=System.Diagnostics.Stopwatch.StartNew();
            for(int i=0;i<5000;i++) Depth(i%70,i/70);
            Debug.Log(FormattableString.Invariant($"LOOK lumen-snowbed 5000 depths in {watch.Elapsed.TotalMilliseconds:F1} ms"));
            double day=SolarSystem.DayOf(2);
            bool thin=false;
            for(int i=1;i<48 && !thin;i++)
            {
                BinarySystem.Reset(pictured+i*day/16);
                yield return Frames(60);
                float depth=Depth(14,16);
                Debug.Log(FormattableString.Invariant($"LOOK lumen-snowbed clock {BinarySystem.Time:F0} snow {depth:F2} sun {game.Sun.Visibility:F2}"));
                thin=depth is >.12f and <.45f && game.Sun.Visibility>.5f;
            }
            if(!thin) yield break;
            yield return Frames(300);
            yield return Shot("lumen-snowbed-thin");
        }

        // A naturally seeded bank. Shoot across the mat at ankle height in daylight.
        [LookView("lumen-moss")]
        static IEnumerator LumenMoss(Vector3 spot,Vector3 light) => LumenBank(false);
        [LookView("lumen-frost")]
        static IEnumerator LumenFrost(Vector3 spot,Vector3 light) => LumenBank(true);

        [LookView("lumen-swale")]
        static IEnumerator LumenSwale(Vector3 spot,Vector3 light) => LumenBank(false,true);
        static IEnumerator LumenBank(bool frozen,bool wet=false,bool glints=false)
        {
            string label=frozen?"lumen-frost":wet?"lumen-swale":"lumen-moss";
            OceanWorld.World=2;
            if(!OceanWorld.HasLife(2) || !OceanWorld.HasKeepers(2) || !OceanWorld.HasHerds(2) || OceanWorld.HasSeaLife(2))
                throw new InvalidOperationException("Lumen should carry its own fauna.");
            Helmet(false);
            Set("InOrbit",false);
            game.StopTurn(Quaternion.identity);
            double east=0,north=0;
            bool Bank(double x,double z)
            {
                if(!Bare(x,z,out float height) || Grade(x,z)>8) return false;
                var bed=Habitat.Sample(x,z,height,Vector3.up);
                if(bed.Grass<.45f || bed.Moisture<.45f) return false;
                if(wet && (bed.Grass<.72f || bed.Moisture<.61f)) return false;
                float local=WorldClimate.Celsius(2,x/OceanWorld.Radius,z/OceanWorld.Radius,height,height,BinarySystem.Time);
                var sun=SolarSystem.Surface(2,x/OceanWorld.Radius,z/OceanWorld.Radius,height,BinarySystem.Time);
                if(sun.Visibility<.92f) return false;
                return frozen ? local< -1.8f : local>1.5f;
            }
            yield return Settle(wet?36:2017,Bank,16,2.6f,(x,z)=>(east,north)=(x,z));
            Set("Sun",SolarSystem.Observe(game));
            var plants=game.weather.GetComponent<FloraField>();
            game.Fauna.Tick(1f/30,false);
            game.Marine?.Tick(1f/30,false);
            for(int i=0;i<game.Fauna.Count;i++) if(game.Fauna[i].Species!=FaunaKinds.Lowmane)
                throw new InvalidOperationException("A Vesper herd crossed to Lumen.");
            if(game.Fauna.Colonies.Count!=0 || game.Marine?.Count>0)
                throw new InvalidOperationException("Fauna survived the change to Lumen.");
            if(!OceanWorld.TryFloor(east,north,out float y))
                throw new InvalidOperationException("No ground beneath the Lumen bank.");
            var ground=Place(east,north,y);
            var bed=Habitat.Sample(east,north,y,Vector3.up);
            float now=WorldClimate.Celsius(2,east/OceanWorld.Radius,north/OceanWorld.Radius,y,y,BinarySystem.Time);
            Debug.Log(FormattableString.Invariant($"LOOK {label} mean {bed.Zone.Celsius:F2} C now {now:F2} C turf {bed.Grass:F2} moisture {bed.Moisture:F2}"));
            var eye=ground+new Vector3(0,.38f,-.92f);
            var aim=ground+Vector3.up*.07f;
            game.eyes.transform.SetPositionAndRotation(eye,Quaternion.LookRotation(aim-eye));
            for(int i=0;i<30;i++)
            {
                game.weather.Simulate(game,1f/60);
                plants.Refresh(false);
                yield return Frames(1);
            }
            if(glints)
            {
                game.Fauna.Tick(1f/60);
                var springs=game.Fauna.Hearths.Springs;
                if(frozen)
                {
                    if(plants.Count(3)==0 || springs.FirstMoss!=null)
                        throw new InvalidOperationException("Expected frozen moss without Glints.");
                    Save("lumen-glint-frost");
                    game.enabled=true;
                    yield break;
                }
                var patch=springs.FirstMoss??throw new InvalidOperationException("No Glints on thawed wet moss.");
                var macro=patch+new Vector3(.022f,.34f,-.054f);
                game.eyes.transform.SetPositionAndRotation(macro,Quaternion.LookRotation(patch+Vector3.up*.11f-macro));
                game.eyes.fieldOfView=30;
                for(int i=0;i<24;i++)
                {
                    game.weather.Simulate(game,1f/60);
                    game.Fauna.Tick(1f/60);
                    plants.Refresh(false);
                    yield return Frames(1);
                }
                Save("lumen-glint-moss");
                BinarySystem.Reset(WorldClimate.DayAt(2,east/OceanWorld.Radius,north/OceanWorld.Radius,y,0).Length*.5);
                Set("Sun",SolarSystem.Observe(game));
                game.Fauna.Tick(1f/60);
                if(springs.FirstMoss!=null) throw new InvalidOperationException("Glints still on the moss at night.");
                BinarySystem.Reset();
                game.enabled=true;
                yield break;
            }
            yield return Still(label,eye,aim,Vector3.up,53);
            var lens=game.eyes.GetComponent<CameraResponse>();
            Debug.Log(FormattableString.Invariant($"LOOK {label} sun {game.Sun.Brightness:F2} visible {game.Sun.Visibility:F2} intensity {game.weather.daylight.intensity:F2} exposure {lens?.ExposureEV:F2} luminance {lens?.MeteredLuminance:F3}"));
            yield return Still(label+"-bank",ground+new Vector3(0,.29f,-1),ground+new Vector3(0,.1f,1),Vector3.up,59);
            yield return Still(label+"-close",ground+new Vector3(0,.21f,-.45f),aim,Vector3.up,46);
            var side=Vector3.Cross(Vector3.up,game.Sun.Direction).normalized;
            if(side.x>0) side=-side;
            yield return Still(label+"-land",ground+Vector3.up*.75f,ground+side*4,Vector3.up,60);
            yield return Still(label+"-ridge",ground+Vector3.up*.65f,ground+Vector3.forward*5,Vector3.up,53);
            plants.Refresh(true);
            Debug.Log($"LOOK {label} drawn {plants.Count(0)}, {plants.Count(1)}, {plants.Count(2)}, {plants.Count(3)}, {plants.Count(4)}");
            if(plants.Count(4)!=0 || plants.Count(3)==0)
                throw new InvalidOperationException("A Lumen fen needs moss and native flora.");
            game.enabled=true;
        }
    }
}
