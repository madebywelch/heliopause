#if UNITY_EDITOR
using System;
using System.Collections;
using System.Collections.Generic;
using System.Linq;
using UnityEngine;
using Object=UnityEngine.Object;

namespace Heliopause
{
    // Installed only in the disposable project. Position a known family
    // on walkable ground, then use the normal field tick for all decisions,
    // pursuit, contact, carcass creation, eating and cooldowns.
    public sealed partial class FaunaField
    {
        internal (uint hunter,uint target,uint relative) Encounter(bool companion)
        {
            Tick(0,false);
            // Send the wild herds back to the script and keep them there. Other
            // populations can still stream in, so follow the three IDs.
            for(int i=0;i<25;i++) Tick(.05f,false);
            Only(Array.Empty<uint>());
            // The oldest or the youngest grown animal of a herd that only this test knows.
            uint Place(uint family,int species,bool eldest,double x,double z)
            {
                var chosen=default(FaunaContact);
                double now=BinarySystem.Time;
                for(int seat=0;seat<FaunaPopulation.Seats(species);seat++)
                {
                    var p=new FaunaContact{Herd=family,Seat=(byte)seat,Species=species};
                    if(!FaunaPopulation.Profile(ref p,now) || p.Maturity<1 || chosen.Id!=0 && p.AgeYears>chosen.AgeYears!=eldest) continue;
                    chosen=p;
                }
                if(chosen.Id==0 || !Support(x,z,out var y,out var normal) || Blocked(x,z,y,chosen.Scale))
                    throw new InvalidOperationException($"Unusable encounter ground at {x:F2}, {z:F2}");
                if(chosen.Predator) { chosen.Hunger=.96f; chosen.Stamina=1; }
                Introduce(chosen,x,z,y,normal,0);
                return chosen.Id;
            }
            var hunter=Place(51,FaunaPopulation.Riftstalker,true,east,north+16);
            var target=Place(60,0,true,east,north+24);
            uint relative=companion?Place(60,0,false,east+10,north+32):0;
            return (hunter,target,relative);
        }
    }

    public static partial class RunChecks
    {
        [EcologyCheck]
        static IEnumerator Pasture(Expedition game)
        {
            var field=game.Fauna;
            var plants=game.weather.GetComponent<FloraField>();
            // Plants are only eaten close to the ship, so set it down beside the herd.
            foreach(var step in Visit(game,FaunaKinds.Reedhart,LifeStation.Feed,24,member:p=>p.Age==FaunaAge.Elder && p.AgeYears<.95f*p.LifespanYears)) yield return step;
            var families=new Dictionary<uint,int>();
            var watches=new Dictionary<uint,uint>();
            var ages=new HashSet<FaunaAge>();
            int predators=0;
            for(int i=0;i<field.Count;i++)
            {
                var p=field[i];
                if(p.Predator) { predators++; continue; }
                families.TryGetValue(p.Herd,out int n);
                families[p.Herd]=n+1;
                ages.Add(p.Age);
            }
            int largest=0;
            foreach(int n in families.Values) largest=Math.Max(largest,n);
            Check(largest>=6 && ages.Count>=3,
                $"streamed {families.Count} herds of up to {largest} in {ages.Count} age classes, predator count {predators}");
            bool change=false,protectedCalf=false,rest=false,observed=false;
            double x=0,z=0;
            float min=1;
            bool tasted=false;
            for(int tick=0;tick<14000;tick++)
            {
                Advance(field);
                for(int i=0;i<field.Count;i++)
                {
                    var p=field[i];
                    if(p.Predator) continue;
                    if(!float.IsFinite(p.Speed) || !float.IsFinite(p.Phase) || p.Scale<=0 ||
                        p.Sentinel && p.Age is (FaunaAge.Juvenile or FaunaAge.Adolescent))
                        throw new InvalidOperationException($"Invalid herd posture {p.Id}, {p.Age}, guard {p.Sentinel}");
                    if(p.Sentinel && p.Watching && !p.Running)
                    {
                        change|=watches.TryGetValue(p.Herd,out uint last) && p.Id!=last;
                        watches[p.Herd]=p.Id;
                    }
                    if(p.Age==FaunaAge.Elder && !p.Running && p.Rest>.75f) rest=true;
                    if(p.Age==FaunaAge.Juvenile && !p.Running)
                    {
                        int guardian=Find(field,field.Mind(i).Guardian);
                        if(guardian>=0 && field[guardian].Herd==p.Herd &&
                            field[guardian].Age is (FaunaAge.Adult or FaunaAge.Elder) &&
                            Vector3.Distance(p.Position,field[guardian].Position)<7) protectedCalf=true;
                    }
                    if(!p.Feeding || p.Graze<.80f) continue;
                    double e=p.East+p.Plant.x,n=p.North+p.Plant.y;
                    if(!plants.HasForage(in p) || !plants.SamplePlant(e,n,.01f,out _,out float remaining))
                        throw new InvalidOperationException($"{p.Name} {p.Id} feeding on {p.FeedingOn} without a root at {e:F3}, {n:F3}, tick {tick}, live {plants.HasForage(in p)}, act {p.Act} {p.ActAge:F1}, speed {p.Speed:F2}, reach {p.Plant.magnitude:F2}, {field.Mind(i).Feeding}");
                    if(remaining<min) { min=remaining; x=e; z=n; observed=true; }
                }
                if(!tasted && observed && min<.8f) { tasted=true; Clipped(); }
                if(change && protectedCalf && rest && tasted) break;
            }
            Check(change && protectedCalf && rest && tasted,$"guard shift {change}, protected calf {protectedCalf}, elder rest {rest} among {Elders(field)}");

            // While the bite is fresh.
            void Clipped()
            {
                Check(plants.CroppedPlants>0,$"muzzle contact depletes real plants to {min:P0}, {plants.CroppedPlants} stand clipped");
                Check(plants.SamplePlant(x,z,.01f,out var original,out float before) && before<1,
                    "consumed root remains visibly clipped after grazing");
                BinarySystem.Advance(180);
                plants.AdvanceForage(Step);
                for(int i=0;i<60;i++) plants.Refresh(false);
                Check(plants.SamplePlant(x,z,.01f,out var renewed,out float after) && after>before && after>.99f,
                    $"cropped root recovers from {before:P0} to {after:P0}");
                Check(renewed.Age!=original.Age && renewed.Mutation==original.Mutation,
                    "same streamed root ages without changing its inherited traits");
            }
        }

        static string Elders(FaunaField field)
        {
            var text="";
            for(int i=0;i<field.Count;i++)
                if(field[i].Age==FaunaAge.Elder) text+=$"{field[i].Name} {field[i].Act} rest {field[i].Rest:F1} up {field[i].Normal.y:F3} dry {field[i].Dry:F1}; ";
            return text==""?"no elders":text;
        }

