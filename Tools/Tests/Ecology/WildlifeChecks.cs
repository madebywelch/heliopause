#if UNITY_EDITOR
using System;
using System.Collections.Generic;
using UnityEditor;
using UnityEngine;
using Object=UnityEngine.Object;

namespace Heliopause
{
    public sealed partial class Expedition
    {
        internal void EcologyStation(Station seat) => SetStation(seat);
    }

    public sealed partial class FaunaField
    {
        internal void CatchInTree(int index,double east,double north)
        {
            ref var p=ref animals[index].pose;
            (p.East,p.North,p.Speed)=(east,north,0);
        }
    }

    public static partial class RunChecks
    {
        static void AtLandingSite(Expedition e,float clearance)
        {
            var site=LandingSite.Current;
            e.Local.ManualEntry(site.Latitude,site.Longitude,site.Deck+clearance,Vector3.zero);
        }

        static uint SessionSeed => uint.TryParse(Environment.GetEnvironmentVariable("HELIOPAUSE_SITE_SEED"),
            out uint supplied)?supplied:1;

        static MarineContact MarineReturn(Expedition e,LifeDetector.Track hit)
        {
            for(int i=0;i<e.Marine.Count;i++)
                if(e.Marine[i].Id==hit.Id) return e.Marine[i];
            throw new InvalidOperationException($"Unknown marine return {hit.Id}");
        }

        static void CheckFamilies(FaunaField animals)
        {
            for(int i=0;i<animals.Count;i++)
            {
                var a=animals[i];
                int kin=0;
                for(int j=0;j<animals.Count;j++)
                {
                    var other=animals[j];
                    if(other.Herd!=a.Herd) continue;
                    kin++;
                    if(other.Species!=a.Species || i!=j && a.Rank==other.Rank)
                        throw new InvalidOperationException($"Invalid family {a.Herd} for {a.Name} {a.Id}");
                }
                bool dependent=a.Age is FaunaAge.Juvenile or FaunaAge.Adolescent;
                if((uint)a.Species>=FaunaKinds.Count || kin!=a.FamilySize || kin>FaunaPopulation.MaxFamily ||
                    !(a.AgeYears>=0 && a.AgeYears<a.LifespanYears && a.Maturity is >=0 and <=1 && a.Vitality is >0 and <=1) ||
                    a.Predator!=(a.Role==FaunaRole.Hunter) || a.Predator && kin>4 ||
                    (a.Predator || dependent) && a.Sentinel || !a.Predator && dependent!=(a.Role==FaunaRole.Dependent))
                    throw new InvalidOperationException($"Invalid animal {a.Id}, species {a.Species}, {a.Age} {a.AgeYears:F2} years, " +
                        $"{a.Role} with {kin}/{a.FamilySize} in family {a.Herd}");
            }
        }

        // Trunks are solid only near a player. Nobody further out may stand in one.
        static void CheckWoods(FaunaField animals,FloraField plants,int world)
        {
            int far=0;
            for(int i=0;i<animals.Count;i++)
            {
                var a=animals[i];
                if(a.Position.magnitude>56) far++;
                if(plants.Stem(a.East,a.North,.4f*a.Scale,out double x,out double z))
                    throw new InvalidOperationException($"{a.Name} at {a.Position} stands in the tree at {x:F1} {z:F1} on world {world}");
            }
            Check(true,$"none of {animals.Count} animals on world {world} stands in a tree, {far} of them beyond the solid trunks");
        }

        // Build 0057, shot 0038: a Tidecrown with its hind half in a trunk that had
        // turned solid around it, unable to take a step.
        static void CheckCaught(FaunaField animals,FloraField plants)
        {
            // The clock has just gone back. The herd takes its places for that hour first.
            for(int i=0;i<240;i++) animals.Tick(1f/60,false);
            int chosen=-1;
            double stemX=0,stemZ=0;
            float near=float.PositiveInfinity;
            for(int i=0;i<animals.Count;i++)
            {
                var a=animals[i];
                if(a.Predator || a.Position.magnitude>=near || !plants.Stem(a.East,a.North,45,out double x,out double z) ||
                    !OceanWorld.TryFloor(x+.5,z,out _)) continue;
                (chosen,stemX,stemZ,near)=(i,x,z,a.Position.magnitude);
            }
            if(chosen<0) { Debug.Log("No tree near the herd"); return; }
            uint id=animals[chosen].Id;
            animals.CatchInTree(chosen,stemX+.5,stemZ);
            float gap=0,free=0,held=0;
            for(int tick=1;tick<=60*90 && free==0;tick++)
            {
                animals.Tick(1f/60,false);
                for(int i=0;i<animals.Count;i++)
                    if(animals[i].Id==id) gap=(float)Math.Sqrt(Math.Pow(animals[i].East-stemX,2)+Math.Pow(animals[i].North-stemZ,2));
                if(tick==1) held=gap;
                if(gap>2) free=tick/60f;
            }
            Check(held<1 && free>0,$"an animal caught {held:F1} m from the middle of a tree walks out of it, {gap:F1} m away after {free:F1} s");
        }

