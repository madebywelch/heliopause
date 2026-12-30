using System;
using System.Collections;
using UnityEngine;

namespace Heliopause
{
    public sealed partial class CrewSession
    {
        // Set the departure weather before the guest receives CrewWelcome.
        internal void SetWeatherOffset(double lead) => weatherLead=lead;
    }

    public sealed partial class TwoPilots
    {
        // MeadowViews, herd seed 722. Keep both hulls off the flowers.
        const int WickX=-9945,WickZ=-4637;
        const int East=(WickX*2+1)*4,North=(WickZ*2+1)*4;

        IEnumerator WickPair()
        {
            Verify(SystemInfo.supportsInstancing,"live Wickwing drawing");
            if(!IsHost)
            {
                Tell("ready","");
                yield return Wait("host already flying",()=>Said("flight",true)!=null,240);
            }
            yield return Connect();
            if(!IsHost) Report($"joined {BinarySystem.Time-Numbers(Said("flight",true))[0]:F3}s after takeoff");
            yield return Wait("landed",()=>!game.Boarding && crew.Me.Frame.Landed,120);
            var field=game.weather.GetComponent<FloraField>();
            var patch=new Knotbloom.Patch();
            var indices=new int[WickFlight.Slots];
            int count=0;
            double lat=East/OceanWorld.Radius,lon=North/OceanWorld.Radius;
            LandingSite site=default;
            for(int d=32;d<220 && !site.Valid;d+=4)
            for(int dz=-24;dz<=24;dz+=4)
            {
                int x=East+(IsHost?-d:d),z=North+dz;
                if(OceanWorld.Height(x,z)>2 && LandingSite.Survey(0,x,z,OceanWorld.Height(x,z),out site,out _)) break;
            }
            Verify(site.Valid,"pasture berth");
            game.Local.Park(site);
            game.StopTurn(site.Pose);
            yield return null;
            yield return StandAt(East+(IsHost?-5:5),North);
            yield return Wait("flower pairs",()=>{
                field.Flowers(WickX,WickZ,BinarySystem.Time,patch);
                count=WickFlight.Pairs(patch,indices);
                return count>=2;
            },60);
            Report($"flowers {patch.Flowers.Count}, pairs {count}, key {patch.Key}");
            if(IsHost)
            {
                yield return Wait("guest waiting at title",()=>Said("ready",false)!=null,120);
                double dusk=BinarySystem.Time;
                float Sun(double t) => SolarSystem.Surface(0,lat,lon,5,t).Direction.y;
                while(dusk<BinarySystem.Time+SolarSystem.DayOf(0)*1.2 && !(Sun(dusk)>=.25f && Sun(dusk+300)<.25f)) dusk+=300;
                field.Flowers(WickX,WickZ,dusk,patch);
                double first=WickFlight.Start(patch,0,count);
                if(first<dusk) first+=Knotbloom.Patch.Seconds;
                double next=0;
                int selected=0;
                var air=game.weather.Airflow;
                bool Calm(double t)
                {
                    for(int dt=0;dt<=12;dt+=6)
                        if(air.Forecast(lat,lon,(float)(t+dt-air.Seconds)).Wind.magnitude>6) return false;
                    return true;
                }
                // A gust can rule out the following slot. Try the other pairs
                // in this round before moving the forecast on.
                int lead=0;
                for(;lead<7*86400;lead++)
                {
                    if(!Calm(first+lead)) continue;
                    for(int i=1;i<count;i++)
                    {
                        next=first+WickFlight.Start(patch,i,count)-WickFlight.Start(patch,0,count);
                        if(next-first>150 || !Calm(next+lead)) continue;
                        selected=i;
                        break;
                    }
                    if(selected!=0) break;
                }
                Verify(selected!=0,"two calm slots");
                crew.SetWeatherOffset(lead);
                Report($"dusk {first} and {next}, weather lead {lead}, sun {Sun(first)}");
                Later(first-4-BinarySystem.Time);
                float starter=OceanWorld.Hash(patch.Key+(uint)indices[0]);
                yield return Wait("live first flight",()=>BinarySystem.Time>=first && game.Fauna.WickEyes.Exists(p=>p.seed==starter),16);
                Tell("flight",Numbers(first,next,selected));
                Report("guest called during first flight");
            }
            var times=Numbers(Said("flight",true));
            Report($"since takeoff {BinarySystem.Time-times[0]:F3}s");
            double start=times[1];
            yield return Wait("second flight",()=>BinarySystem.Time>=start+5,180);
            field.Flowers(WickX,WickZ,BinarySystem.Time,patch);
            count=WickFlight.Pairs(patch,indices);
            int pair=(int)times[2];
            Verify(pair<count && WickFlight.Start(patch,pair,count)==start,"same second slot");
            int index=indices[pair];
            float seed=OceanWorld.Hash(patch.Key+(uint)index);
            string sites=string.Join(",",patch.Flowers.ConvertAll(f=>$"{f.site}/{f.family}/{f.east:R}/{f.north:R}/{f.height:R}"));
            Tell("flowers",sites);
            Report($"pair {index} sites {patch.Flowers[index].site},{patch.Flowers[index+1].site}, wind {game.weather.Airflow.Forecast(lat,lon,(float)(start-BinarySystem.Time)).Wind}");
            // Interpolate two actual draw samples to the same pollen-carrying midpoint.
            double prior=0;
            Vector3 from=default;
            Quaternion turn=default;
            while(BinarySystem.Time<start+7)
            {
                double t=BinarySystem.Time-start;
                var p=game.Fauna.WickEyes.Find(w=>w.seed==seed);
                if(p.stroke>0 && p.pollen==1)
                {
                    var at=game.Rotation*p.at+new Vector3((float)(game.Latitude*OceanWorld.Radius-East),
                        game.Local.Position.y,(float)(game.SurfaceAngle*OceanWorld.Radius-North));
                    var rotation=game.Rotation*p.turn;
                    if(t>=6 && prior>0 && prior<6)
                    {
                        float u=(float)((6-prior)/(t-prior));
                        var point=Vector3.Lerp(from,at,u);
                        var q=Quaternion.Slerp(turn,rotation,u);
                        // As in Crowd, advance the frame epoch to the sampling instant.
                        double offset=BinarySystem.Time+Time.realtimeSinceStartupAsDouble-Time.unscaledTimeAsDouble-CrewTransport.Now;
                        Tell("pose",Numbers(offset,point.x,point.y,point.z,q.x,q.y,q.z,q.w));
                        Report($"sample {prior:F4}..{t:F4}, position {point:F5}");
                        break;
                    }
                    (prior,from,turn)=(t,at,rotation);
                }
                yield return null;
            }
            yield return Sync("sampled");
            Verify(sites==Said("flowers",!IsHost),"same flowers and roots");
            double[] Pose(bool host)=>Numbers(Said("pose",host)??throw new InvalidOperationException("missing live midpoint, host="+host));
            var a=Pose(true);
            var b=Pose(false);
            Vector3 Point(double[] v)=>new((float)v[1],(float)v[2],(float)v[3]);
            Quaternion Facing(double[] v)=>new((float)v[4],(float)v[5],(float)v[6],(float)v[7]);
            double skew=(b[0]-a[0])*1000;
            float mm=Vector3.Distance(Point(a),Point(b))*1000;
            float degrees=Quaternion.Angle(Facing(a),Facing(b));
            Report($"guest minus host {skew:F3} ms, midpoint error {mm:F3} mm, turn {degrees:F3} degrees");
            Verify(Math.Abs(skew)<20 && mm<10 && degrees<1,"shared clock and flight");
            yield return Sync("wick-done");
            finished=true;
            Debug.Log("CREW DONE "+Role);
            Application.Quit(0);
        }
    }
}