        [EcologyCheck]
        static void Predators(Expedition game)
        {
            using(var field=new FaunaField(game))
            {
                var (hunter,last,_)=field.Encounter(false);
                for(int i=0;i<80;i++)
                {
                    Advance(field);
                    if(field[Find(field,hunter)].Quarry==last)
                        throw new InvalidOperationException("Last survivor selected as prey");
                }
                Check(Find(field,last)>=0,"a hunter spares the last member of a family");
            }
            using(var field=new FaunaField(game))
            {
                var (hunter,target,_)=field.Encounter(true);
                Advance(field);
                FaunaContact Hunter()=>field[Find(field,hunter)];
                Check(Hunter().Quarry==target && Hunter().Hunt==HuntPhase.Stalking,
                    "hungry predator singles out the exposed herbivore");
                var blind=new GameObject("Line of sight obstruction");
                try
                {
                    var start=Hunter().Position;
                    var delta=field[Find(field,target)].Position-start;
                    blind.transform.SetPositionAndRotation(start+.7f*delta,Quaternion.LookRotation(delta));
                    blind.AddComponent<BoxCollider>().size=new Vector3(45,16,.5f);
                    Physics.SyncTransforms();
                    for(int i=0;i<72;i++) Advance(field);
                    Check(Hunter().Quarry==0 && Find(field,target)>=0 && field.PredationCount==0,
                        "prey escapes when the hunter loses line of sight");
                }
                finally { Object.DestroyImmediate(blind); }
                for(int i=0;i<60;i++) Advance(field);
                Check(Hunter().Quarry==0,"hunter does not instantly reacquire escaped prey");
            }

            // Most get away. Try again, from other sides, until one does not.
            using var plain=new Plain(game,0);
            int tries=0;
            bool flee=false; // In this try or in an earlier one. The unlucky are taken where they stand
            for(;tries<30;tries++)
            {
                var field=plain.Field;
                field.Fresh();
                float angle=tries*2.4f,far=8.5f+tries%5;
                uint relative=field.Put(60,0,0,plain.East+10,plain.North+3,0,false,.5f,-1);
                uint target=field.Put(60,0,2,plain.East,plain.North,angle,false,.05f,0);
                uint hunter=field.Put(51,FaunaPopulation.Riftstalker,0,plain.East+far*Mathf.Sin(angle),plain.North+far*Mathf.Cos(angle),angle+3.14f,false,.45f,-1,hungry:true,lying:true);
                bool pursuit=false,pounce=false,ate=false,rest=false,dragged=false;
                float stamina=1,hunger=1,arc=0;
                var phase=HuntPhase.Patrolling;
                for(int i=0;i<(phase is HuntPhase.Patrolling or HuntPhase.Waiting && hunger==1?2200:5200);i++)
                {
                    Advance(field,60,51);
                    var p=field[Find(field,hunter)];
                    if(p.Hunt!=phase)
                    {
                        phase=p.Hunt;
                        if(field.PredationCount>0) Debug.Log($"ECO {i*Step:F1}s {phase}, quarry {p.Quarry}, hunger {p.Hunger:F2}, stamina {p.Stamina:F2}");
                    }
                    int victim=Find(field,p.Quarry);
                    if(victim>=0) flee|=field[victim].Running && field[victim].Speed>1;
                    pursuit|=phase==HuntPhase.Pursuing && p.Speed>1;
                    if(field.CarcassCount>0 && field.Carcass(0).Id!=target) (target,relative)=(relative,target);
                    pounce|=phase==HuntPhase.Pouncing && p.Pounce>0;
                    dragged|=phase==HuntPhase.Dragging && p.Act==FaunaAct.Drag;
                    ate|=phase==HuntPhase.Feeding && p.Quarry==target && p.Feeding && p.FeedingOn=="REEDHART";
                    rest|=ate && phase==HuntPhase.Resting && p.Rest>.7f;
                    stamina=Mathf.Min(stamina,p.Stamina);
                    hunger=Mathf.Min(hunger,p.Hunger);
                    arc=Mathf.Max(arc,p.Pounce);
                    if(pursuit && phase==HuntPhase.Retreating && field.PredationCount==0) break;
                }
                if(field.PredationCount==0) continue;
                Check(pursuit && flee && pounce && arc>.5f && stamina<.99f,
                    $"at the try number {tries+1} a pursuit {pursuit}, fleeing {flee}, pounce {arc:F2}, low stamina {stamina:F2}");
                int bodies=0;
                for(int i=0;i<field.CarcassCount;i++)
                    if(field.Carcass(i).Id==target && field.Carcass(i).Dead) bodies++;
                Check(Find(field,target)<0 && bodies==1,$"carcass count for quarry {target} is {bodies} across {field.PredationCount} hunts");
                int survivor=Find(field,relative);
                Check(survivor>=0 && field[survivor].FamilySize==1,
                    "the surviving animal retains its identity and the family count drops to one");
                Check(ate && hunger<.5f && rest,$"predator feeds {ate}, dragged it {dragged}, hunger falls to {hunger:F2}, rests {rest}");
                break;
            }
            Check(tries is >0 and <30,$"{tries} escapes before the first kill");
        }

        // Run every animal through its gaits and every change of mind.
        // Feet hold their ground, joints fold the way anatomy allows, and no
        // part of the body jumps between one frame and the next.
        [EcologyCheck]
        static void Movement(Expedition game)
        {
            for(int species=0;species<=FaunaPopulation.Riftstalker;species++) Movement(species);
        }

        static void Movement(int species)
        {
            const float dt=1f/60;
            var build=FaunaBuild.All[species];
            using var rig=new FaunaRig(build);
            rig.MeshAt(0);
            var bones=rig.Skeleton;
            Vector3 Pivot(string name) => Array.Find(bones,b=>b.Name==name).Pivot;
            string[] rows=build.Rows==3?new[]{"front","middle","rear"}:new[]{"front","rear"};
            int feet=2*build.Rows;
            FaunaContact Stand() => new() {Species=species,Id=7,Scale=1,Normal=Vector3.up,Up=Vector3.up,Forward=Vector3.forward,Travel=Vector2.up};
            foreach(float speed in new[]{.5f,1.15f,1.8f,2.6f,4.2f})
            {
                var p=Stand();
                p.Speed=speed;
                var mind=new FaunaMotion(bones,build,p.Id);
                var held=new Vector3?[feet];
                float slip=0,fold=0;
                int least=feet;
                for(int k=0;k<420;k++)
                {
                    p.AdvanceStride(dt);
                    p.Position+=p.Forward*speed*dt;
                    mind.Advance(in p,k*dt);
                    int down=0;
                    for(int i=0;i<feet;i++)
                    {
                        string leg=rows[i/2],side=(i&1)==0?"L":"R";
                        var toe=p.Position+mind.Posed(leg+"Hoof"+side,FaunaModels.Foot(species,i)+new Vector3(0,0,.05f));
                        bool loaded=FaunaModels.Cycle(in p,i,out float duty)<duty;
                        if(loaded) down++;
                        if(k>90 && loaded && held[i] is {} at) slip=Mathf.Max(slip,Vector3.Distance(at,toe));
                        held[i]=loaded?held[i]??toe:null;
                        // The fore knee folds back and the hock forward.
                        var joint=mind.Posed(leg+"Cannon"+side,Pivot(leg+"Cannon"+side));
                        var above=joint-mind.Posed(leg+"Fore"+side,Pivot(leg+"Fore"+side));
                        var below=mind.Posed(leg+"Pastern"+side,Pivot(leg+"Pastern"+side))-joint;
                        float bend=Vector3.Cross(above,below).x*(i<feet-2?1:-1);
                        fold=Mathf.Min(fold,bend);
                    }
                    if(k>90) least=Mathf.Min(least,down);
                }
                Check(slip<.004f && fold>-.02f && (speed>1.2f || least>=feet/2),
                    $"{build.Name} at {speed:F2} m/s slips {slip*1000:F1} mm with at least {least} feet down, joints bend {fold:F3} the wrong way");
            }

            var q=Stand();
            var body=new FaunaMotion(bones,build,q.Id);
            string[] watched={"head","muzzle","earL","tail4","pelvis","frontHoofL","rearHoofR","frontCannonL"};
            var last=new Vector3[watched.Length];
            float jolt=0;
            string part="";
            for(int k=0;k<60*24;k++)
            {
                // Graze, look up, bolt, pull up, lie down, rise and fall.
                float t=k*dt;
                q.Graze=Mathf.MoveTowards(q.Graze,t is >1 and <6?1:0,dt*1.4f);
                q.Vigilance=Mathf.MoveTowards(q.Vigilance,t is >6 and <10?1:0,dt*(t<10?4.2f:1.42f));
                q.Alarm=Mathf.MoveTowards(q.Alarm,t is >7 and <10?1:0,dt*(t<10?4:.7f));
                q.Attention=Mathf.MoveTowards(q.Attention,t is >6 and <10?.8f:0,dt*4);
                q.Speed=Mathf.MoveTowards(q.Speed,t is >7 and <10?4.2f:0,dt*(t<10?7.2f:2.8f));
                q.Rest=Mathf.SmoothStep(0,1,t<17?(t-13)/2.4f:1-(t-17)/1.5f);
                if(t>21) (q.Dead,q.DeathTime,q.Impact,q.Clearance)=(true,t-21,new Vector2(3,1),float.PositiveInfinity);
                q.AdvanceStride(q.Dead?0:dt);
                body.Advance(in q,t);
                for(int i=0;i<watched.Length;i++)
                {
                    var at=body.Posed(watched[i],Pivot(watched[i]));
                    if(!float.IsFinite(at.sqrMagnitude)) throw new InvalidOperationException($"{watched[i]} lost at {t:F2} s");
                    if(k>0 && Vector3.Distance(at,last[i])>jolt) (jolt,part)=(Vector3.Distance(at,last[i]),$"{watched[i]} at {t:F2} s");
                    last[i]=at;
                }
            }
            Check(jolt<.30f,$"{build.Name} moves at most {jolt*100:F1} cm in a frame, {part}");
        }

        // HELIOPAUSE_SOFT=1 reports a miss and goes on, to see all of them in one run.
        static readonly bool soft=Environment.GetEnvironmentVariable("HELIOPAUSE_SOFT")=="1";
        static void Expect(bool valid,string what)
        {
            if(!valid && soft) Debug.Log("LIFE MISS "+what);
            else Check(valid,what);
        }

        // Open sea far from any shore, with ground of our own laid over it. A
        // plain has no hill to blame when an animal does the wrong thing.
        sealed class Plain : IDisposable
        {
            readonly OceanWorld.HeightProbe floor=OceanWorld.FloorProbe;
            readonly Func<double,double,float,bool> rock=OceanWorld.RockProbe;
            readonly Expedition game;
            readonly double epoch=BinarySystem.Time;
            readonly string kept=LifeLedger.Save();
            readonly int world=OceanWorld.World;
            public readonly double East,North;
            public FaunaField Field;