        static void CheckHerd(Expedition e,FloraField plants)
        {
            var animals=e.Fauna;
            const string favourite="Ribbon Sedge";
            int meals=0,preferred=0;
            float gap=0;
            // The herd lives by the clock, so the clock runs while someone sits
            // near it. Roots exist only close to an observer.
            double clock=BinarySystem.Time;
            e.EcologyStation(Expedition.Station.Walking);
            e.GetComponent<CharacterController>().enabled=false;
            // Up to three rounds of a herd's day. Wait for a meal on live sedge.
            for(int tick=0;tick<84000;tick++)
            {
                if(tick%600==0)
                {
                    int lead=0;
                    while(lead<animals.Count-1 && animals[lead].Predator) lead++;
                    var at=animals[lead].Position;
                    var seat=at-Vector3.ProjectOnPlane(at,Vector3.up).normalized*24;
                    if(Physics.Raycast(seat+Vector3.up*20,Vector3.down,out var ground,40,Physics.DefaultRaycastLayers,QueryTriggerInteraction.Ignore)) seat=ground.point;
                    e.transform.position=seat;
                    e.weather.Simulate(e,1f/30);
                    // Unseen patches are full grown at once. Drawn ones take half a second.
                    for(int i=0;i<36;i++) plants.Refresh(false);
                    Physics.SyncTransforms();
                }
                BinarySystem.Advance(1/30d);
                animals.Tick(1f/30,false);
                for(int i=0;i<animals.Count;i++)
                {
                    var a=animals[i];
                    if(a.Predator) continue;
                    if(!a.Feeding || a.Graze<.75f) continue;
                    var muzzle=a.Direction*(a.Scale*(a.BodyPlan==0?1.30f:1.04f));
                    float reach=Vector2.Distance(muzzle,a.Plant);
                    if(string.IsNullOrEmpty(a.FeedingOn) || !plants.HasForage(in a) || !(reach<.30f) || a.Running)
                        throw new InvalidOperationException($"{a.Name} {a.Id} grazing on {a.FeedingOn} at {a.Position}, muzzle gap {reach:F2} m");
                    gap=Mathf.Max(gap,reach);
                    meals++;
                    if(a.FeedingOn==favourite) preferred++;
                }
                if(preferred>0) break;
            }
            BinarySystem.Reset(clock);
            e.EcologyStation(Expedition.Station.Helm);
            e.weather.Simulate(e,1f/30);
            Check(preferred>0,$"{e.Route.Origin} grazing on live {favourite} verified in {preferred} of {meals} feeding samples, maximum reach error {gap:F2} m");
        }

        // Ferndivers freeze and dive each on its own, and Ledgehorns climb. Neither
        // runs with a herd, so the first animal has to be a grazer with company.
        static bool LeadsHerd(FaunaField animals)
        {
            if(animals.Count==0 || animals[0].Predator || animals[0].Species is FaunaKinds.Ferndiver or FaunaKinds.Ledgehorn) return false;
            for(int i=1;i<animals.Count;i++) if(animals[i].Herd==animals[0].Herd) return true;
            return false;
        }

        // A clearing with a view of a herd is not one beside it. Ask the atlas where
        // the grazers of Vesper stand at this hour, the nearest squares first.
        static IEnumerable<LandingSite> BesideGrazers(LandingSite from)
        {
            var squares=new List<(int x,int z)>();
            for(int x=-6;x<=6;x++) for(int z=-6;z<=6;z++) squares.Add((x,z));
            squares.Sort((a,b)=>(a.x*a.x+a.z*a.z).CompareTo(b.x*b.x+b.z*b.z));
            foreach(var (x,z) in squares)
            {
                uint deme=LifeAtlas.DemeAt(from.East+x*LifeAtlas.Breadth,from.North+z*LifeAtlas.Breadth);
                LifeAtlas.Survey(deme);
                foreach(var h in new List<HerdHome>(LifeAtlas.Herds(deme)))
                {
                    if(h.species is not (FaunaKinds.Reedhart or FaunaKinds.Tidecrown or FaunaKinds.Frostback) ||
                        !LifeScript.Where(h,LifeClock.Now,out var plan) || plan.Moving) continue;
                    if(BesideHerd(plan,out var site)) yield return site;
                }
            }
        }

        static bool BesideHerd(HerdPlan plan,out LandingSite site)
        {
            for(int k=0;k<48;k++)
            {
                double angle=k*2.399963,reach=70+2*k;
                int e=(int)Math.Round((plan.East+reach*Math.Sin(angle))/OceanWorld.Spacing)*OceanWorld.Spacing;
                int n=(int)Math.Round((plan.North+reach*Math.Cos(angle))/OceanWorld.Spacing)*OceanWorld.Spacing;
                float y=OceanWorld.Height(e,n);
                if(y<3 || !LandingSite.Survey(OceanWorld.World,e,n,y,out site,out _)) continue;
                return true;
            }
            site=default;
            return false;
        }

