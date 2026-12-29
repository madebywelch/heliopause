using System;
using System.Collections;
using UnityEngine;
using UnityEngine.InputSystem;

namespace Heliopause
{
    public static partial class FreightChecks
    {
        const float Stature=1.76f;

        static void WadingSuit()
        {
            float low=float.PositiveInfinity,high=0;
            for(int world=0;world<OceanWorld.PlanetCount;world++)
            {
                float g=(float)(OceanWorld.Mu(world)/(OceanWorld.RadiusOf(world)*OceanWorld.RadiusOf(world)));
                (low,high)=(Mathf.Min(low,g),Mathf.Max(high,g));
            }
            foreach(float g in new[]{low,high})
            foreach(bool fast in new[]{false,true})
            {
                float dry=fast?5.52f:2.65f, last=dry;
                Require(Wading.Pace(dry,0,Stature,0,g,fast)==dry && Wading.Pace(dry,.10f,Stature,0,g,fast)==dry,
                    "ankle deep water does not slow a stride");
                bool slower=true;
                for(float d=.02f;d<.95f;d+=.02f)
                {
                    float pace=Wading.Pace(dry,d,Stature,0,g,fast);
                    slower&=pace<=last+.0001f;
                    last=pace;
                }
                Require(slower && last is >.5f and <1.6f,$"each step deeper is slower, {last:F2} m/s at the waist");
                Require(Wading.Pace(dry,3,Stature,0,g,fast)>.3f,"boots still make way along the bottom");
            }
            Require(Wading.Pace(5.52f,.95f,Stature,0,low,true)<Wading.Pace(5.52f,.95f,Stature,0,high,true),
                "a lighter world gives boots less to push with");

            float sunk=Wading.Load(3,Stature,0), full=Wading.Load(3,Stature,1);
            Require(sunk is >1 and <8 && full< -5,$"a sealed suit weighs {sunk:F1} kg under water and floats with {-full:F1} kg once filled");
            foreach(float g in new[]{low,high})
            foreach(float dt in new[]{1f/144,1f/30,.1f})
            {
                // Sink from the surface to a bed at six metres, then fill the suit.
                float speed=-6,depth=1,peak=0;
                for(float t=0;t<40;t+=dt)
                {
                    speed=Wading.Rise(speed,depth,Stature,0,g,0,dt);
                    if(t>8) peak=Mathf.Max(peak,-speed);
                    depth=Mathf.Clamp(depth-speed*dt,0,6);
                }
                Require(peak is >.05f and <.5f,$"it settles at {peak:F2} m/s, {1/dt:F0} Hz");
                float over=9;
                for(float t=0;t<120;t+=dt)
                {
                    speed=Wading.Rise(speed,depth,Stature,1,g,0,dt);
                    depth-=speed*dt;
                    if(t<80) over=Mathf.Min(over,depth);
                }
                Require(depth is >1.35f and <1.70f && Mathf.Abs(speed)<.03f && over>.9f,
                    $"a filled suit floats with the glass out, {depth:F2} m deep, bobbing to {over:F2} m, {1/dt:F0} Hz");
            }
            Require(Wading.Swept(1,.3f,Wading.Load(.3f,Stature,0),high)<.12f && Wading.Swept(1,3,sunk,high)>.8f,
                "boots hold in a shallow current and drift once the water carries them");
            // Nobody may be carried off with the keys held down, in any sea there is.
            float strongest=0;
            var spots=new System.Random(5);
            for(int world=0;world<OceanWorld.PlanetCount;world++)
                for(int k=0;k<4000;k++)
                    strongest=Mathf.Max(strongest,OceanCurrent.Sample(world,System.Math.Asin(2*spots.NextDouble()-1),6.28*spots.NextDouble(),0).magnitude);
            foreach(bool fast in new[]{false,true})
            {
                float pace=Wading.Swim(fast), against=pace-Wading.Carried(Vector3.right*(strongest+1.6f),pace).magnitude;
                Require(strongest>.5f && against>.5f,$"a swimmer who makes {pace:F2} m/s still makes {against:F2} against a current of {strongest:F2}");
            }
            var wader=new WaterGuard();
            Require(!wader.Step(.5f) && wader.Step(1.2f) && wader.Step(.4f) && !wader.Step(.05f) && !wader.Step(.5f),
                "the visor shuts in deep water and stays shut until the swimmer is ashore");
            Require(Wading.Breath(0,high,60)==1 && Wading.Breath(20,high,60)>Wading.Breath(20,low,60) && Wading.Breath(20,high,60)<2.5f,
                "depth and gravity cost air without emptying the bottle");
            var line=new Tideline();
            line.Follow(1.2f,.1f);
            line.Follow(0,20);
            Require(line.Height is >.6f and <1.1f,"a dipped suit is still wet a third of a minute later");
            line.Follow(0,120);
            Require(line.Height==0,"and dries");
        }