            // The land falls by one in twelve to a shore north of the middle.
            public Plain(Expedition owner,int planet,float shore=float.PositiveInfinity)
            {
                game=owner;
                game.enabled=false;
                game.GetComponent<CharacterController>().enabled=false;
                OceanWorld.World=planet;
                var random=new System.Random(5);
                for(int i=0;i<40000;i++)
                {
                    double x=(random.NextDouble()-.5)*300000,z=(random.NextDouble()-.5)*300000;
                    if(OceanWorld.ChartHeight(x,z)>-24 || OceanWorld.ChartHeight(x+200,z)>-14 || OceanWorld.ChartHeight(x-200,z)>-14 ||
                        OceanWorld.ChartHeight(x,z+200)>-14 || OceanWorld.ChartHeight(x,z-200)>-14) continue;
                    (East,North)=(x,z);
                    break;
                }
                // By day. At night eyes reach less far and a hunter does better.
                for(int i=0;i<4000 && Sunrise(East,North)<20;i++) BinarySystem.Advance(120);
                float Ground(double n) => float.IsPositiveInfinity(shore)?9:Mathf.Min(9,(float)(shore-(n-North))/12-OpenOcean.Draft);
                OceanWorld.FloorProbe=(double e,double n,out float y)=>{ y=Ground(n); return true; };
                OceanWorld.RockProbe=(e,n,r)=>false;
                // The ship stands well off to one side with cold engines.
                game.Local.ManualEntry((East-190)/OceanWorld.Radius,North/OceanWorld.Radius,12,Vector3.zero);
                game.StopTurn(Quaternion.identity);
                game.weather.DebugPanel.Set(game,WeatherPreset.Clear);
                Person(-200,0);
                game.weather.Simulate(game,.01f);
                Field=new FaunaField(game);
            }

            // Metres from the middle of the plain.
            public void Person(double x,double z)
            {
                OceanWorld.TryFloor(East+x,North+z,out float y);
                game.transform.position=Quaternion.Inverse(game.Rotation)*new Vector3((float)(x+190),y-game.Local.Position.y,(float)z);
                game.eyes.transform.position=game.transform.position+Vector3.up*1.6f;
            }

            public void Dispose()
            {
                Field.Dispose();
                FaunaField.Director=null;
                OceanWorld.FloorProbe=floor;
                OceanWorld.RockProbe=rock;
                OceanWorld.World=world;
                BinarySystem.Reset(epoch);
                LifeLedger.Load(kept);
                game.Local.Park(LandingSite.Current);
                game.StopTurn(LandingSite.Current.Pose);
                game.transform.position=new Vector3(0,.05f,-1);
                game.eyes.transform.position=new Vector3(0,1.67f,-1);
                game.enabled=true;
                game.GetComponent<CharacterController>().enabled=true;
            }
        }

        // One leg of a round: stay at a place until a time, or walk to the next.
        internal readonly struct Leg
        {
            public readonly LifeStation Station;
            public readonly double East,North;
            public readonly float Until;
            public readonly FaunaAct Act;
            public Leg(LifeStation station,double east,double north,float until,FaunaAct act) =>
                (Station,East,North,Until,Act)=(station,east,north,until,act);
        }

        // Stands in for the script. A herd walks at a steady pace between legs.
        internal static HerdPlan Round(uint herd,int species,int seats,LifeSeason season,Leg[] legs,float t)
        {
            const float pace=1.15f;
            var plan=new HerdPlan{Herd=herd,Species=species,Seats=seats,Season=season,Through=.5f};
            int k=0;
            while(k<legs.Length-1 && t>=legs[k].Until) k++;
            var leg=legs[k];
            (plan.Station,plan.Act,plan.East,plan.North,plan.NextEast,plan.NextNorth)=(leg.Station,leg.Act,leg.East,leg.North,leg.East,leg.North);
            plan.ActLeft=leg.Until-t;
            if(k==0) return plan;
            var from=legs[k-1];
            double dx=leg.East-from.East,dz=leg.North-from.North,length=Math.Sqrt(dx*dx+dz*dz),gone=(t-from.Until)*pace;
            if(gone>=length) return plan;
            plan.Moving=true;
            plan.Speed=pace;
            plan.Act=FaunaAct.Walk;
            (plan.East,plan.North)=(from.East+dx*gone/length,from.North+dz*gone/length);
            return plan;
        }

        // A whole herd: an old cow that leads, a bull or two, cows, a calf.
        internal static void Family(FaunaField field,uint herd,int species,double e,double n,int size=7,int calves=1)
        {
            var random=new System.Random((int)herd);
            for(int seat=0;seat<size;seat++)
            {
                bool calf=seat>=size-calves;
                float age=calf?.03f+.03f*(float)random.NextDouble():seat==0?.72f:.30f+.05f*(size-seat);
                double angle=seat*2.399963;
                double r=2.4*Math.Sqrt(seat)*1.4;
                field.Put(herd,species,seat,e+r*Math.Sin(angle),n+r*Math.Cos(angle),(float)(random.NextDouble()*6.28),!calf && (seat==1 || seat==3),age,calf?0:-1);
            }
        }

        static readonly int[] Common={FaunaKinds.Reedhart,FaunaKinds.Sailback,FaunaKinds.Tidecrown,FaunaKinds.Frostback};

        // The word for a thing that happened, once for each time it happens.
        sealed class Diary
        {
            readonly Dictionary<(uint,FaunaAct),int> open=new();
            readonly Dictionary<string,float> quiet=new();
            readonly Dictionary<uint,HuntPhase> hunts=new();
            readonly HashSet<uint> seen=new();
            readonly string[] names=new string[FaunaKinds.Count];
            public readonly List<(float at,string what)> Lines=new();
            public readonly HashSet<string> Kinds=new();
            public readonly HashSet<FaunaAct> Acts=new();
            public readonly Dictionary<FaunaAct,float> Longest=new();
            public float Farthest;
            int kills,staring;

            void Say(float t,string kind,string what,float hush=45)
            {
                if(quiet.TryGetValue(what,out float until) && t<until) return;
                quiet[what]=t+hush;
                Kinds.Add(kind);
                Lines.Add((t,what));
            }