        static void CheckAlarmRelay(Expedition e)
        {
            var animals=e.Fauna;
            // Approach a lookout from beyond its companions' direct detection
            // radius. A second runner with no direct sighting proves the relay.
            e.EcologyStation(Expedition.Station.Walking);
            e.GetComponent<CharacterController>().enabled=false;
            bool relayed=false;
            for(int i=0;i<animals.Count && !relayed;i++)
            {
                var watcher=animals[i];
                if(watcher.Predator || watcher.Running || watcher.Species is FaunaKinds.Ferndiver or FaunaKinds.Ledgehorn || watcher.Position.magnitude>320) continue;
                // Someone who appears and stands still is fled from at six tenths
                // of the distance at which a walker is.
                float leave=.6f*FaunaTemper.Of(watcher.Species).Leave;
                for(int angle=0;angle<360;angle+=30)
                {
                    var site=watcher.Position+Quaternion.Euler(0,angle,0)*Vector3.forward*(.85f*leave);
                    if(site.sqrMagnitude<100 || !Physics.Raycast(site+Vector3.up*8,Vector3.down,out var floor,12,
                        Physics.DefaultRaycastLayers,QueryTriggerInteraction.Ignore) || floor.normal.y<.8f) continue;
                    int mate=-1;
                    for(int j=0;j<animals.Count;j++)
                    {
                        var other=animals[j];
                        if(j!=i && other.Herd==watcher.Herd && !other.Running &&
                            Vector3.Distance(other.Position,watcher.Position)<22 &&
                            Vector3.Distance(other.Position,floor.point)>1.12f*leave) { mate=j; break; }
                    }
                    if(mate<0) continue;
                    e.transform.position=floor.point;
                    bool direct=false;
                    for(int frame=0;frame<120 && !relayed;frame++)
                    {
                        animals.Tick(1f/30,false);
                        var runner=animals[mate];
                        if(runner.Alert.sqrMagnitude>0) break;
                        relayed=direct && runner.Running;
                        // Whoever of them sees the person first gives the alarm.
                        for(int j=0;j<animals.Count;j++) direct|=j!=mate && animals[j].Herd==watcher.Herd && animals[j].Alert.sqrMagnitude>.5f;
                    }
                    break;
                }
            }
            e.EcologyStation(Expedition.Station.Helm);
            Check(relayed,"a nearby lookout alerts a herd mate beyond direct detection range");
        }