        // In the water beside a floating ship. The ship drifts with the wind and
        // rolls in the swell, and the swimmer has to do neither.
        static IEnumerator WadingSea()
        {
            double R=OceanWorld.Radius;
            Sit();
            yield return null;
            double east=0,north=0;
            var random=new System.Random(5);
            OceanWorld.World=0;
            float bed=0;
            while(bed is >-12 or <-40)
            {
                (east,north)=((random.NextDouble()-.5)*R,(random.NextDouble()-.5)*R);
                bed=OceanWorld.Height(east,north);
            }
            // A trike that stands ashore stays there when the ship is suddenly at sea.
            var ashore=game.Trike;
            for(int i=0;i<60 && ashore.Left==null;i++)
                if(ashore.Park(new Vector3((i%2==0?1:-1)*(9+2.5f*(i/10)),0,-4+(i/2%5-2)*3),20)) typeof(Vehicle).GetMethod("Leave",Inner).Invoke(ashore,null);
            Require(ashore.Left!=null,"the trike stands on its own beside the ship");
            // At once, while it still looks out for a ship that comes down on it.
            var stood=ashore.Left.Value;
            Set("InOrbit",false);
            game.Local.ManualEntry(east/R,north/R,.4,Vector3.down*.4f);
            game.StopTurn(Quaternion.identity);
            game.weather.DebugPanel.Set(game,WeatherPreset.Clear);
            Input(default,Key.C);
            for(int i=0;i<900 && !game.Afloat;i++) yield return null;
            Input();
            for(int i=0;i<90;i++) yield return null;
            Require(game.Afloat,"the ship floats");
            Require(Apart(stood,ashore.Left.Value)<.05f,$"and the trike still stands ashore, moved {Apart(stood,ashore.Left.Value):F2} m");
            typeof(Expedition).GetProperty("Seat").SetValue(game,Expedition.Station.Walking);
            Stand(new(12,-1.2f,-3.3f));
            (double e,double n) Place(Vector3 p) { p=game.Rotation*p; return (game.Latitude*R+p.x,game.SurfaceAngle*R+p.z); }
            Input(default,Key.Space);
            yield return new WaitForSeconds(4);
            var (ship,suit)=(Place(Vector3.zero),Place(game.transform.position));
            float high=-9,low=9,seconds=Time.time;
            for(int i=0;i<300;i++)
            {
                yield return null;
                float eye=-game.Waters.Eye;
                (high,low)=(Mathf.Max(high,eye),Mathf.Min(low,eye));
            }
            seconds=Time.time-seconds;
            Require(game.Outside && game.Feet.Swimming && low>-.7f && high<1.2f,$"a filled suit floats beside it, the eyes {low:F2} to {high:F2} m over the waves");
            var (shipNow,suitNow)=(Place(Vector3.zero),Place(game.transform.position));
            var current=Wading.Carried(OceanCurrent.Sample(0,game.Latitude,game.SurfaceAngle,game.weather.Airflow.SeaTime),Wading.Swim(false))*seconds;
            float strayed=new Vector2((float)(suitNow.e-suit.e)-current.x,(float)(suitNow.n-suit.n)-current.z).magnitude,
                drifted=new Vector2((float)(shipNow.e-ship.e),(float)(shipNow.n-ship.n)).magnitude;
            Require(strayed<3,$"the current carries it and not the ship, {strayed:F1} m from there after the ship went {drifted:F1} m");
            float Level() => game.Local.Position.y+(game.Rotation*game.transform.position).y;
            float from=Level(), under=-9;
            Input(default,Key.LeftCtrl);
            for(float start=Time.time;Time.time-start<6;) { yield return null; under=Mathf.Max(under,game.Waters.Eye); }
            Require(from-Level()>1.5f && under>.2f,$"the crouch key takes a swimmer down, {from-Level():F1} m in 6 s, the eyes up to {under:F1} m under the waves");
            Input();
            var entry=game.Hull.Entry;
            Stand(new(entry.Out*(entry.Seal+1.5f),-1.2f,entry.Z));
            yield return null;
            yield return null;
            Require(game.Outside && game.Prompt.Contains("Open hatch"),"a swimmer can reach the Dray hatch");
            yield return Tap(Key.E);
            for(int i=0;i<200 && !game.steps.LadderReady;i++) yield return null;
            Require(game.steps.LadderReady,"the ladder drops into the water");
            var ladder=game.steps.Rungs();
            var foot=ladder.Treads[0]+ladder.Out*.4f;
            Stand(new(foot.x,-1.2f,foot.z));
            yield return Aim(ladder.Edge);
            Input(default,Key.W);
            for(int i=0;i<200 && (game.Outside || game.Feet.OnRungs);i++) yield return null;
            Input();
            Require(!game.Outside && !game.Feet.OnRungs && game.Afloat && !game.Lost,"the swimmer climbs back into the floating Dray");
            Sit();
            yield return null;
        }