            public void Watch(FaunaField field,float t)
            {
                seen.Clear();
                int heads=0;
                for(int i=0;i<field.Count;i++)
                {
                    var p=field[i];
                    seen.Add(p.Id);
                    string name=names[p.Species]??=p.Name.ToLowerInvariant();
                    Acts.Add(p.Act);
                    // Fear keeps its own time. The table speaks of what they choose to do.
                    if(p.Predator?p.Act is FaunaAct.Ambush or FaunaAct.Drag or FaunaAct.Stalk:p.Act!=FaunaAct.Watch || p.Focus==Vector2.zero && p.Alarm<.4f)
                        Longest[p.Act]=Mathf.Max(Longest.TryGetValue(p.Act,out float l)?l:0,p.ActAge);
                    if(p.Act==FaunaAct.Watch && p.Focus!=Vector2.zero && !p.Running) heads++;
                    if(p.Maturity<1 && p.Mother!=0 && p.AgeYears<.75f) // A yearling bull joins the bachelors
                    {
                        int mother=Find(field,p.Mother);
                        if(mother>=0)
                        {
                            float apart=(float)Math.Sqrt(Math.Pow(field[mother].East-p.East,2)+Math.Pow(field[mother].North-p.North,2));
                            if(apart>65 && Farthest<=65) Debug.Log(FormattableString.Invariant($"LIFE a calf strays at {t:F0} s: it does {p.Act} at {p.Speed:F1} m/s, running {p.Running}, its mother {field[mother].Act}, running {field[mother].Running}, guardian {(p.Guardian==p.Mother?"her":p.Guardian==0?"none":"another")}. ")+field.Trace(p.Herd));
                            Farthest=Mathf.Max(Farthest,apart);
                        }
                    }
                    if(p.Predator)
                    {
                        hunts.TryGetValue(p.Id,out var before);
                        if(p.Hunt!=before)
                        {
                            hunts[p.Id]=p.Hunt;
                            if(p.Hunt==HuntPhase.Waiting) Say(t,"ambush","a riftstalker lies down in cover and waits");
                            if(p.Hunt==HuntPhase.Stalking) Say(t,"hunt","a riftstalker creeps up on them");
                            if(p.Hunt==HuntPhase.Pursuing) Say(t,"hunt","the riftstalker runs at one that lags",8);
                            if(p.Hunt==HuntPhase.Retreating && before is HuntPhase.Pursuing or HuntPhase.Pouncing) Say(t,"hunt","it gets away",8);
                            if(p.Hunt==HuntPhase.Dragging) Say(t,"kill","she drags it into cover");
                        }
                        continue;
                    }
                    if(p.ActAge>1.5f && !open.ContainsKey((p.Id,p.Act)))
                    {
                        open[(p.Id,p.Act)]=1;
                        string old=p.Rank==0?"the old "+name:p.Maturity<1?"a "+name+" calf":"a "+name;
                        switch(p.Act)
                        {
                            case FaunaAct.Drink: Say(t,"drink",old+" drinks",p.Rank==0?60:12); break;
                            case FaunaAct.Nurse when p.Maturity<1: Say(t,"nurse",old+" is nursed"); break;
                            case FaunaAct.Nuzzle: Say(t,"nuzzle","two "+name+"s greet each other"); break;
                            case FaunaAct.Play: Say(t,"play",old+" runs and hops"); break;
                            case FaunaAct.Display: Say(t,"display",old+" shows itself off"); break;
                            case FaunaAct.Parallel: Say(t,"rivals",p.Species==1?"two sailbacks circle, sails up":"two "+name+" bulls walk side by side"); break;
                            case FaunaAct.Shove: Say(t,"shove","two "+name+"s shove, head to head"); break;
                            case FaunaAct.Clash: Say(t,"clash","two frostback bulls run at each other"); break;
                            case FaunaAct.Court: Say(t,"court","a "+name+" bull walks with a cow"); break;
                            case FaunaAct.Guard: Say(t,"court","a "+name+" bull keeps by her"); break;
                            case FaunaAct.Bask: Say(t,"bask",old+" turns its flank to the sun"); break;
                            case FaunaAct.Wade: Say(t,"wade","the "+name+"s feed in line through the shallows"); break;
                            case FaunaAct.Lick: Say(t,"salt",old+" licks salt"); break;
                            case FaunaAct.Mark: Say(t,"mark",old+" rakes the turf"); break;
                            case FaunaAct.Call: Say(t,"call",old+" calls"); break;
                            case FaunaAct.Stand: Say(t,"grief",old+" stands by the dead one"); break;
                            case FaunaAct.Ring: Say(t,"ring","the frostbacks close their ring"); break;
                            case FaunaAct.Freeze: Say(t,"hide",old+" lies flat in the grass"); break;
                            case FaunaAct.Limp: Say(t,"lure",old+" goes lame and leads away"); break;
                            case FaunaAct.Lie: Say(t,"rest",old+" lies down to chew",90); break;
                            case FaunaAct.Walk when p.Rank==0: Say(t,"file","the "+name+"s set off behind the old one",120); break;
                        }
                    }
                    for(var act=FaunaAct.Free;act<=FaunaAct.Perch;act++) if(act!=p.Act) open.Remove((p.Id,act));
                    if(p.Running) Say(t,"alarm","the "+name+"s run");
                }
                if(heads>=3 && staring<3) Say(t,"notice","every head turns",20);
                staring=heads;
                if(field.PredationCount>kills) { kills=field.PredationCount; Say(t,"kill","the riftstalker has one",1); }
            }
        }

        // Look up at a distance and go at a distance, for a person who walks
        // straight in, then for one who comes slowly from below the wind.
        [EcologyCheck]
        static void Approach(Expedition game)
        {
            for(int species=0;species<=FaunaPopulation.Riftstalker;species++)
            {
                var temper=FaunaTemper.Of(species);
                float Walk(float pace,bool leave)
                {
                    using var plain=new Plain(game,species==4?0:species);
                    var field=plain.Field;
                    if(species!=4) Family(field,900,species,plain.East,plain.North,6,0);
                    float at=temper.Look*1.7f;
                    // Across the wind, so that nothing but the eyes decides.
                    var wind=game.weather.Airflow.SurfaceWind;
                    var way=wind.x*wind.x+wind.z*wind.z<.01f?Vector2.right:new Vector2(wind.z,-wind.x).normalized;
                    // A hunter sees ahead of itself and no further round than that.
                    if(species==4) field.Put(900,species,0,plain.East,plain.North,Mathf.Atan2(way.x,way.y),false,.5f,-1);
                    plain.Person(way.x*at,way.y*at);
                    for(int i=0;i<200;i++) Advance(field,900);
                    for(;at>1;at-=pace*Step)
                    {
                        plain.Person(way.x*at,way.y*at);
                        Advance(field,900);
                        float nearest=float.MaxValue;
                        bool look=false,go=false;
                        for(int i=0;i<field.Count;i++)
                        {
                            nearest=Mathf.Min(nearest,Vector2.Distance(way*at,new Vector2((float)(field[i].East-plain.East),(float)(field[i].North-plain.North))));
                            look|=field[i].Notice!=Vector2.zero;
                            go|=field[i].Running || field[i].Act==FaunaAct.Ring;
                        }
                        if(leave?go:look) return nearest;
                    }
                    return 0;
                }
                float look=Walk(1.4f,false),leave=Walk(1.4f,true),slow=Walk(.8f,true);
                string name=FaunaBuild.All[species].Name;
                // Look is for one that faces him, and not every head does. Fed, a
                // hunter lies about with its lids half down.
                Expect((species==4?look>=leave:look/temper.Look is >.65f and <1.2f) && Mathf.Abs(leave-temper.Leave)<Mathf.Max(3.5f,.2f*temper.Leave) && slow<.72f*leave,
                    $"{name} looks up at {look:F0} m and leaves at {leave:F0} m, a slow walker gets to {slow:F0} m");
            }
        }

        // A file comes down to the water. It stops short, the old one drinks
        // first and the others go down in the order of their age.
        [EcologyCheck]
        static void File(Expedition game)
        {
            for(int k=0;k<Common.Length;k++)
            {
                int species=Common[k];
                using var plain=new Plain(game,species,40);
                var field=plain.Field;
                var legs=new[]{new Leg(LifeStation.Feed,plain.East,plain.North-150,20,FaunaAct.Graze),
                    new Leg(LifeStation.Water,plain.East,plain.North+34,580,FaunaAct.Drink),new Leg(LifeStation.Bed,plain.East+40,plain.North-60,9999,FaunaAct.Lie)};
                double start=BinarySystem.Time;
                FaunaField.Director=(herd,now)=>Round(herd,species,7,LifeSeason.Plenty,legs,(float)(now-start));
                Family(field,901,species,plain.East,plain.North-150);
                var first=new Dictionary<int,float>();
                float halt=0,file=0;
                bool lone=true;
                int most=0;
                for(int i=0;i<760/Step;i++)
                {
                    Advance(field,901);
                    float t=i*Step;
                    int down=0,lead=-1,last=-1;
                    for(int j=0;j<field.Count;j++)
                    {
                        var p=field[j];
                        if(p.Rank==0) lead=j;
                        if(p.Rank==5) last=j;
                        if(p.Act!=FaunaAct.Drink) continue;
                        down++;
                        if(p.ActAge>2 && !first.ContainsKey(p.Rank)) first[p.Rank]=t;
                    }
                    most=Mathf.Max(most,down);
                    if(first.Count==0 && down>1) lone=false;
                    // While they walk the last is a long way behind the first.
                    if(lead>=0 && last>=0 && field[lead].Act==FaunaAct.Walk && field[last].Act==FaunaAct.Walk)
                        file=Mathf.Max(file,(float)Math.Sqrt(Math.Pow(field[lead].East-field[last].East,2)+Math.Pow(field[lead].North-field[last].North,2)));
                    if(lead>=0 && field[lead].North>plain.North-90 && field[lead].Speed<.05f && halt==0) halt=(float)(plain.North+40-field[lead].North);
                }
                string order=string.Join(" ",first.OrderBy(p=>p.Value).Select(p=>$"{p.Key}@{p.Value:F0}"));
                Debug.Log($"LIFE {FaunaBuild.All[species].Name} file {file:F0} m long, halt {halt:F0} m out, drank {order}, {most} at once");
                Expect(first.Count>=6 && first.OrderBy(p=>p.Value).First().Key==0 && lone && file>14 && halt is >48 and <72 && most is >1 and <=7,
                    $"{FaunaBuild.All[species].Name} herd halts {halt:F0} m out, the old one drinks first and {first.Count} follow");
            }
        }