        static void CheckHerdRecovery(Expedition e,FloraField plants)
        {
            const float dt=1f/60;
            // They run farther than they used to and walk back in a file.
            const int withdraw=72,end=6600,required=30;
            var animals=e.Fauna;
            // Arrive has already run 30 of the startup ticks. Keep the same
            // family and its accumulated food and watch history through flight.
            plants.Refresh(true);
            Physics.SyncTransforms();
            for(int i=30;i<63;i++) animals.Tick(dt,false);
            uint herd=animals[0].Herd;
            var family=new Dictionary<uint,(Vector3 anchor,int still,double east,double north,float phase)>();
            for(int i=0;i<animals.Count;i++)
                if(animals[i].Herd==herd) family.Add(animals[i].Id,(animals[i].Position,0,animals[i].East,animals[i].North,animals[i].Phase));
            var runners=new HashSet<uint>();
            var strides=new List<float>();
            bool calm=false;
            int longest=0,settled=0,best=0,first=-1;
            uint stalled=0;
            // A brief approach used to leave two animals trying to
            // regroup in place for 20 seconds after the walker left.
            int pairs=0,trailAge=0;
            float alignment=0,bent=0,trailing=0;
            bool recovered=false;
            double trailX=0,trailZ=0;
            Vector3 back=Vector3.zero,charge=Vector3.zero;
            double clock=BinarySystem.Time;
            for(int frame=-4200;frame<end;frame++)
            {
                BinarySystem.Advance(dt); // The herd lives by the clock
                if(frame==0)
                {
                    e.EcologyStation(Expedition.Station.Walking);
                    e.GetComponent<CharacterController>().enabled=false;
                    // Walk up to the one with the most company. A grazing herd is
                    // spread so wide that nobody may stand at its middle.
                    Vector3 centre=Vector3.zero;
                    int most=-1;
                    for(int i=0;i<animals.Count;i++)
                    {
                        if(animals[i].Herd!=herd) continue;
                        int company=0;
                        for(int j=0;j<animals.Count;j++)
                            if(animals[j].Herd==herd && Vector3.Distance(animals[i].Position,animals[j].Position)<12) company++;
                        if(company>most) (most,centre)=(company,animals[i].Position);
                    }
                    // He comes from outside. Someone among them would scatter them.
                    var inward=Vector3.ProjectOnPlane(centre,Vector3.up).normalized;
                    var middle=centre;
                    for(int i=0;i<animals.Count;i++)
                    {
                        float ahead=Vector3.Dot(animals[i].Position-middle,inward);
                        if(animals[i].Herd==herd && Vector3.Distance(animals[i].Position,middle)<18 && ahead<Vector3.Dot(centre-middle,inward)) centre=middle+inward*ahead;
                    }
                    var approach=centre-inward*5;
                    if(!Physics.Raycast(approach+Vector3.up*5,Vector3.down,out var hit,10,
                        Physics.DefaultRaycastLayers,QueryTriggerInteraction.Ignore))
                        throw new InvalidOperationException($"No walkable support near family at {centre}");
                    e.transform.position=hit.point;
                    e.weather.Simulate(e,dt);
                    for(int i=0;i<36;i++) plants.Refresh(false);
                    Physics.SyncTransforms();
                    back=hit.point-inward*15;
                    charge=inward;
                }
                // A spread herd only watches someone who stands there. He runs at them.
                if(frame>0 && frame<withdraw) e.transform.position+=charge*(5*dt);
                if(frame==withdraw)
                {
                    // He steps back and watches. Grass far from everyone is not kept.
                    if(Physics.Raycast(back+Vector3.up*10,Vector3.down,out var ground,20,
                        Physics.DefaultRaycastLayers,QueryTriggerInteraction.Ignore)) back=ground.point;
                    e.transform.position=back;
                    e.weather.Simulate(e,dt);
                }
                int kills=animals.PredationCount;
                animals.Tick(dt,false);
                // A hunter can take a family member at any time, also while
                // they flee the walker. Require both a matching carcass and
                // its feeding hunter on that tick.
                if(animals.PredationCount>kills)
                {
                    for(int i=0;i<animals.CarcassCount;i++)
                    {
                        var victim=animals.Carcass(i);
                        if(!victim.Dead || victim.Herd!=herd || !family.ContainsKey(victim.Id)) continue;
                        for(int j=0;j<animals.Count;j++)
                        {
                            var hunter=animals[j];
                            if(!hunter.Predator || hunter.Quarry!=victim.Id || hunter.Hunt!=HuntPhase.Feeding) continue;
                            family.Remove(victim.Id);
                            runners.Remove(victim.Id);
                            Debug.Log($"PASS {hunter.Name} caught {victim.Id} at tick {frame}, {family.Count} survivors");
                            break;
                        }
                    }
                }
                bool watching=false,grazing=false,busy=false;
                int present=0;
                for(int i=0;i<animals.Count;i++)
                {
                    var a=animals[i];
                    if(!family.TryGetValue(a.Id,out var state)) continue;
                    present++;
                    var travel=new Vector2((float)(a.East-state.east),(float)(a.North-state.north))/dt;
                    var right=new Vector2(a.Direction.y,-a.Direction.x);
                    var reported=a.Speed*(a.Direction*a.Travel.y+right*a.Travel.x);
                    if((travel-reported).magnitude>.02f || !(a.Rest is >=0 and <=1) ||
                        a.Rest>0 && (travel.sqrMagnitude>.001f || Mathf.Abs(a.TurnRate)>.01f))
                        throw new InvalidOperationException($"Animal {a.Id} actual velocity {travel}, reported {reported}, rest {a.Rest:F2} at tick {frame}");
                    state.east=a.East;
                    state.north=a.North;
                    if(a.Speed>=3.5f)
                    {
                        const float tau=2*Mathf.PI;
                        strides.Add(Mathf.Repeat(a.Phase-state.phase,tau)/(dt*tau));
                    }
                    state.phase=a.Phase;
                    if(a.Running && frame>=0 && a.Speed>1)
                    {
                        runners.Add(a.Id);
                        if(frame>=60 && frame<180)
                        for(int j=i+1;j<animals.Count;j++)
                        {
                            var mate=animals[j];
                            if(mate.Herd!=herd || !mate.Running || mate.Speed<=1) continue;
                            alignment+=Vector2.Dot(a.Direction,mate.Direction);
                            pairs++;
                        }
                        // Measure a running stride. The first push-off can stay
                        // on the same roots while the animal turns in place.
                        if(bent==0 && a.Speed>3)
                        {
                            float pressure=plants.BrushAt(a.East,a.North).magnitude;
                            if(pressure>.03f) { bent=pressure; trailX=a.East; trailZ=a.North; }
                        }
                    }
                    busy|=a.Running || a.Regrouping;
                    watching|=a.Sentinel && a.Watching;
                    grazing|=a.Graze>.75f && (a.Feeding ? plants.HasForage(in a) : a.Act==FaunaAct.Graze);
                    if(!a.Regrouping || (a.Position-state.anchor).sqrMagnitude>.25f*.25f)
                        state=(a.Position,0,a.East,a.North,a.Phase);
                    else if(++state.still>longest) { longest=state.still; stalled=a.Id; }
                    family[a.Id]=state;
                }
                if(present<2 || present!=family.Count)
                    throw new InvalidOperationException($"Vesper family {herd} has {present}/{family.Count} members at tick {frame}, " +
                        $"{animals.PredationCount-kills} hunted and {animals.CarcassCount} carcasses, {animals.Count} animals");
                if(bent>0 && !recovered)
                {
                    bool clear=true;
                    for(int i=0;i<animals.Count;i++)
                    {
                        var a=animals[i];
                        double x=a.East-trailX,z=a.North-trailZ;
                        if(x*x+z*z<1.6*1.6) { clear=false; break; }
                    }
                    float pressure=plants.BrushAt(trailX,trailZ).magnitude;
                    // Mates who linger can outlast the bent grass, so keep the strongest reading.
                    if(!clear) trailAge=0;
                    else if(++trailAge==1) trailing=Mathf.Max(trailing,pressure);
                    else if(trailAge==180) recovered=pressure<.005f && trailing>.005f;
                }
                if(frame<0) calm|=watching && grazing;
                if(frame<=withdraw) continue;
                settled=watching && grazing && !busy?settled+1:0;
                best=Math.Max(best,settled);
                if(settled==required && first<0) first=frame-required+1;
            }
            BinarySystem.Reset(clock);
            strides.Sort();
            float median=strides.Count>0?strides[strides.Count/2]:0;
            float fastest=strides.Count>0?strides[strides.Count-1]:0;
            Check(strides.Count>30 && median is >=1.6f and <=2.25f && fastest<=2.5f,
                $"sprint cadence across {strides.Count} frames, median {median:F2} and peak {fastest:F2} cycles/s");
            // Up to fourteen graze over forty metres. The ones he runs between part round him.
            Check(pairs>=20 && alignment/pairs>.35f,
                $"family runs together across {pairs} paired strides with mean heading agreement {alignment/Math.Max(1,pairs):F2}");
            Check(recovered,$"grass bends {bent:F3}, retains {trailing:F3} after the herd passes and recovers within three seconds");
            string recovery=first<0
                ? $"no recovery in {(end-withdraw)*dt:F2} s, best watch and feeding streak {best}/{required} ticks"
                : $"watch and feeding resumed after {(first-withdraw)*dt:F2} s";
            Check(calm && runners.Count>=2 && longest<300 && first>withdraw,
                $"Vesper family {herd} calm {calm}, {runners.Count}/{family.Count} fled, {recovery}, " +
                $"longest stalled regroup {longest*dt:F2} s for {stalled}");
        }

