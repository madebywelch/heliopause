using System;
using System.Collections;
using UnityEngine;
using UnityEngine.InputSystem;

namespace Heliopause
{
    // The four worlds beside one another, each with the same lens and from the
    // same place: the shore, 20 km up, the capture orbit and 6,000 km from
    // the centre, inside the pull of the smallest.
    public static partial class LookViews
    {
        static IEnumerator Sizes()
        {
            deadline+=1800;
            bool Level(double a,double b)
            {
                double step=30/OceanWorld.Radius;
                return Mathf.Abs(Height(a+step,b)-Height(a-step,b))<5 && Mathf.Abs(Height(a,b+step)-Height(a,b-step))<5;
            }
            for(int world=0;world<OceanWorld.PlanetCount;world++)
            {
                OceanWorld.World=world;
                string name=OceanWorld.Name(world).ToLowerInvariant();
                if(Wanted("size-shore"))
                {
                    var shore=Scout("size-shore-"+name,.35f,.7f,110,(a,b,c)=>Height(a,b) is >3 and <30 && Level(a,b) &&
                        Sees(a,b,c,h=>h<-1,900,2000,4000,8000,12000) && Forecast(a,b,20000,f=>f.Storm<.40f && f.Hazard.Hurricane==0));
                    yield return Sized("size-shore-"+name,shore,Height(shore.Latitude,shore.Angle)+3,6,-1,55);
                }
                if(Wanted("size-land"))
                {
                    var hills=Scout("size-land-"+name,.35f,.7f,110,(a,b,c)=>Height(a,b) is >25 and <90 && Level(a,b) &&
                        Sees(a,b,c,h=>h>1,300,1000,2500,5000,9000) && Forecast(a,b,20000,f=>f.Storm<.40f && f.Hazard.Hurricane==0));
                    yield return Sized("size-land-"+name,hills,Height(hills.Latitude,hills.Angle)+3,6,-1,55);
                }
                if(Wanted("size-high") || Wanted("size-orbit"))
                {
                    var high=Scout("size-high-"+name,.45f,.7f,60,(a,b,c)=>Forecast(a,b,60000,f=>f.Storm<.36f && f.Hazard.Hurricane==0));
                    if(Wanted("size-high")) yield return Sized("size-high-"+name,high,20000,30,-12,58);
                    if(Wanted("size-orbit")) yield return Sized("size-orbit-"+name,high,ProximityFlight.OrbitHeight,30,-20,58);
                }
                if(Wanted("size-seam")) yield return Seam(name);
            }
            // Orbit comes last. The views from the ground expect a ship that never left.
            game.enabled=true;
            for(int world=0;world<OceanWorld.PlanetCount && Wanted("size-globe");world++)
            {
                OceanWorld.World=world;
                // Wait out the shadow of a neighbour.
                BinarySystem.Reset();
                while(SolarSystem.At(BinarySystem.Centre(world,BinarySystem.Time)+OceanWorld.RadiusOf(world)*1.2*
                    Unity.Mathematics.math.normalize(SolarSystem.Centre(BinarySystem.Time)-BinarySystem.Centre(world,BinarySystem.Time)),BinarySystem.Time).Visibility<.99f)
                    BinarySystem.Advance(3600);
                var sun=Sunlight(world);
                Station(world,Vector3.Slerp(sun,Vector3.Cross(sun,Vector3.right).normalized,.39f),6_000_000-OceanWorld.Radius);
                yield return Frames(30);
                game.enabled=false;
                var centre=Below().centre;
                game.eyes.transform.SetPositionAndRotation(centre*40,Quaternion.LookRotation(centre,Vector3.forward));
                game.eyes.fieldOfView=60;
                yield return Frames(30);
                Save("size-globe-"+OceanWorld.Name(world).ToLowerInvariant());
                game.enabled=true;
            }
            if(!Wanted("size-map")) yield break;
            Station(0,Sunlight(0),300000);
            typeof(Expedition).GetMethod("SetStation",Instance).Invoke(game,new object[]{Expedition.Station.Helm});
            game.GetComponent<Instruments>().enabled=true;
            yield return Frames(30);
            Press(Key.M);
            yield return Frames(1);
            Press();
            yield return Frames(40);
            Save("size-map");
        }

        static IEnumerator Sized(string label,Lookout at,double altitude,float up,float pitch,float fov)
        {
            // Sky asks for its own label. These come from one request each.
            sizing=label;
            yield return Sky(label,at,altitude,up,pitch,fov);
            sizing=null;
            double r=OceanWorld.Radius;
            double eye=altitude+up+OpenOcean.Draft;
            Debug.Log(FormattableString.Invariant($"LOOK {label} horizon at {Math.Sqrt(eye*(2*r+eye))*.001:F1} km, {Math.Acos(r/(r+eye))*Mathf.Rad2Deg:F2} degrees below level"));
        }
        static string sizing;

        // A coast that runs across the meridian where longitude starts again,
        // from both sides of it. The two pictures show the same ground.
        static IEnumerator Seam(string name)
        {
            double r=OceanWorld.Radius, east=0, epoch=0;
            float best=0;
            game.weather.Airflow.Seek(SkyClock,0,OceanWorld.Point(0,Math.PI));
            for(int i=-9000;i<9000;i++)
            {
                double x=i*40, latitude=x/r;
                int land=0;
                for(int j=-4;j<=4;j++) if(OceanWorld.Height(x,Math.IEEERemainder(Math.PI*r+j*250,2*Math.PI*r))>0) land++;
                float score=Mathf.Min(land,9-land);
                if(score<=best || game.weather.Airflow.Front(latitude,Math.PI).Storm>.35f) continue;
                best=score;
                east=x;
            }
            for(int i=0;i<200;i++)
            {
                epoch=i*SolarSystem.Period/200;
                var light=SolarSystem.Surface(OceanWorld.World,east/r,Math.PI,0,epoch);
                if(light.Direction.y is >.5f and <.8f && light.Visibility>.99f) break;
            }
            for(int side=-1;side<=1;side+=2)
            {
                var at=new Lookout { Latitude=east/r, Angle=side*(Math.PI-60/r), Epoch=epoch, Bearing=side>0?0:Mathf.PI };
                yield return Sized($"size-seam-{name}-{(side>0?"east":"west")}",at,900,30,-50,70);
            }
            Debug.Log(FormattableString.Invariant($"LOOK size-seam-{name} at {east:F0} m, height {OceanWorld.Height(east,Math.PI*r):F3} and {OceanWorld.Height(east,-Math.PI*r):F3} m"));
        }
    }
}