        // Every act of every body, one after another and in changing order. No
        // part may jump from one frame to the next.
        [EcologyCheck]
        static void Gestures()
        {
            const float dt=1f/60;
            var acts=(FaunaAct[])Enum.GetValues(typeof(FaunaAct));
            string[] watched={"head","muzzle","jaw","earL","tail4","pelvis","frontHoofL","rearHoofR","frontCannonL"};
            for(int species=0;species<=FaunaPopulation.Riftstalker;species++)
            {
                var build=FaunaBuild.All[species];
                using var rig=new FaunaRig(build);
                rig.MeshAt(0);
                var bones=rig.Skeleton;
                Vector3 Pivot(string name) => Array.Find(bones,b=>b.Name==name).Pivot;
                float jolt=0;
                string part="";
                foreach(float young in new[]{1f,.2f})
                {
                    var p=new FaunaContact{Species=species,Id=11,Scale=young<1?.6f:1,Maturity=young,LifespanYears=15,AgeYears=5,Normal=Vector3.up,Up=Vector3.up,
                        Forward=Vector3.forward,Direction=Vector2.up,Travel=Vector2.up,Male=true,Focus=new Vector2(.7f,1.1f),Lip=-.1f};
                    var mind=new FaunaMotion(bones,build,p.Id);
                    var last=new Vector3[watched.Length];
                    var random=new System.Random(species*7+3);
                    float clock=0;
                    for(int k=0;k<acts.Length*3;k++)
                    {
                        p.Act=acts[k<acts.Length?k:random.Next(acts.Length)];
                        p.Lip=p.Act==FaunaAct.Nurse?.6f/p.Scale:p.Act==FaunaAct.Wade?-.3f:-.1f;
                        float length=2+3*(float)random.NextDouble(),speed=p.Act is FaunaAct.Walk or FaunaAct.Limp or FaunaAct.Parallel?1.1f:p.Act is FaunaAct.Play?2.6f:0;
                        for(float t=0;t<length;t+=dt,clock+=dt)
                        {
                            p.ActAge=t;
                            p.Speed=Mathf.MoveTowards(p.Speed,p.Rest>0?0:speed,dt*3); // Nobody walks lying down
                            p.Rest=Mathf.MoveTowards(p.Rest,p.Act is FaunaAct.Lie or FaunaAct.Freeze or FaunaAct.Ambush?1:0,dt/1.5f);
                            p.Leap=p.Act==FaunaAct.Play?Mathf.Max(0,Mathf.Sin(t*5)):Mathf.MoveTowards(p.Leap,0,dt*4);
                            p.AdvanceStride(dt);
                            mind.Advance(in p,clock);
                            for(int i=0;i<watched.Length;i++)
                            {
                                var at=mind.Posed(watched[i],Pivot(watched[i]));
                                if(!float.IsFinite(at.sqrMagnitude)) throw new InvalidOperationException($"{build.Name} lost its {watched[i]} in {p.Act}");
                                float moved=Vector3.Distance(at,last[i])*p.Scale;
                                if(clock>dt && moved>jolt) (jolt,part)=(moved,$"{watched[i]} in {p.Act} at {t:F2} s, {p.Speed:F2} m/s, leap {p.Leap:F2}, phase {p.Phase:F2}, from {last[i]:F2} to {at:F2}");
                                last[i]=at;
                            }
                        }
                    }
                }
                Expect(jolt<.30f,$"{build.Name} goes through {acts.Length} acts, at most {jolt*100:F1} cm in a frame, {part}");
            }
        }

        // The skeletons of a whole living herd through a rut, a scare and a
        // nursing. A gesture alone is not all that a body is asked to do at once.
        [EcologyCheck]
        static void Bodies(Expedition game)
        {
            foreach(int species in Common)
            {
                using var plain=new Plain(game,species,60);
                var field=plain.Field;
                var build=FaunaBuild.All[species];
                using var rig=new FaunaRig(build);
                rig.MeshAt(0);
                var bones=rig.Skeleton;
                var head=Array.Find(bones,b=>b.Name=="head").Pivot;
                var minds=new Dictionary<uint,FaunaMotion>();
                var acts=new HashSet<FaunaAct>();
                double start=BinarySystem.Time;
                var legs=new[]{new Leg(LifeStation.Display,plain.East,plain.North,500,FaunaAct.Display),new Leg(LifeStation.Water,plain.East,plain.North+54,9999,FaunaAct.Drink)};
                FaunaField.Director=(herd,now)=>Round(herd,species,8,LifeSeason.Rut,legs,(float)(now-start));
                Family(field,908,species,plain.East,plain.North,8,2);
                for(int i=0;i<900/Step;i++)
                {
                    float t=i*Step;
                    if(t is >300 and <360) plain.Person(60-1.4*(t-300),0);
                    if(i==(int)(360/Step)) plain.Person(-200,0);
                    Advance(field,908);
                    for(int j=0;j<field.Count;j++)
                    {
                        var p=field[j];
                        if(p.Herd!=908) continue; // Strangers are sent off at the next tick
                        acts.Add(p.Act);
                        if(!minds.TryGetValue(p.Id,out var mind)) minds[p.Id]=mind=new FaunaMotion(bones,build,p.Id);
                        mind.Advance(in p,t);
                        var at=mind.Posed("head",head);
                        if(!float.IsFinite(at.sqrMagnitude) || at.y<-.3f || at.magnitude>4)
                            throw new InvalidOperationException($"{p.Name} {p.Id} lost its head at {t:F2} s in {p.Act} {p.ActAge:F2} s: {at}, focus {p.Focus}, lip {p.Lip}, rest {p.Rest:F2}, graze {p.Graze:F2}, alarm {p.Alarm:F2}, watch {p.Vigilance:F2}, speed {p.Speed:F2}, turn {p.TurnRate:F2}, soles {p.Soles} {p.RearSoles}, up {p.Up}, normal {p.Normal}, breath {p.Breath}");
                    }
                }
                Check(true,$"{build.Name} keeps its shape for fifteen minutes in {string.Join(", ",acts.OrderBy(a=>a))}");
            }
        }

        // Many hunts on open ground, seeded by place and by who is there. She
        // is neither a machine nor a fool.
        [EcologyCheck]
        static void Hunts(Expedition game)
        {
            int trials=int.TryParse(Environment.GetEnvironmentVariable("HELIOPAUSE_HUNTS"),out int asked)?asked:300;
            string prey=Environment.GetEnvironmentVariable("HELIOPAUSE_PREY")??"";
            foreach(int species in Common)
            {
                if(prey!="" && prey!=FaunaBuild.All[species].Name) continue;
                using var plain=new Plain(game,species);
                int kills=0,hunts=0,young=0,rings=0;
                var clock=System.Diagnostics.Stopwatch.StartNew();
                var random=new System.Random(91+species);
                for(int k=0;hunts<trials && k<trials*4;k++)
                {
                    var field=plain.Field;
                    field.Fresh();
                    uint herd=(uint)(2000+k);
                    Family(field,herd,species,plain.East,plain.North,species==FaunaKinds.Frostback?4+k%3:6+k%2,1+k%2);
                    bool lies=k%3!=0;
                    double angle=random.NextDouble()*6.28,far=lies?11+random.NextDouble()*8:22+random.NextDouble()*12;
                    field.Put(77,FaunaPopulation.Riftstalker,0,plain.East+far*Math.Sin(angle),plain.North+far*Math.Cos(angle),(float)(angle+3.14),false,.45f,-1,hungry:true,lying:lies);
                    int before=field.AttemptCount,standing=field.Count;
                    bool ran=false,ring=false;
                    for(int i=0;i<200/Step;i++)
                    {
                        Advance(field,herd,77);
                        int h=-1;
                        for(int j=0;j<field.Count;j++) { if(field[j].Predator) h=j; ring|=field[j].Act==FaunaAct.Ring; }
                        ran|=h>=0 && field[h].Hunt==HuntPhase.Pursuing;
                        if(field.PredationCount>0 || h<0 || ran && field[h].Hunt==HuntPhase.Retreating) break;
                        if(i>50/Step && field.AttemptCount==before) break;
                    }
                    if(ring) rings++;
                    if(!ran) continue;
                    hunts++;
                    if(field.PredationCount==0) continue;
                    kills++;
                    if(field.CarcassCount>0 && (field.Carcass(0).Maturity<1 || field.Carcass(0).Age==FaunaAge.Elder)) young++;
                }
                float share=kills/Mathf.Max(1f,hunts);
                Debug.Log($"HUNT by day {!plain.Field.Dark} {FaunaBuild.All[species].Name}: {kills} of {hunts} = {share:P0}, {young} young or old, {rings} rings, {clock.Elapsed.TotalSeconds:F0} s");
                Expect(hunts>=trials*.8f && share is >=.12f and <=.38f,$"{FaunaBuild.All[species].Name} is taken in {share:P0} of {hunts} hunts, {young} of {kills} young or old");
            }
        }