        [EcologyCheck]
        static void Wildlife(Expedition e)
        {
            var fishSkin=Resources.Load<Shader>("MarineSkin");
            Check(fishSkin && fishSkin.isSupported && !ShaderUtil.ShaderHasError(fishSkin),"marine skin shader is available");
            int origin=OceanWorld.World;
            var animals=e.Fauna;
            var radar=animals.Detector;
            var plants=e.weather.GetComponent<FloraField>();
            bool enabled=radar.Enabled;
            var motor=e.GetComponent<CharacterController>();
            var home=LandingSite.Current;
            var ledger=LifeLedger.Save();
            double epoch=BinarySystem.Time;
            void Arrive(double north,float altitude,double east=0)
            {
                e.Local.ManualEntry(east/OceanWorld.Radius,north/OceanWorld.Radius,altitude,Vector3.zero);
                for(int i=0;i<55;i++)
                {
                    e.weather.Simulate(e,1f/60);
                    plants.Refresh(false);
                }
                Physics.SyncTransforms();
                for(int i=0;i<30;i++)
                {
                    e.Marine.Tick(1f/60,false);
                    animals.Tick(1f/60,false);
                }
            }
            try
            {
                e.StopTurn(Quaternion.identity);
                foreach(int world in new[]{0,1})
                {
                    OceanWorld.World=world;
                    radar.Enabled=true;
                    Arrive(world==0?1000:50000,2);
                    Check(animals.Count==0,$"world {world} open water has no land animals");
                    radar.Tick(e,animals,LifeDetector.SweepSeconds);
                    for(int i=0;i<radar.Count;i++)
                        if(!radar[i].Marine || MarineReturn(e,radar[i]).Depth<=0)
                            throw new InvalidOperationException($"Stale open-water return {radar[i].Id}");
                    if(world==0)
                    {
                        var species=new HashSet<MarineSpecies>();
                        for(int i=0;i<e.Marine.Count;i++)
                        {
                            var a=e.Marine[i];
                            if(!(a.Depth>0) || !OceanWorld.TryFloor(a.East,a.North,out var bed) ||
                                a.Position.y+e.Local.Position.y<=bed || !float.IsFinite(a.Phase))
                                throw new InvalidOperationException($"Invalid {a.Name} at {a.Position}, depth {a.Depth} m");
                            species.Add(a.Species);
                        }
                        // Deep water feeds few homes, so not every kind is near.
                        Check(species.Count>1 && species.Contains(MarineSpecies.Ridgewhale) && radar.Count>0,
                            $"Vesper open water has {e.Marine.Count} swimmers, {species.Count} species and {radar.Count} scanner returns");
                    }
                    if(world==1)
                    {
                        // No herds and no sea life. Dewnecks live in gardens on the damp rim
                        // of a salt pan, outside the herd field. DewneckChecks counts this one.
                        const int rimEast=1317600,rimNorth=-2734512;
                        Check(OceanWorld.TryLand(rimEast,rimNorth,out float deck,out _),"the Ochre pan rim has ground to land on");
                        Arrive(rimNorth,deck,rimEast);
                        // One of the nine squares around the pilot is surveyed for each drawn frame.
                        for(int i=0;i<9;i++) plants.Refresh(true);
                        int necks=0;
                        foreach(var rim in plants.rims) necks+=rim?.garden?.Length??0;
                        radar.Tick(e,animals,LifeDetector.SweepSeconds);
                        Check(necks>0 && animals.Count==0 && e.Marine.Count==0 && radar.Count==0,
                            $"Ochre pan rim has {necks} Dewnecks, {animals.Count} herd animals, {e.Marine.Count} swimmers and {radar.Count} scanner returns");
                        continue;
                    }
                    // A safe clearing need not have a herd within the active field.
                    // The flight and alarm checks need grazers that run together.
                    var spot=home;
                    Arrive(spot.North,spot.Deck,spot.East);
                    int landings=1;
                    if(!LeadsHerd(animals))
                        foreach(var site in BesideGrazers(home))
                        {
                            spot=site;
                            landings++;
                            Arrive(spot.North,spot.Deck,spot.East);
                            if(LeadsHerd(animals) || landings>40) break;
                        }
                    if(!LeadsHerd(animals))
                    {
                        Check(false,$"world {world} has no grazing herd after {landings} landings");
                        continue;
                    }
                    double east=spot.East,north=spot.North;
                    float altitude=spot.Deck;
                    CheckFamilies(animals);
                    var ids=new HashSet<uint>();
                    int suitable=0;
                    for(int i=0;i<animals.Count;i++)
                    {
                        var a=animals[i];
                        float ground=a.Position.y+altitude;
                        bool supported=OceanWorld.TryFloor(a.East,a.North,out float bed) && Mathf.Abs(bed-ground)<.02f;
                        if(!ids.Add(a.Id) || !supported || !float.IsFinite(a.Phase) ||
                            !(a.Normal.y>.75f && a.Scale>0 && a.Forward.sqrMagnitude>.99f) ||
                            ground+OpenOcean.Draft<=OceanWorld.Waterline(a.East,a.North) ||
                            OceanWorld.OverlapsRock(a.East,a.North,1))
                            throw new InvalidOperationException($"Invalid {a.Name} pose or support at {a.Position} on world {world}");
                        if(a.Predator) continue;
                        var site=Habitat.Sample(a.East,a.North,ground,a.Normal);
                        if(a.BodyPlan==0?site.Grass>=.19f && site.Moisture>=.44f:site.Soil>=.22f || site.Cracks>=.46f) suitable++;
                    }
                    Check(suitable>0,$"world {world} has {ids.Count} grounded animals with {suitable} on local forage at landing {landings}");
                    CheckWoods(animals,plants,world);
                    void Repopulate()
                    {
                        // Leave and re-enter the stream to start from the same
                        // animals without lingering alarms from the last trial.
                        e.Local.ManualEntry(east/OceanWorld.Radius,north/OceanWorld.Radius,1200,Vector3.zero);
                        animals.Tick(.05f,false);
                        e.Local.ManualEntry(east/OceanWorld.Radius,north/OceanWorld.Radius,altitude,Vector3.zero);
                        for(int i=0;i<30;i++) animals.Tick(1f/60,false);
                    }
                    {
                        var gaze=e.eyes.transform.rotation;
                        e.eyes.transform.rotation=Quaternion.LookRotation(animals[0].Position-e.eyes.transform.position);
                        animals.Tick(0);
                        e.eyes.transform.rotation=gaze;
                        Check(animals.Rendered>0 && animals.Rendered<=animals.Count+animals.Distant,"Vesper animals in view reach the renderer");
                        var target=animals[0];
                        e.EcologyStation(Expedition.Station.Walking);
                        motor.enabled=false;
                        var behind=target.Position-Vector3.ProjectOnPlane(target.Forward,Vector3.up).normalized*5;
                        if(!Physics.Raycast(behind+Vector3.up*8,Vector3.down,out var floor,12,
                            Physics.DefaultRaycastLayers,QueryTriggerInteraction.Ignore))
                            throw new InvalidOperationException($"No support behind {target.Name} at {behind}");
                        e.transform.position=floor.point;
                        float initial=Vector3.Distance(e.transform.position,target.Position);
                        float peak=0;
                        // One that was lying down has to get up first.
                        for(int i=0;i<150;i++)
                        {
                            animals.Tick(1f/60,false);
                            peak=Mathf.Max(peak,animals[0].Speed);
                        }
                        var fleeing=animals[0];
                        float distance=Vector3.Distance(fleeing.Position,e.transform.position);
                        Check(e.Outside && target.Id==fleeing.Id && target.Alarm<.5f && fleeing.Alarm>.65f &&
                            fleeing.Phase!=target.Phase && distance>initial+.1f,
                            $"{target.Name} {target.Id} at {target.Position} facing {target.Forward} flees to {fleeing.Position} " +
                            $"at up to {peak:F2} m/s with {fleeing.Alarm:P0} alarm, distance {initial:F2} to {distance:F2} m " +
                            $"from walker on {floor.collider.name} at {floor.point}");
                        e.EcologyStation(Expedition.Station.Helm);
                        Repopulate();
                        CheckAlarmRelay(e);
                        Repopulate();
                        // Put a trunk in the escape path. The real landing
                        // corridor intentionally excludes obstructing rocks.
                        target=animals[0];
                        e.EcologyStation(Expedition.Station.Walking);
                        motor.enabled=false;
                        var site=target.Position-Vector3.forward*5;
                        if(!Physics.Raycast(site+Vector3.up*5,Vector3.down,out var support,10,
                            Physics.DefaultRaycastLayers,QueryTriggerInteraction.Ignore))
                            throw new InvalidOperationException($"No ground on the approach to {target.Name}");
                        e.transform.position=support.point;
                        e.weather.Simulate(e,1f/60); // Trunks count only near the observer
                        // The shared escape route can avoid an obstacle before
                        // the individual planner needs a detour. First measure
                        // the path in clear air, then block an actual crossing.
                        const int leadTicks=18;
                        for(int i=0;i<leadTicks;i++) animals.Tick(1f/60,false);
                        var approach=animals[0].Position;
                        // The leader may first have to pivot away from its food.
                        // Use an actual point 3.6 m ahead, independent of turn duration.
                        int ticks=0;
                        while(ticks<300 && Vector3.Distance(animals[0].Position,approach)<3.6f)
                        {
                            animals.Tick(1f/60,false);
                            ticks++;
                        }
                        var crossing=animals[0].Position;
                        Check(Vector3.Distance(crossing,approach)>=3.6f,
                            $"{target.Name} clear path from {approach} reaches {crossing} in {ticks/60f:F2} s");
                        e.EcologyStation(Expedition.Station.Helm);
                        Repopulate();
                        e.EcologyStation(Expedition.Station.Walking);
                        motor.enabled=false;
                        e.transform.position=support.point;
                        e.weather.Simulate(e,1f/60);
                        var trunk=new GameObject("Test trunk");
                        trunk.SetActive(false);
                        trunk.transform.position=crossing+Vector3.up;
                        trunk.AddComponent<BoxCollider>().size=new(.6f,4,.6f);
                        trunk.AddComponent<FloraTrunk>();
                        int prior=animals.Detours;
                        float clearance=float.MaxValue;
                        var last=target.Position;
                        float path=0,peakTurn=0,stalled=0,longest=0;
                        var obstacles=new Collider[12];
                        // Allow a full pivot, deceleration and new stride
                        // without relaxing clearance or net travel.
                        for(int i=0;i<420;i++)
                        {
                            if(i==leadTicks)
                            {
                                if(animals[0].Id!=target.Id || Vector3.Distance(animals[0].Position,approach)>.02f)
                                    throw new InvalidOperationException($"{target.Name} replay diverged: expected {approach}, got {animals[0].Position}");
                                trunk.SetActive(true);
                                Physics.SyncTransforms();
                            }
                            animals.Tick(1f/60,false);
                            var a=animals[0];
                            if(i>=leadTicks) clearance=Mathf.Min(clearance,Vector3.Distance(a.Position,crossing));
                            path+=Vector3.Distance(a.Position,last);
                            peakTurn=Mathf.Max(peakTurn,Mathf.Abs(a.TurnRate));
                            stalled=a.Speed<.05f?stalled+1f/60:0;
                            longest=Mathf.Max(longest,stalled);
                            last=a.Position;
                            int count=Physics.OverlapSphereNonAlloc(a.Position+Vector3.up*.77f,.62f*a.Scale,obstacles,
                                Physics.DefaultRaycastLayers,QueryTriggerInteraction.Ignore);
                            for(int j=0;j<count;j++)
                                if(obstacles[j].name=="Fractured basalt" || obstacles[j].TryGetComponent<FloraTrunk>(out _))
                                    throw new InvalidOperationException($"{a.Name} intersected {obstacles[j].name} at {a.Position}");
                            if(OceanWorld.OverlapsRock(a.East,a.North,1.1f))
                                throw new InvalidOperationException($"Animal {a.Id} entered rock at {a.Position}");
                        }
                        trunk.SetActive(false);
                        Object.Destroy(trunk);
                        float moved=Vector3.Distance(target.Position,animals[0].Position);
                        Check(clearance>1 && moved>Vector3.Distance(target.Position,crossing) && peakTurn is >.1f and <3.1f,
                            $"trunk blocks original escape path at {crossing}, nearest approach {clearance:F2} m, " +
                            $"{animals.Detours-prior} detours, peak turn {peakTurn:F2} rad/s, longest stop {longest:F2} s, " +
                            $"leader moves {moved:F2} m on a {path:F2} m path from {target.Position} to {last}");
                        e.EcologyStation(Expedition.Station.Helm);
                        Repopulate();
                    }
                    CheckHerd(e,plants);
                    CheckWoods(animals,plants,world);
                    CheckCaught(animals,plants);
                    e.Local.ManualEntry(east/OceanWorld.Radius,north/OceanWorld.Radius,300,Vector3.zero);
                    e.Marine.Tick(.1f,false);
                    animals.Tick(.1f,false);
                    Check(e.Marine.Count==0 && !radar.Operating && radar.Count==0 && radar.LoadKW==0,
                        $"world {world} scanner drops returns above its {e.ObservedHull.WildlifeRange} m range");
                }
                // Only Vesper favours landings near herds. Follow the cold rim family
                // from LowmaneChecks at the current hour on Lumen.
                OceanWorld.World=2;
                {
                    const uint family=463751136;
                    LifeAtlas.Survey(LifeAtlas.DemeOf(family));
                    if(!LifeScript.Where(family,LifeClock.Now,out var plan) || !BesideHerd(plan,out var site))
                        throw new InvalidOperationException($"No landing beside Lumen Lowmane family {family} at {LifeClock.Now}");
                    Arrive(site.North,site.Deck,site.East);
                    CheckFamilies(animals);
                    int nearby=0,reached=0,close=0;
                    for(int i=0;i<animals.Count;i++)
                    {
                        var a=animals[i];
                        if(a.Position.magnitude<LifeDetector.IdentificationRange-6) close++;
                        if(a.Position.magnitude<e.ObservedHull.WildlifeRange-10) reached++;
                        if(!OceanWorld.TryFloor(a.East,a.North,out float floor) ||
                            Mathf.Abs(floor-site.Deck-a.Position.y)>.02f)
                            throw new InvalidOperationException($"Invalid {a.Name} on Lumen at {a.Position}");
                        if(a.Species==FaunaKinds.Lowmane && a.Herd==family) nearby++;
                    }
                    for(int i=0;i<90;i++) radar.Tick(e,animals,1f/30);
                    int named=0;
                    for(int i=0;i<radar.Count;i++) if(radar[i].Name!=null && radar[i].Activity!=null) named++;
                    Check(nearby>=2 && (radar.Count>0 || reached==0) && (named>0 || close==0),
                        $"Lumen landing has {nearby} Lowmanes in sight, {reached} within reach of the scanner and {close} of them close, and {radar.Count} real returns, {named} with a name");
                }
                // Rime lake life lives outside the herd and marine fields.
                OceanWorld.World=3;
                var ice=LandingSite.Find(SessionSeed);
                Arrive(ice.North,ice.Deck,ice.East);
                radar.Tick(e,animals,LifeDetector.SweepSeconds);
                Check(animals.Count==0 && e.Marine.Count==0 && radar.Count==0,
                    $"Rime landing has {animals.Count} herd animals, {e.Marine.Count} swimmers and {radar.Count} scanner returns");
                OceanWorld.World=0;
                LandingSite.Find(SessionSeed);
                radar.Enabled=false;
                // A first landing can face climbers, which have checks of their own. The
                // strides and distances here are those of a grazer on open ground.
                // Most hours of a herd's day are for something else than grazing.
                bool Grazing()
                {
                    if(animals.Count==0 || animals[0].Species!=0) return false;
                    uint herd=animals[0].Herd;
                    double clock=BinarySystem.Time;
                    bool both=false;
                    for(int tick=0;tick<1200 && !both;tick++)
                    {
                        BinarySystem.Advance(1/60d);
                        animals.Tick(1f/60,false);
                        bool watching=false,grazing=false;
                        for(int i=0;i<animals.Count;i++)
                        {
                            var a=animals[i];
                            if(a.Herd!=herd) continue;
                            watching|=a.Sentinel && a.Watching;
                            grazing|=a.Graze>.75f && a.Act==FaunaAct.Graze;
                        }
                        both=watching && grazing;
                    }
                    BinarySystem.Reset(clock);
                    return both;
                }
                var meadow=home;
                bool found=false;
                for(uint seed=1;seed<40 && !found;seed++)
                {
                    Arrive(meadow.North,meadow.Deck,meadow.East);
                    if(found=Grazing()) Arrive(meadow.North,meadow.Deck,meadow.East);
                    else meadow=LandingSite.Find(seed);
                }
                Check(found,"a landing beside a grazing herd");
                if(found) CheckHerdRecovery(e,plants);
                LandingSite.Find(SessionSeed);
            }
            finally
            {
                OceanWorld.World=origin;
                BinarySystem.Reset(epoch);
                LifeLedger.Load(ledger);
                e.Local.Park(LandingSite.Find(SessionSeed));
                e.StopTurn(home.Pose);
                radar.Enabled=enabled;
                e.EcologyStation(Expedition.Station.Helm);
            }
        }
    }
}
#endif
