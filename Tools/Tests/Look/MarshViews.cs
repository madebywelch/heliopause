using System;
using System.Collections;
using System.Collections.Generic;
using System.Linq;
using UnityEngine;

namespace Heliopause
{
    public static partial class LookViews
    {
        // A wild Riftstalker on her own round comes past foraging Thimblebacks. Nobody is
        // placed. First somebody stands fifteen metres off for a quarter of an hour, and
        // marsh-hunt.txt gets a line for every twentieth of a second of each hunt: who looks
        // up, who calls, who runs and how far she still is. Then he crouches beside the pair
        // that she went for and the same hour is filmed. MarshPair in MarshChecks.cs finds
        // such places, HELIOPAUSE_BANK=herd,east,north,start tries another one.
        [LookView("marsh-hunt")]
        static IEnumerator MarshHunt(Vector3 spot,Vector3 light)
        {
            deadline+=900;
            var place=(Environment.GetEnvironmentVariable("HELIOPAUSE_BANK") is {Length:>0} asked?asked:"719617728,518733.5,2811592.8,540").Split(',')
                .Select(x=>double.Parse(x,System.Globalization.CultureInfo.InvariantCulture)).ToArray();
            const float step=.05f;
            OceanWorld.World=0;
            Helmet(false);
            LifeAtlas.Forget();
            LifeAtlas.Survey(LifeAtlas.DemeOf((uint)place[0]));
            var home=LifeAtlas.Home((uint)place[0]);
            var den=home.summer.sites[HerdHome.Bed];
            var away=new Vector2((float)(place[1]-den.East),(float)(place[2]-den.North)).normalized;
            var plants=game.weather.GetComponent<FloraField>();
            var lines=new List<string>();
            FaunaField field=null;
            double east=0,north=0;
            float tall=1.65f;
            Vector3 On(double e,double n,float up) => Place(e,n,(OceanWorld.TryFloor(e,n,out float y)?y:OceanWorld.IntactHeight(e,n))+up);
            void Sit() => game.transform.position=On(east,north,0);
            IEnumerator Arrive(double e,double n,double toEast,double toNorth,double time,bool low)
            {
                field?.Dispose();
                var w=new Watch{home=home,time=time,east=e,north=n,toEast=toEast,toNorth=toNorth,
                    ground=OceanWorld.IntactHeight(e,n),aim=OceanWorld.IntactHeight(toEast,toNorth)};
                yield return Attend(w,1);
                (east,north,tall)=(e,n,low?1.05f:1.65f);
                Call(game,"SetStation",Expedition.Station.Walking);
                typeof(Footing).GetField("stance",Instance).SetValue(game.Feet,low?1f:0f);
                BinarySystem.Reset(time);
                field=new FaunaField(game);
            }
            bool Hunter(out FaunaContact she)
            {
                she=default;
                for(int i=0;i<field.Count;i++) if(field[i].Predator && field[i].Maturity>=1) she=field[i];
                return she.Id!=0;
            }
            bool Forager(uint id,out FaunaContact found)
            {
                found=default;
                foreach(ref readonly var p in field.Foragers) if(p.Id==id) found=p;
                return id!=0 && found.Id!=0;
            }
            float Gap(in FaunaContact a,in FaunaContact b) => new Vector2((float)(a.East-b.East),(float)(a.North-b.North)).magnitude;
            float Nearest(in FaunaContact she,out FaunaContact prey)
            {
                prey=default;
                float best=float.MaxValue;
                foreach(ref readonly var p in field.Foragers)
                {
                    if(p.Id==0 || !p.Exposed) continue;
                    float d=Gap(in p,in she);
                    if(d<best) (best,prey)=(d,p);
                }
                return best;
            }
            void Note(in FaunaContact she,uint nest,string label)
            {
                string line=FormattableString.Invariant($"{label} {BinarySystem.Time:F2} {she.Hunt} {she.Speed:F1} m/s hunger {she.Hunger:F2} caught {field.PredationCount}");
                foreach(ref readonly var p in field.Foragers)
                    if(p.Id!=0 && p.Herd==nest) line+=FormattableString.Invariant($" | {(p.Id==she.Quarry?"quarry":"mate")} {Gap(in p,in she):F1} m {p.Act} look {p.Vigilance:F2}{(p.Alarm>0?" CALLS":"")}{(p.Running?" RUNS":"")}{(p.Exposed?"":" at home")}");
                lines.Add(line);
            }
            // Where every hunt of a quarter of an hour begins.
            yield return Arrive(place[1]+away.x*15,place[2]+away.y*15,place[1],place[2],place[3],false);
            // The camera is set by hand, so his own suit would stand before it.
            var suit=game.GetComponentsInChildren<Renderer>().Where(r=>r.enabled).ToArray();
            foreach(var part in suit) part.enabled=false;
            var hunts=new List<(double time,FaunaContact prey,double fromEast,double fromNorth)>();
            uint nest=0;
            int tail=0;
            for(int i=0;i<900/step;i++)
            {
                BinarySystem.Advance(step);
                if(i%200==0) { Sit(); game.weather.Simulate(game,step); }
                field.Tick(step,false);
                if(i%400==0) yield return Frames(1);
                if(!Hunter(out var she)) continue;
                if(tail==0 && Forager(she.Quarry,out var prey))
                {
                    hunts.Add((BinarySystem.Time,prey,she.East,she.North));
                    lines.Add(FormattableString.Invariant($"hunt {hunts.Count} of nest {prey.Herd} at {prey.East:F2},{prey.North:F2} from {she.East:F2},{she.North:F2}"));
                    nest=prey.Herd;
                    tail=20;
                }
                if(tail==0) continue;
                Note(in she,nest,"scout");
                if(she.Quarry==0 || she.Hunt==HuntPhase.Feeding) tail--;
            }
            lines.Add($"{field.AttemptCount} attempts, {field.PredationCount} caught");
            Debug.Log($"LOOK marsh-hunt scouted {hunts.Count} hunts for foragers, {field.PredationCount} caught");
            void Write() => System.IO.File.WriteAllLines(System.IO.Path.Combine(Folder,"marsh-hunt.txt"),lines);
            Write();
            if(hunts.Count==0) throw new InvalidOperationException("No hunt in fifteen minutes.");
            foreach(var (time,first,fromEast,fromNorth) in hunts.Take(1))
            foreach(float far in new[]{4f,8f,12f})
            {
                // Beside her way in, where the fewest plants stand before the pair.
                var way=new Vector2((float)(fromEast-first.East),(float)(fromNorth-first.North)).normalized;
                double e=0,n=0;
                float best=float.MinValue;
                for(int k=0;k<24;k++)
                {
                    float a=k*Mathf.PI/12;
                    var d=new Vector2(Mathf.Sin(a),Mathf.Cos(a));
                    double x=first.East+d.x*far,z=first.North+d.y*far;
                    float along=Vector2.Dot(d,way);
                    if(along>.35f || along<-.8f || !OceanWorld.TryFloor(x,z,out _) || OceanWorld.OverlapsRock(x,z,.6f)) continue;
                    var from=On(x,z,1.05f);
                    var to=On(first.East,first.North,.12f)-from;
                    float score=-Mathf.Abs(along);
                    if(plants.Identify(new Ray(from,to.normalized),to.magnitude-.3f,out _,out _,out _)) score-=2;
                    if(score>best) (best,e,n)=(score,x,z);
                }
                if(best==float.MinValue) continue;
                yield return Arrive(e,n,first.East,first.North,place[3],true);
                var eye=game.eyes.transform;
                var bank=On(first.East,first.North,.1f);
                void Look(float fov)
                {
                    Sit();
                    var from=On(east,north,tall);
                    var target=fov<50?bank:Vector3.Lerp(bank,On(fromEast,fromNorth,.6f),.25f);
                    eye.SetPositionAndRotation(from,Quaternion.LookRotation(target-from));
                    game.eyes.fieldOfView=fov;
                }
                bool rolling=false,hunted=false;
                float nearest=float.MaxValue;
                Sheet wide=null,near=null;
                int shots=0,after=0;
                string before="",label=FormattableString.Invariant($"marsh-hunt-{hunts.FindIndex(h=>h.time==time)+1}-{far:F0}m");
                float close=2*Mathf.Atan(.75f/far)*Mathf.Rad2Deg;
                for(int i=0;i<(time-place[3]+30)/step && shots<60 && after<12;i++)
                {
                    BinarySystem.Advance(step);
                    if(!rolling)
                    {
                        if(i%200==0) { Sit(); game.weather.Simulate(game,step); }
                        field.Tick(step,false);
                        if(i%400==0) yield return Frames(1);
                        if(!Hunter(out var comes) || comes.Hunger<.55f) continue;
                        float gap=Nearest(in comes,out _);
                        nearest=Mathf.Min(nearest,gap);
                        if(gap>12 || BinarySystem.Time<time-12) continue;
                        rolling=true;
                        (wide,near)=(new(60,6),new(60,6));
                        for(int k=0;k<40;k++)
                        {
                            Look(60);
                            BinarySystem.Advance(1/4000d);
                            game.weather.Simulate(game,1f/4000);
                            field.Tick(1f/4000);
                            yield return Frames(1);
                        }
                        while(UnityEditor.ShaderUtil.anythingCompiling) yield return Frames(1);
                        continue;
                    }
                    game.weather.Simulate(game,step);
                    Look(60);
                    field.Tick(step);
                    if(!Hunter(out var she)) break;
                    if(!hunted && Forager(she.Quarry,out var prey))
                    {
                        hunted=true;
                        nest=prey.Herd;
                        bank=On(prey.East,prey.North,.1f);
                    }
                    if(!hunted) { if(Nearest(in she,out var next)<99) nest=next.Herd; else if(i%10==0) lines.Add("nobody is out"); }
                    Note(in she,nest,label);
                    if(hunted && (she.Quarry==0 || she.Hunt==HuntPhase.Feeding)) after++;
                    yield return Frames(1);
                    if(!hunted && i%10!=0) continue;
                    wide.Add();
                    string line=lines[^1],state=she.Hunt+(line.Contains("CALLS")?" call":"")+(line.Contains("RUNS")?" run":"");
                    if(hunted && state!=before) Save($"{label}-{shots:00}");
                    before=state;
                    // The same moment from the same place, looking closer.
                    Look(close);
                    field.Tick(0);
                    yield return Frames(1);
                    near.Add();
                    shots++;
                }
                Debug.Log(FormattableString.Invariant($"LOOK {label} from {east:F2},{north:F2} {(rolling?"she came":"she stayed away")}, at {nearest:F1} m from one, {(hunted?"hunted":"did not hunt")}, {field.PredationCount} caught, outside {game.Outside}, crouched {game.Feet.Crouched}, best {best:F2}"));
                Write();
                if(!hunted) continue;
                wide.Write(label+"-sheet");
                near.Write(label+"-sheet-close");
                break;
            }
            field.Dispose();
            foreach(var part in suit) if(part) part.enabled=true;
            game.enabled=true;
        }
    }
}