        // Horns out, calves in, inside six seconds, and it holds.
        [EcologyCheck]
        static void Rings(Expedition game)
        {
            using var plain=new Plain(game,FaunaKinds.Frostback);
            var field=plain.Field;
            Family(field,903,FaunaKinds.Frostback,plain.East,plain.North,8,2);
            float formed=float.PositiveInfinity,whole=float.PositiveInfinity,held=0,gone=0,began=-1;
            void Form(float now)
            {
                int closing=0,standing=0;
                for(int j=0;j<field.Count;j++)
                {
                    if(field[j].Maturity<1) continue;
                    if(field.Minds(j)==FaunaAct.Ring) closing++;
                    if(field[j].Act==FaunaAct.Ring && field[j].Speed<.25f) standing++;
                }
                if(closing>=5 && began<0) began=now;
                // The last one may have to go round those that stand already.
                if(standing>=5 && !float.IsFinite(formed)) formed=now-began;
                if(standing>=6 && !float.IsFinite(whole)) whole=now-began;
            }
            for(int i=0;i<700;i++)
            {
                plain.Person(51-i*Step,0);
                Advance(field,903);
                Form(i*Step);
            }
            bool within=true,out_=true;
            float loose=0;
            for(int i=0;i<200/Step;i++)
            {
                float t=i*Step;
                if(t>20) plain.Person(-200,0);
                Advance(field,903);
                Form(35+t);
                double x=0,z=0;
                int set=0,ring=0;
                for(int j=0;j<field.Count;j++) if(field[j].Act==FaunaAct.Ring && field[j].Maturity>=1) { x+=field[j].East; z+=field[j].North; set++; }
                if(set<5) { if(gone==0) gone=t; continue; }
                x/=set; z/=set;
                if(t is <6 or >18) { held=t; continue; }
                for(int j=0;j<field.Count;j++)
                {
                    var p=field[j];
                    var from=new Vector2((float)(p.East-x),(float)(p.North-z));
                    if(p.Maturity<1) { within&=from.magnitude<2.4f; if(from.magnitude>loose) { loose=from.magnitude; if(loose>2.4f && i%40==0) Debug.Log($"LIFE at {t:F0} s a calf {loose:F1} m out, {p.Act}, speed {p.Speed:F1}, "+field.Trace(903)); } }
                    else if(p.Act==FaunaAct.Ring) { ring++; out_&=Vector2.Dot(from.normalized,p.Direction)>.2f; }
                }
                held=t;
            }
            Expect(formed<=6.5f && whole<=9.5f && within && out_ && held-20 is >60 and <110,$"five of six frostbacks ring in {formed:F1} s, the last in {whole:F1} s, calves within {within}, horns out {out_}, and hold {held-20:F0} s after the person has gone");
        }

        // Twenty minutes beside a water on every world, five times, at a quick
        // step. Nobody wrote what is printed here.
        [EcologyCheck]
        static IEnumerator Sit(Expedition game)
        {
            string wanted=Environment.GetEnvironmentVariable("HELIOPAUSE_SIT")??"";
            var acts=new HashSet<FaunaAct>();
            var longest=new Dictionary<FaunaAct,float>();
            game.enabled=false;
            game.GetComponent<CharacterController>().enabled=false;
            int original=OceanWorld.World;
            double epoch=BinarySystem.Time;
            for(int world=0;world<OceanWorld.PlanetCount;world++)
            {
                if(wanted!="" && !wanted.Contains(OceanWorld.Name(world)[0])) continue;
                OceanWorld.World=world;
                var random=new System.Random(400+world);
                for(int site=0;site<5;site++)
                {
                    if(!Shore(random,out double e,out double n,out var inland)) throw new InvalidOperationException($"No quiet shore on {OceanWorld.Name(world)}");
                    game.Local.ManualEntry((e-inland.x*20+inland.y*150)/OceanWorld.Radius,(n-inland.y*20-inland.x*150)/OceanWorld.Radius,30,Vector3.zero);
                    game.StopTurn(Quaternion.identity);
                    game.weather.DebugPanel.Set(game,WeatherPreset.Clear);
                    if(world==1 && site==4) while(Sunrise(e,n) is <9 or >16) BinarySystem.Advance(120); // Cold scales want a low sun
                    var plants=game.weather.GetComponent<FloraField>();
                    // The one who sits, eight steps from the water and thirteen
                    // aside, does not stir.
                    void Settle(double x,double z)
                    {
                        if(!OceanWorld.TryFloor(x,z,out float y)) y=OceanWorld.ChartHeight(x,z);
                        game.transform.position=new Vector3((float)(x-game.Latitude*OceanWorld.Radius),y-game.Local.Position.y,(float)(z-game.SurfaceAngle*OceanWorld.Radius));
                        game.eyes.transform.position=game.transform.position+Vector3.up*1.1f;
                    }
                    double sitE=e+inland.x*9+inland.y*13,sitN=n+inland.y*9-inland.x*13;
                    Settle(sitE,sitN);
                    for(int i=0;i<90;i++) { game.weather.Simulate(game,1f/30); yield return null; Settle(sitE,sitN); }
                    for(int i=0;i<60;i++) plants.Refresh(false);
                    Physics.SyncTransforms();
                    double start=BinarySystem.Time;
                    var season=new[]{LifeSeason.Birth,LifeSeason.Rut,LifeSeason.Plenty,LifeSeason.Hard,LifeSeason.Greenup}[site];
                    int kind=Common[world];
                    double E(float inward,float aside) => e+inland.x*inward+inland.y*aside;
                    double N(float inward,float aside) => n+inland.y*inward-inland.x*aside;
                    var first=new[]{new Leg(LifeStation.Feed,E(110,0),N(110,0),60,FaunaAct.Graze),new Leg(LifeStation.Water,E(2,0),N(2,0),470,FaunaAct.Drink),
                        season switch {
                            LifeSeason.Rut=>new Leg(LifeStation.Display,E(46,22),N(46,22),930,FaunaAct.Display), LifeSeason.Hard=>new Leg(LifeStation.Salt,E(46,22),N(46,22),930,FaunaAct.Lick),
                            _=>new Leg(LifeStation.Bed,E(46,22),N(46,22),930,FaunaAct.Lie) },new Leg(LifeStation.Feed,E(85,-20),N(85,-20),9999,FaunaAct.Graze)};
                    var second=new[]{new Leg(LifeStation.Bed,E(90,70),N(90,70),420,FaunaAct.Lie),new Leg(LifeStation.Feed,E(60,40),N(60,40),640,FaunaAct.Graze),
                        new Leg(LifeStation.Water,E(2,14),N(2,14),1040,FaunaAct.Drink),new Leg(LifeStation.Feed,E(95,60),N(95,60),9999,FaunaAct.Graze)};
                    FaunaField.Director=(herd,now)=>herd==77?null:Round(herd,kind,7,season,herd==904?first:second,(float)(now-start));
                    using var field=new FaunaField(game);
                    Family(field,904,kind,E(110,0),N(110,0),7,season is LifeSeason.Birth or LifeSeason.Plenty?2:1);
                    Family(field,905,kind,E(90,70),N(90,70),5,1);
                    if(site%2==0) field.Put(77,FaunaPopulation.Riftstalker,0,E(70,-95),N(70,-95),0,false,.45f,-1,hungry:site==0);
                    var diary=new Diary();
                    int herds=field.Count;
                    for(int i=0;i<1200/Step;i++)
                    {
                        Advance(field,904,905,77);
                        diary.Watch(field,i*Step);
                        if(Environment.GetEnvironmentVariable("HELIOPAUSE_TRACE")=="1" && i%600==0) Debug.Log($"LIFE {i*Step:F0} "+field.Trace(904));
                        if(i%4000==0) yield return null;
                    }
                    Debug.Log($"SIT {OceanWorld.Name(world)} water {site+1}, {season}, sun {field.SunHeight:F0} degrees, {herds} animals, east {e:F0} north {n:F0}");
                    foreach(var (at,what) in diary.Lines) Debug.Log(FormattableString.Invariant($"SIT   {(int)at/60:00}:{(int)at%60:00}  {what}"));
                    Debug.Log("LIFE   "+field.Pools());
                    acts.UnionWith(diary.Acts);
                    foreach(var pair in diary.Longest) longest[pair.Key]=Mathf.Max(longest.TryGetValue(pair.Key,out float l)?l:0,pair.Value);
                    Expect(diary.Kinds.Count>=3 && diary.Farthest<=80,$"{OceanWorld.Name(world)} water {site+1} shows {diary.Kinds.Count} kinds of event in {diary.Lines.Count} lines, calves within {diary.Farthest:F0} m");
                }
            }
            FaunaField.Director=null;
            OceanWorld.World=original;
            BinarySystem.Reset(epoch);
            foreach(var pair in longest)
                if(FaunaRules.Known(pair.Key)) Expect(pair.Value<=FaunaRules.Rule(pair.Key).Most+8,$"{pair.Key} goes on for at most {pair.Value:F0} s");
            string never=string.Join(", ",((FaunaAct[])Enum.GetValues(typeof(FaunaAct))).Where(a=>FaunaRules.Known(a) && !acts.Contains(a)));
            Debug.Log("LIFE never seen in the sits: "+(never==""?"nothing":never));
            game.Local.Park(LandingSite.Find(1));
            game.StopTurn(LandingSite.Current.Pose);
            game.enabled=true;
        }

        static float Sunrise(double e,double n) => Mathf.Rad2Deg*
            Mathf.Asin(SolarSystem.Surface(OceanWorld.World,e/OceanWorld.Radius,n/OceanWorld.Radius,5,BinarySystem.Time).Direction.y);