        static void WadingMarks()
        {
            // An ordinary wave covers a print in the wash for three seconds of
            // eight. Return the waves it takes to clear it.
            static int Waves(float dt)
            {
                float life=1;
                for(int wave=1;wave<60;wave++)
                    for(float t=0;t<8;t+=dt)
                        if((life-=dt*Scour.Rate(t<3 ? -.03f : .03f))<=0) return wave;
                return 60;
            }
            Require(Waves(.25f) is >1 and <5 && Waves(1)==Waves(.05f),$"the sea clears a boot print in {Waves(.25f)} waves, however often it is asked");
            Require(Scour.Rate(.06f)==0 && Scour.Rate(1)==0 && Scour.Rate(.01f) is >0 and <.02f,"sand above the wash keeps its prints and sand beside it slumps slowly");
            var sand=new GroundBed(0,0,1,.68f,0);
            Require(sand.Give>.7f && sand.Crisp>.6f,"wet beach sand takes a deep, clean tread");
        }

        static void WadingTrike()
        {
            float last=1;
            bool lighter=true;
            for(float d=0;d<2;d+=.05f)
            {
                float load=Wading.TrikeLoad(d,414);
                lighter&=load<=last+.0001f && load>=.12f;
                last=load;
            }
            Require(lighter,"the wheels get lighter with depth and never quite float");
            foreach(var spec in new[]{VehicleSpec.Trike,VehicleSpec.Drover})
            {
                float full=spec.Kilograms(TrikeTether.Capacity,CellLedger.Bays)+spec.RiderKg;
                var works=new TrikeFlood();
                for(int i=0;i<600*60;i++) works.Step(.45f,1.8f,1f/60,spec);
                Require(works.State==TrikeFlood.Stage.Dry && Wading.TrikeLoad(1.2f,full,spec) is >.2f and <.65f && Wading.TrikeDrag(.9f,full,spec)>Wading.TrikeDrag(.3f,full,spec) &&
                    Wading.Shove(0,1.8f,spec)==spec.Drive.Push && Wading.Shove(1.8f,1.8f,spec)<.6f*spec.Drive.Push,$"the {spec.Name} fords its hubs and grows light and slow in deep water");
                int seconds=0;
                for(;seconds<120 && works.State<TrikeFlood.Stage.Dead;seconds++) for(int i=0;i<60;i++) works.Step(1.1f,1.8f,1f/60,spec);
                Require(seconds is >45 and <90 && works.Shorted,$"the {spec.Name} drowns after {seconds} s under 1.1 m");
            }
            Require(Wading.TrikeLoad(.29f,414)>.75f && Wading.TrikeLoad(1.2f,414)<.6f,"most of the grip is left at the hubs");

            // Level road, full throttle, at a fixed depth.
            float Cruise(float depth)
            {
                float v=0,drag=Wading.TrikeDrag(depth,414),load=Wading.TrikeLoad(depth,414);
                for(int i=0;i<4000;i++)
                {
                    v=CargoTrike.Roll(v,-drag*v*v,1.5f*load,false,.01f);
                    v=Mathf.MoveTowards(v,9,4.2f*load*.01f);
                }
                return v;
            }
            Require(Cruise(.05f)>6 && Cruise(.29f) is >2.5f and <6 && Cruise(.9f)<2.5f,
                $"splash {Cruise(.05f):F1}, hub deep {Cruise(.29f):F1} and saddle deep {Cruise(.9f):F1} m/s");

            foreach(float g in new[]{.8f,1.9f})
            {
                bool harder=true;
                for(float d=0;d<2;d+=.05f) harder&=Wading.Shove(d+.05f,g)<=Wading.Shove(d,g)+.03f;
                Require(harder && Wading.Shove(0,g)==.85f && Wading.Shove(1.8f,g) is >.2f and <.5f,
                    $"a dead trike is pushed at {Wading.Shove(.5f,g):F2} m/s with its wheels under and {Wading.Shove(1.8f,g):F2} m/s on the bottom");
            }

            static TrikeFlood Under(TrikeFlood f,float depth,float seconds,float g=1.8f,float dt=1f/60)
            {
                for(float t=0;t<seconds;t+=dt) f.Step(depth,g,dt);
                return f;
            }
            static float Until(float depth,TrikeFlood.Stage stage,float g,float dt)
            {
                var f=new TrikeFlood();
                float t=0;
                for(;t<600 && f.State<stage;t+=dt) f.Step(depth,g,dt);
                return t;
            }
            Require(Under(default,.45f,600).State==TrikeFlood.Stage.Dry,"ten minutes over the hubs do no harm");
            float slow=Until(1.1f,TrikeFlood.Stage.Tripped,1.8f,1f/20), quick=Until(1.1f,TrikeFlood.Stage.Tripped,1.8f,1f/144);
            Require(Mathf.Abs(slow-quick)<.12f && slow is >5 and <30,$"{slow:F1} s of warning before the motors trip, at any frame rate");
            Require(Until(1.1f,TrikeFlood.Stage.Tripped,low(),.02f)>slow,"water pushes in more slowly where it weighs less");
            static float low() => .9f;
            var saved=Under(default,1.1f,slow*.6f);
            Require(saved.State==TrikeFlood.Stage.Leaking && saved.Runs,"motors still turn while they leak");
            Require(Under(saved,0,TrikeFlood.Drain+1).State==TrikeFlood.Stage.Dry,"driving out in time needs no repair");
            var tripped=Under(default,1.1f,slow+2);
            Require(tripped.State==TrikeFlood.Stage.Tripped && !tripped.Runs && Under(tripped,0,TrikeFlood.Drain+1).State==TrikeFlood.Stage.Dry,
                "tripped motors come back once they have drained");
            var dead=Under(tripped,1.1f,TrikeFlood.Ruin+1);
            Require(dead.State==TrikeFlood.Stage.Dead && dead.Shorted && !dead.Mend(),"a drowned trike cannot be mended where it lies");
            dead=Under(dead,0,TrikeFlood.Drain+1);
            Require(dead.State==TrikeFlood.Stage.Dead && dead.Drained && dead.Mend() && dead.State==TrikeFlood.Stage.Dry && dead.Runs,
                "drained and reset it runs again");
            Require(TrikeFlood.Flicker(TrikeFlood.Stage.Dry,3)==1 && TrikeFlood.Flicker(TrikeFlood.Stage.Dead,3)==0 &&
                TrikeFlood.Flicker(TrikeFlood.Stage.Leaking,71.25)==TrikeFlood.Flicker(TrikeFlood.Stage.Leaking,71.25),
                "every observer sees the lamp falter alike");
            var record=JsonUtility.FromJson<TrikeRecord>(JsonUtility.ToJson(new TrikeRecord { Present=true, Electric=true, Drowned=true }));
            Require(record.Drowned && record.Valid(VehicleHold.Freighter) && !new TrikeRecord { Drowned=true }.Valid(VehicleHold.Freighter),"a dead trike is still dead after a restart");
        }
    }
}