        // A person comes near a calf in the grass. It stays where it is, and its
        // mother goes lame until he is far enough away.
        [EcologyCheck]
        static void Lure(Expedition game)
        {
            using var plain=new Plain(game,0);
            var field=plain.Field;
            double start=BinarySystem.Time;
            FaunaField.Director=(herd,now)=>new HerdPlan{Herd=herd,Species=0,Seats=2,Season=LifeSeason.Birth,Station=LifeStation.Feed,Act=FaunaAct.Graze,East=plain.East,North=plain.North};
            field.Put(906,0,0,plain.East,plain.North,0,false,.5f,-1);
            field.Put(906,0,1,plain.East+3,plain.North,0,false,.03f,0);
            float apart=0,hidden=0;
            int i=0;
            int Calf() { for(int j=0;j<field.Count;j++) if(field[j].Maturity<1) return j; return -1; }
            for(;i<240/Step && !(apart>30 && hidden>20);i++)
            {
                Advance(field,906);
                if(field[Calf()].Act==FaunaAct.Freeze) hidden+=Step;
                apart=(float)Math.Sqrt(Math.Pow(field[0].East-field[1].East,2)+Math.Pow(field[0].North-field[1].North,2));
            }
            var calf=field[Calf()];
            double x=calf.East-plain.East,z=calf.North-plain.North;
            bool lame=false,still=true;
            // Past the mother, a little to one side of her.
            var to=new Vector2((float)(field[1-Calf()].East-calf.East),(float)(field[1-Calf()].North-calf.North)).normalized;
            to=new Vector2(.82f*to.x-.57f*to.y,.57f*to.x+.82f*to.y);
            for(float d=70;d>9;d-=1.4f*Step)
            {
                plain.Person(x+to.x*d,z+to.y*d);
                Advance(field,906);
                for(int j=0;j<field.Count;j++) if(field[j].Maturity>=1) lame|=field[j].Act==FaunaAct.Limp;
                if(field[Calf()].Act==FaunaAct.Freeze || field[Calf()].Act==FaunaAct.Watch) continue;
                if(still) Debug.Log($"LIFE the calf got up at {d:F0} m to {field[Calf()].Act}, running {field[Calf()].Running}, milk aside {hidden:F0} s");
                still=false;
            }
            Expect(hidden>20 && apart is >26 and <80 && still && lame,$"a calf lies hidden with its mother {apart:F0} m off and lets a person come to nine metres, while she goes lame {lame}");
        }

        // A shore with room behind it, neither cliff nor swamp.
        internal static bool Shore(System.Random random,out double east,out double north,out Vector2 inland)
        {
            (east,north,inland)=(0,0,default);
            float best=float.NegativeInfinity;
            int found=0;
            for(int i=0;i<400000 && found<12;i++)
            {
                double x=(random.NextDouble()-.5)*160000,z=(random.NextDouble()-.5)*160000;
                float y=OceanWorld.ChartHeight(x,z);
                if(y is <-.4f or >.6f) continue;
                for(int k=0;k<8;k++)
                {
                    float angle=k*Mathf.PI/4;
                    var way=new Vector2(Mathf.Sin(angle),Mathf.Cos(angle));
                    if(OceanWorld.ChartHeight(x-way.x*10,z-way.y*10)>-.45f) continue;
                    float last=y,worst=0;
                    bool fits=true;
                    for(int d=8;d<=120 && fits;d+=8)
                    {
                        float h=OceanWorld.ChartHeight(x+way.x*d,z+way.y*d);
                        fits=h>.35f && h<26;
                        worst=Mathf.Max(worst,Mathf.Abs(h-last));
                        last=h;
                    }
                    if(!fits || worst>2.4f) continue;
                    found++;
                    if(-worst<=best) continue;
                    best=-worst;
                    (east,north,inland)=(x,z,way);
                }
            }
            return found>0;
        }

        // What a full field costs in one tick at the first landing, foot
        // placement included, without drawing. Compare with an older build on
        // the same machine in the same quiet hour.
        [EcologyCheck]
        static IEnumerator Cost(Expedition game)
        {
            game.enabled=false;
            HerdHome home=null;
            foreach(var step in Visit(game,FaunaKinds.Reedhart,LifeStation.Feed,90,h=>home=h)) yield return step;
            var field=game.Fauna;
            LifeAtlas.Tick(field.EyeEast,field.EyeNorth,1e9f);
            for(int i=0;i<200;i++) { BinarySystem.Advance(Step); field.Tick(Step,false); }
            var watch=new System.Diagnostics.Stopwatch();
            var spent=new List<double>();
            for(int i=0;i<4000;i++)
            {
                BinarySystem.Advance(Step);
                watch.Restart();
                field.Tick(Step,false);
                spent.Add(watch.Elapsed.TotalMilliseconds);
            }
            spent.Sort();
            Debug.Log(FormattableString.Invariant($"LIFE cost of {field.Count} animals: median {spent[spent.Count/2]:F3} ms, ninetieth {spent[spent.Count*9/10]:F3} ms, least tenth {spent[spent.Count/10]:F3} ms"));
            long before=GC.GetTotalMemory(true);
            int sweeps=GC.CollectionCount(0);
            for(int i=0;i<400;i++) { BinarySystem.Advance(Step); field.Tick(Step,false); }
            Debug.Log($"LIFE allocates {(GC.GetTotalMemory(false)-before)/400} bytes a tick, {GC.CollectionCount(0)-sweeps} collections");
            Debug.Log($"BILL for {field.Count} animals: "+field.Bill(1500,Step));
            game.enabled=true;
        }

        internal static void Advance(FaunaField field,params uint[] herds)
        {
            BinarySystem.Advance(Step);
            field.Only(herds);
            field.Tick(Step,false);
        }
    }

    public sealed partial class FaunaField
    {
        // A stand-in for the script while a check runs.
        internal static Func<uint,double,HerdPlan?> Director;
        partial void Direct(uint herd,double now,ref HerdPlan plan,ref bool found)
        {
            if(Director?.Invoke(herd,now) is not {} given) return;
            (plan,found)=(given,true);
        }

        // What each part of a tick takes, in median milliseconds and mean bytes.
        internal string Bill(int times,float dt)
        {
            var parts=new List<(string name,List<double> spent,long bytes)>();
            [System.Runtime.InteropServices.DllImport("libSystem.dylib")] static extern ulong clock_gettime_nsec_np(int clock);
            void Time(string name,Action work)
            {
                int i=parts.FindIndex(p=>p.name==name);
                if(i<0) { i=parts.Count; parts.Add((name,new List<double>(times),0)); }
                long before=GC.GetAllocatedBytesForCurrentThread();
                ulong from=clock_gettime_nsec_np(16); // Work of this thread alone
                work();
                double ms=(clock_gettime_nsec_np(16)-from)*1e-6;
                parts[i]=(name,parts[i].spent,parts[i].bytes+GC.GetAllocatedBytesForCurrentThread()-before);
                parts[i].spent.Add(ms);
            }
            for(int k=0;k<times;k++)
            {
                BinarySystem.Advance(dt);
                Time("atlas",()=>LifeAtlas.Tick(eyeX,eyeZ,SurveyMs));
                Time("strikes",()=>StrikeAnimals(dt));
                Time("forage",()=>flora?.AdvanceForage(dt));
                Time("cues",()=>{ ObserveCrew(); Listen(dt); });
                Time("stage",()=>Stage(dt));
                Time("herds",()=>Muster(dt));
                Time("senses",()=>{ Sense(dt); PerceiveHunters(dt); });
                Time("company",()=>herd.Prepare(this,dt));
                Time("needs and acts",()=>{ searches=2; for(int i=0;i<Count;i++) Decide(i,dt); });
                Time("steps",()=>{ PlotFamilies(dt); for(int i=0;i<Count;i++) Move(i,dt); ResolveHunts(dt); Tow(); });
                Time("heads",()=>{ var beat=new FaunaBeat(LifeClock.Now,dt); for(int i=0;i<Count;i++) FaunaSight.Advance(ref animals[i].pose,animals[i].heading,Night,in beat); });
                Time("feet",()=>{ for(int i=0;i<Count;i++) { ref var a=ref animals[i]; var up=Lean(a.slope,a.pose.Species); PlantFeet(ref a,up,Vector3.ProjectOnPlane(new Vector3(a.pose.Direction.x,0,a.pose.Direction.y),up).normalized,dt); } });
                Time("towns",()=>TickColonies(dt,false));
                Time("kites",()=>TickKites(dt,false));
                Time("far herds",()=>Rove(dt,false));
                Time("plants bent",()=>flora?.Brush(this,dt));
                Time("scanner",()=>Detector.Tick(game,this,dt));
            }
            foreach(var p in parts) p.spent.Sort();
            return string.Join(", ",parts.Select(p=>FormattableString.Invariant($"{p.name} {p.spent[times/2]:F4} ms, worst twentieth {p.spent[times*19/20]:F3} to {p.spent[times-1]:F2}, {p.bytes/times} B")))+
                FormattableString.Invariant($". Sum {parts.Sum(p=>p.spent[times/2]):F3} ms and {parts.Sum(p=>p.bytes)/times} bytes");
        }

        // What shuts the way in twelve directions: ground, rock, trunk or company.
        string Walls(in Animal a)
        {
            var text=" | ";
            var foot=FaunaTemper.Of(a.pose.Species).Foot;
            float to=Mathf.Atan2(a.member.Goal.x,a.member.Goal.y);
            for(int k=0;k<12;k++)
            {
                text+=" ";
                for(float r=1;r<=9;r+=2)
                {
                    var way=Bearing(to+k*Tau/12)*r;
                    double x=a.pose.East+way.x,z=a.pose.North+way.y;
                    text+=!Support(x,z,in foot,out float y,out _)?"g":OceanWorld.OverlapsRock(x,z,Mathf.Max(1.1f,1.55f*Girth(in a.pose)))?"r":Blocked(x,z,y,Girth(in a.pose),float.MaxValue)?"t":!Spaced(in a.pose,x,z,true)?"c":"-";
                }
            }
            return text;
        }

        internal string Walled(int index) => Walls(in animals[index]);

        // What the first one that does this act would rather do.
        string Wants(Band band,FaunaAct doing)
        {
            for(int i=band.first;i>=0;i=links[i])
            {
                ref var a=ref animals[i];
                if(a.mind.act!=doing) continue;
                var text=$" | {doing} {a.mind.age:F0} s, weary {a.mind.weary:F2}, hunger {a.member.Appetite:F2}:";
                foreach(ref readonly var rule in FaunaRules.Acts)
                    if(rule.Fits(in a.pose,band.plan.Season,Station(band)) && Want(rule.Act,i,ref a,band) is var w && w>0) text+=$" {rule.Act} {w:F2}";
                return text;
            }
            return "";
        }

        // How a herd keeps to its day, in a line.
        internal string Course(uint id)
        {
            var text="";
            for(int b=0;b<bandCount;b++)
            {
                if(bands[b].id!=id) continue;
                var band=bands[b];
                ref var lead=ref animals[band.lead];
                var acts=new SortedDictionary<string,int>();
                for(int i=band.first;i>=0;i=links[i]) { string k=animals[i].mind.act.ToString(); acts[k]=acts.TryGetValue(k,out int n)?n+1:1; }
                text+=$"{band.plan.Station}{(band.plan.Moving?" moving":"")} slip {Slip(id):F0} march {band.march} pool {band.pool} survey {band.survey}: lead {To(in lead.pose,band.plan.East,band.plan.North).magnitude:F0} m off, {lead.pose.Speed:F1} m/s of {lead.member.Pace:F1}, goal {lead.member.Goal.magnitude:F0}, wary {lead.mind.suspicion:F1}, trail {lead.trail.count} try {lead.trail.attempt}, {string.Join(" ",acts.Select(a=>a.Key+":"+a.Value))}{(lead.mind.act==FaunaAct.Walk && lead.pose.Speed<.2f?Walls(in lead):"")}{Wants(band,FaunaAct.Lie)}";
            }
            return text;
        }

        internal string Moods()
        {
            var text="";
            for(int i=0;i<Count;i++) { ref var a=ref animals[i]; text+=$"[{a.pose.Species}:{a.pose.Rank} {a.shown} susp {a.mind.suspicion:F2} used {a.mind.used:F2} cue {a.mind.cue} heed {a.mind.heed:F0} fright {a.mind.fright:F1} ship {a.shipward} at {To(in a.pose,eyeX,eyeZ).magnitude:F0}] "; }
            for(int c=0;c<cueCount;c++) text+=$"<{cues[c].Kind} {cues[c].Id} loud {cues[c].Loud:F0} still {bearers[c].still:F0} reach {bearers[c].reach:F2}> ";
            return text;
        }

        internal string Trace(uint id)
        {
            var text="";
            for(int b=0;b<bandCount;b++)
            {
                if(bands[b].id!=id) continue;
                var band=bands[b];
                text+=$"march {band.march} pool {band.pool} plan {band.plan.Station} moving {band.plan.Moving}: ";
                for(int i=band.first;i>=0;i=links[i])
                {
                    ref var a=ref animals[i];
                    var to=To(in a.pose,band.plan.East,band.plan.North);
                    text+=$"[{a.pose.Rank} {a.mind.act}/{a.shown} weary {a.mind.weary:F1} hungry {a.member.Appetite:F1} {a.pose.Speed:F1} m/s of {a.member.Pace:F1}, plan {to.magnitude:F0} m, calf {herd.Near(i).dependent.magnitude:F0}, mother {herd.Near(i).guardian.magnitude:F0}, goal {a.member.Goal.magnitude:F0}, trail {a.trail.count} retry {a.trail.retry:F1} try {a.trail.attempt}, wary {a.mind.suspicion:F1} {(i==band.lead?"LEAD":"")}] ";
                }
            }
            return text;
        }

        internal string Pools()
        {
            var text="";
            for(int b=0;b<bandCount;b++) text+=$"herd {bands[b].id}: survey {bands[b].survey}, {Array.FindAll(bands[b].spots,s=>s.sound).Length} places, shore {bands[b].shoreline:F0} m; ";
            return text;
        }

        internal FaunaAct Minds(int index) => animals[index].mind.act;

        internal bool Dark => Night;
        internal int CountOf(FaunaAct act)
        {
            int n=0;
            for(int i=0;i<Count;i++) if(animals[i].pose.Act==act) n++;
            return n;
        }

        // Empty, as if new. A new field unpacks nine animals, too much for a trial of seconds.
        internal void Fresh()
        {
            Clear();
            (PredationCount,AttemptCount,DeathCount)=(0,0,0);
            Closed=true;
        }

        // A closed stage takes nobody from the script.
        internal bool Closed;
        partial void Cast(ref bool closed) => closed=Closed;

        // Nobody else may stray into the trial. Wild herds go back to the script
        // and stay out of sight.
        internal void Only(uint[] herds)
        {
            Closed=true;
            foreach(var t in troupes) { t.acts=false; t.hidden=true; }
            for(int i=Count-1;i>=0;i--) if(Array.IndexOf(herds,animals[i].pose.Herd)<0) Remove(i);
        }

        // Muster starts with the last seat. Give both staged animals the same
        // bed as a surveyed pair, even if Put moved one clear of a trunk.
        internal void PairBed(uint pair,double east,double north)
        {
            for(int i=0;i<Count;i++)
                if(animals[i].pose.Herd==pair) (animals[i].homeX,animals[i].homeZ)=(east,north);
        }

        // An animal of a given place, sex and share of its life, wherever wanted.
        internal uint Put(uint family,int species,int seat,double x,double z,float heading,bool male,float share,int mother,bool hungry=false,bool lying=false)
        {
            if(world==-1) Tick(0,false);
            Closed=true;
            var p=new FaunaContact{Herd=family,Species=species};
            // Any living member of any herd lends its frame and temper.
            for(uint i=0;!FaunaPopulation.Profile(ref p,BinarySystem.Time) && i<200;i++) (p.Herd,p.Seat)=(family+i*0x10000,(byte)(i%FaunaPopulation.Seats(species)));
            if(!(p.FullScale>0)) throw new InvalidOperationException($"No body for {species}");
            (p.Herd,p.Rank,p.Seat)=(family,seat,(byte)seat);
            p.Id=FaunaPopulation.Identity(family,seat,0);
            p.Mother=mother<0?0:FaunaPopulation.Identity(family,mother,0);
            p.Male=male;
            p.LifespanYears=15;
            p.Born=BinarySystem.Time-share*p.LifespanYears*FaunaPopulation.YearSeconds;
            FaunaPopulation.Grow(ref p,BinarySystem.Time);
            if(species==FaunaPopulation.Riftstalker) (p.Hunger,p.Stamina)=(hungry?.9f:.4f,1);
            if(!OceanWorld.TryFloor(x,z,out float y)) return 0;
            // Not in a rock or a trunk.
            for(int k=1;k<40 && (!Support(x,z,in FaunaTemper.Of(species).Foot,out y,out _) || Blocked(x,z,y,p.Scale));k++)
            {
                var aside=Bearing(k*2.399963f)*Mathf.Min(1.5f,.4f*Mathf.Sqrt(k));
                (x,z)=(x+aside.x,z+aside.y);
            }
            Support(x,z,in FaunaTemper.Of(species).Foot,out y,out var up);
            Introduce(p,x,z,y,up,heading);
            if(lying)
            {
                // Already at her post, as if she had come in the night.
                ref var a=ref animals[Count-1];
                a.pose.Hunt=HuntPhase.Waiting;
                (a.hunt.posted,a.hunt.postEast,a.hunt.postNorth)=(true,x,z);
                a.member.Rest=a.pose.Rest=1;
            }
            return p.Id;
        }
    }
}
#endif
