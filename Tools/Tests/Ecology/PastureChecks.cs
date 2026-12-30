#if UNITY_EDITOR
using System;
using System.Collections;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using UnityEngine;
using static Heliopause.FaunaKinds;
using Random=System.Random;

namespace Heliopause
{
    public sealed partial class FaunaField
    {
        // Stage an adult from this herd at a rooted tuft. The hold uses
        // the same sight line, eligibility and claim as a walker.
        internal void SettleHart(RunChecks.Planting t,Vector2 face)
        {
            int i=0;
            while(i<Count && (animals[i].pose.Herd!=t.home.key || animals[i].pose.Age!=FaunaAge.Adult || animals[i].pose.Dependents!=0)) i++;
            if(i==Count) throw new InvalidOperationException("No independent adult");
            ref var p=ref animals[i].pose;
            var reach=face*(Forage.Reach(p.Species)*p.Scale);
            p.East=t.east-reach.x;
            p.North=t.north-reach.y;
            p.Position=t.At(p.East,p.North,0);
            p.Normal=inverse*Vector3.up;
            p.Speed=p.Trust=p.Alarm=0;
            p.Running=false;
            var feet=game.transform.position;
            var eye=game.eyes.transform.position;
            var ray=new Ray(eye,(p.Position+p.Normal*(.88f*p.Scale)-eye).normalized);
            if(ReachPair(0,ray,feet,0,out _)) throw new InvalidOperationException("Untrusted claim");
            LifeLedger.Judge(p.Herd,.4f);
            p.Trust=LifeLedger.Trust(p.Herd);
            void CheckHint(string expected,uint claim)
            {
                foreach(int peer in new[]{0,1})
                    if(!AtHart(ray,feet,peer,out var home,out var shown) || shown!=expected || home.claim.first!=claim)
                        throw new InvalidOperationException($"Peer {peer} expected {expected} ({claim}), got {shown} ({home.claim.first})");
            }
            var plug=t.Plug;
            flora.sedgeBeds.Remove(plug.Bed);
            CheckHint("Reedhart     Plant sedge within 5 m",0);
            flora.sedgeBeds.Add(plug.Bed,t.donor);
            var fresh=plug;
            fresh.time=game.EcologyTime;
            flora.sedges[t.donor]=fresh;
            CheckHint("Reedhart     Sedge taking root",0);
            flora.sedges[t.donor]=plug;
            CheckHint("Hold E   Claim Reedhart here",p.Id);
            if(!ReachPair(0,ray,feet,0,out var reachPair) || reachPair.key!=p.Id)
            {
                AimPair(ray,out var hint);
                throw new InvalidOperationException("Cannot claim adult "+hint);
            }
            game.eyes.transform.rotation=Quaternion.LookRotation(ray.direction,inverse*Vector3.up);
        }
    }

    public sealed partial class FloraField
    {
        internal CrewPlants.Change[] NitrogenBeds(RunChecks.Planting t,Func<Vector3[],bool> clear)
        {
            // Look outward from a real flower for three level, empty sites.
            var beds=new CrewPlants.Change[3];
            var roots=new Vector3[3];
            foreach(var patch in layers[3].patches)
            {
                if(!patch.flowers) continue;
                foreach(ref readonly var flower in patch.plants[..patch.count])
                {
                    if(!flower.bloom) continue;
                    int col=patch.x*GrassRows+flower.site%GrassRows,row=patch.z*GrassRows+flower.site/GrassRows;
                    for(int angle=0;angle<12;angle++)
                    {
                        int count=0;
                        for(int i=0;i<3;i++)
                        {
                            int u=col+Mathf.RoundToInt((5-i*2)*Mathf.Cos(angle*Mathf.PI/6));
                            int v=row+Mathf.RoundToInt((5-i*2)*Mathf.Sin(angle*Mathf.PI/6));
                            int x=Mathf.FloorToInt(u/(float)GrassRows),z=Mathf.FloorToInt(v/(float)GrassRows);
                            var site=(x,z,u-x*GrassRows+(v-z*GrassRows)*GrassRows);
                            SedgePoint(site,out double e,out double n);
                            if(Math.Abs(e-t.east)>10 || Math.Abs(n-t.north)>10 || ShootAt(site,out var at)>=0 ||
                                at==null || KnotRoots(site)!=(i==2) || BedReading(site,out bool ok,true)==null || !ok) break;
                            var plug=t.rooted;
                            (plug.x,plug.z,plug.site)=site;
                            (plug.bedX,plug.bedZ,plug.bedSite)=site;
                            roots[i]=t.At(e,n,0);
                            beds[count++]=plug;
                        }
                        if(count!=3 || !clear(roots)) continue;
                        for(int i=0;i<3;i++)
                        {
                            PutSedge(beds[i]);
                            beds[i].carrier=0;
                        }
                        return beds;
                    }
                }
            }
            throw new InvalidOperationException("No open sight line to three meadow beds");
        }
    }

    // Ribbon Sedge set beside a real wild herd of the atlas, by the moves a player has,
    // and then nothing but the herd's own rules.
    public static partial class RunChecks
    {
        internal static void CheckNitrogen(FloraField field,CrewPlants.Change[] beds)
        {
            using var stream=new MemoryStream();
            using var writer=new BinaryWriter(stream);
            writer.Write((byte)beds.Length);
            foreach(var bed in beds) field.sedges[bed.Donor].Write(writer);
            field.RestoreDamage(field.CaptureDamage());
            stream.Position=0;
            using var reader=new BinaryReader(stream);
            var guest=new CrewPlants.Change[beds.Length];
            Check(CrewPlants.Decode(reader,guest)==3,"guest decodes three beds");
            for(int i=0;i<3;i++)
            {
                var saved=field.sedges[beds[i].Donor];
                Check(saved.deficit==(i==0?50:i==1?40:0) && saved.deficit==guest[i].deficit &&
                    guest[i].composted==saved.composted && guest[i].Bed==saved.Bed,"same soil after save and guest replay");
            }
            Debug.Log("LOOK nitrogen save and guest passed");
        }

        internal static void CheckCompost(Expedition game,FloraField field,CrewPlants.Change plain,CrewPlants.Change bed)
        {
            Check(!FloraField.SedgeClimate(1,1,0,20) && !FloraField.SedgeClimate(1,1,2,0) &&
                !FloraField.SedgeClimate(.4f,1,2,20) && !FloraField.SedgeClimate(1,.3f,2,20),
                "no compost in water, frost, shade or dry ground");
            var store=game.Pack.Store;
            const Inventory.Tool compost=Inventory.Tool.Compost;
            store.Put(compost,2,-1,Inventory.BeltSize);
            int before=store.Holds(compost);
            var wrong=bed;
            (wrong.bedX,wrong.bedZ,wrong.bedSite)=plain.Bed;
            Check(!field.Spread(wrong,true,out _) && store.Holds(compost)==before,"wrong bed keeps the compost");
            Check(field.Spread(bed,true,out var fed) && !field.Spread(bed,true,out _) &&
                store.Holds(compost)==before-1,"one dose, no stacking");
            var saved=field.CaptureDamage();
            field.RestoreDamage(saved);
            Check(field.sedges[bed.Donor].deficit==fed.deficit && field.sedges[bed.Donor].shoots==fed.shoots &&
                field.sedges[bed.Donor].composted && !field.sedges[plain.Donor].composted,"save keeps both soil states");
            CheckCompostGuest(fed,game.EcologyTime);
        }

        internal static void CheckCompostGuest(CrewPlants.Change fed,double now)
        {
            using var stream=new MemoryStream();
            using var writer=new BinaryWriter(stream);
            writer.Write((byte)1);
            fed.Write(writer);
            stream.Position=0;
            using var reader=new BinaryReader(stream);
            var packet=new CrewPlants.Change[1];
            Check(CrewPlants.Decode(reader,packet)==1 && packet[0].deficit==fed.deficit && packet[0].shoots==fed.shoots &&
                packet[0].composted && packet[0].Bed==fed.Bed &&
                packet[0].Blades(now,visible:true)==fed.Blades(now,visible:true) &&
                packet[0].Blades(now+300)==fed.Blades(now+300),"guest sees the treated bed and recovery");
        }

        internal sealed class Planting
        {
            public Expedition game;
            public FloraField plants;
            public HerdHome home;
            public Vector2 away;            // From the herd to the tuft and on to the player, down the wind
            public double east,north,feetEast,feetNorth;
            public (int,int,int) donor;
            public CrewPlants.Change rooted; // The record before anyone has eaten
            public double pressed;
            public float gap;               // From the nearest of the herd when the soil was pressed
            public uint guest;              // The one that comes
            public string fault;

            public CrewPlants.Change Plug => plants.sedges[donor];
            public float Blades => Plug.Blades(game.EcologyTime);
            public double Since => game.EcologyTime-pressed;

            public Vector3 At(double e,double n,float up)
            {
                if(!OceanWorld.TryFloor(e,n,out float y)) y=OceanWorld.IntactHeight(e,n);
                return Quaternion.Inverse(game.Rotation)*new Vector3((float)(e-game.Latitude*OceanWorld.Radius),y+up-game.Local.Position.y,(float)(n-game.SurfaceAngle*OceanWorld.Radius));
            }

            public void Stand(bool crouched)
            {
                typeof(Footing).GetField("stance",System.Reflection.BindingFlags.Instance|System.Reflection.BindingFlags.NonPublic).SetValue(game.Feet,crouched?1f:0f);
                game.transform.position=At(feetEast,feetNorth,0);
                var eye=At(feetEast,feetNorth,crouched?1.05f:1.65f);
                game.eyes.transform.SetPositionAndRotation(eye,Quaternion.LookRotation(At(east,north,.5f)-eye,Quaternion.Inverse(game.Rotation)*Vector3.up));
            }

            public void Live(bool crouched,int tick)
            {
                BinarySystem.Advance(Step);
                if(tick%10==0) game.weather.Simulate(game,Step);
                Stand(crouched);
                if(tick%10==0) plants.Refresh(false);
                game.Fauna.Tick(Step,false);
            }

            // Metres from the tuft to the nearest of the herd.
            public float Nearest(out int who)
            {
                who=-1;
                float best=float.PositiveInfinity;
                for(int i=0;i<game.Fauna.Count;i++)
                {
                    var p=game.Fauna[i];
                    if(p.Herd!=home.key) continue;
                    float d=new Vector2((float)(east-p.East),(float)(north-p.North)).magnitude;
                    if(d<best) (best,who)=(d,i);
                }
                return best;
            }

            public string Herd() => string.Join(" ",Enumerable.Range(0,game.Fauna.Count).Select(i=>game.Fauna[i]).Where(p=>p.Herd==home.key)
                .Select(p=>FormattableString.Invariant($"{p.Act}/{new Vector2((float)(east-p.East),(float)(north-p.North)).magnitude:F0}m/{p.Hunger:F1}{(p.Running?"!":"")}")));
        }

        // Lift, set and press 40 m from the middle of a feeding herd, on the side away
        // from the wind, then walk off for `retreat` metres more.
        internal static IEnumerable Plant(Expedition game,int seed,float retreat,bool crouched,Action<Planting> done)
        {
            var t=new Planting{game=game,plants=game.weather.GetComponent<FloraField>()};
            done(t);
            OceanWorld.World=0;
            game.enabled=false;
            t.plants.ClearHistory();
            LifeAtlas.Forget();
            if(!Bench(0,LifeStation.Feed,seed,out t.home,out double start,out _,out _)) { t.fault="no herd"; yield break; }
            BinarySystem.Reset(start+175);
            LifeScript.Where(t.home,start+175,out var plan);
            void Land(double e,double n)
            {
                OceanWorld.TryLand(e,n,out float deck,out _);
                game.Local.ManualEntry(e/OceanWorld.Radius,n/OceanWorld.Radius,deck+1.4f,Vector3.zero);
                game.weather.DebugPanel.Set(game,WeatherPreset.Clear);
                game.weather.Simulate(game,1f/60);
            }
            Land(plan.East,plan.North+150);
            typeof(Expedition).GetMethod("SetStation",System.Reflection.BindingFlags.Instance|System.Reflection.BindingFlags.NonPublic|System.Reflection.BindingFlags.Public).Invoke(game,new object[]{Expedition.Station.Walking});
            LifeAtlas.Tick(plan.East,plan.North,1e9f);
            var wind=game.weather.Airflow.SurfaceWind;
            t.away=new Vector2(wind.x,wind.z).normalized;
            if(t.away==Vector2.zero) t.away=Vector2.up;
            // Sideways of the wind where straight down it is wood, water or a steep.
            bool open=false;
            for(int k=0;k<9 && !open;k++)
            {
                float turn=(k%2==0?1:-1)*((k+1)/2)*.25f,c=Mathf.Cos(turn),s=Mathf.Sin(turn);
                var way=new Vector2(c*t.away.x+s*t.away.y,c*t.away.y-s*t.away.x);
                open=true;
                for(float d=30;d<=40+retreat && open;d+=6)
                    open=LifeLand.Sample(plan.East+way.x*d,plan.North+way.y*d,out var g) && g.Water>.8f && g.Slope<14 && g.Canopy<.3f;
                if(open) t.away=way;
            }
            if(!open) { t.fault="no open ground down the wind"; yield break; }
            (t.east,t.north)=(plan.East+t.away.x*40,plan.North+t.away.y*40);
            Land(t.east+t.away.x*110,t.north+t.away.y*110);
            (t.feetEast,t.feetNorth)=(t.east,t.north);
            for(int i=0;i<90;i++) { game.weather.Simulate(game,1f/60); t.Stand(true); t.plants.Refresh(false); if(i%6==0) yield return null; }
            double born=Time.realtimeSinceStartupAsDouble+.8;
            while(Time.realtimeSinceStartupAsDouble<born) yield return null;
            Physics.SyncTransforms();
            // A donor from anywhere near, a bed as close to the chosen spot as one is found.
            CrewPlants.Change lift=default,set=default;
            for(int i=0;i<4000;i++)
            {
                double a=i*2.4,r=1.5+.3*Math.Sqrt(i);
                if(t.plants.AimSedge(t.east+r*Math.Cos(a),t.north+r*Math.Sin(a),out var found,out _) && !found.bloom && found.size>Mathf.Max(.6f,lift.size) && found.clipped>=1) lift=found;
            }
            if(lift.kind==0) { t.fault="no sedge grows here"; yield break; }
            t.plants.MoveSedge(lift);
            for(int i=0;i<4000 && set.kind==0;i++)
            {
                double a=i*2.4,r=.2*Math.Sqrt(i);
                if(t.plants.AimSedge(t.east+r*Math.Cos(a),t.north+r*Math.Sin(a),out var found,out _) && found.suitable) set=found;
            }
            if(set.kind==0) { t.fault="no bed where it would root"; yield break; }
            t.plants.MoveSedge(set);
            FloraField.SedgePoint(set.Bed,out t.east,out t.north);
            t.donor=lift.Donor;
            var press=t.Plug;
            press.carrier=-2;
            t.plants.MoveSedge(press);
            t.pressed=game.EcologyTime;
            t.rooted=t.Plug;
            // The herd as it stands, with him on his knees over the soil for ten seconds.
            (t.feetEast,t.feetNorth)=(t.east+t.away.x*.8,t.north+t.away.y*.8);
            int tick=0;
            for(;tick<200;tick++) { t.Live(true,tick); if(tick%50==0) yield return null; }
            t.gap=t.Nearest(out _);
            for(float gone=0;gone<retreat;gone+=1.3f*Step,tick++)
            {
                (t.feetEast,t.feetNorth)=(t.east+t.away.x*(.8+gone),t.north+t.away.y*(.8+gone));
                t.Live(crouched,tick);
                if(tick%50==0) yield return null;
            }
        }

        // Nine of ten within five minutes of the last push on the soil. The guest learns
        // of a bite from the bytes that this one sends. HELIOPAUSE_PASTURE=700,5,0 takes a
        // share of it: the first seed, tries with him well away, tries with him beside it.
        [EcologyCheck]
        static IEnumerator PlantedBite(Expedition game)
        {
            string kept=LifeLedger.Save();
            var part=(Environment.GetEnvironmentVariable("HELIOPAUSE_PASTURE") is {Length:>0} asked?asked:"700,10,4").Split(',').Select(int.Parse).ToArray();
            foreach(bool near in new[]{false,true})
            {
                int tries=0,eaten=0,want=part[near?2:1];
                bool shared=near;
                for(int seed=part[0];seed<part[0]+60 && tries<want;seed++)
                {
                    LifeLedger.Clear();
                    Planting t=null;
                    // Standing in the open six metres behind the tuft is too near.
                    foreach(var step in Plant(game,seed,near?6:26,!near,x=>t=x)) yield return step;
                    if(t.fault==null && t.Nearest(out _)>200) t.fault="the herd never came on stage";
                    if(t.fault!=null) { Debug.Log($"LIFE pasture seed {seed}: {t.fault}"); continue; }
                    tries++;
                    double first=-1,set=-1;
                    float closest=float.PositiveInfinity,farthest=0;
                    var sent=new List<CrewPlants.Change>();
                    CrewPlants.Change last=default;
                    uint guest=0;
                    int tick=0,runs=0;
                    for(;t.Since<300;tick++)
                    {
                        t.Live(!near,tick);
                        sent.Clear();
                        t.plants.CollectBrowse(sent,false);
                        foreach(var c in sent) if(c.kind==CrewPlants.Change.Sedge && c.Bed==t.Plug.Bed) last=c;
                        float d=t.Nearest(out int who);
                        if(who>=0)
                        {
                            closest=Mathf.Min(closest,d);
                            farthest=Mathf.Max(farthest,d);
                            var p=game.Fauna[who];
                            if(p.Running) runs++;
                            if(first<0 && t.Plug.clipped<1) (first,guest)=(t.Since,p.Id);
                        }
                        if(set<0 && t.Plug.clipped<.35f) { set=t.Since; break; }
                        if(tick%100==0) yield return null;
                    }
                    if(set>=0) eaten++;
                    Debug.Log(FormattableString.Invariant($"LIFE pasture seed {seed} herd {t.home.key} at {t.east:F1},{t.north:F1} time {t.pressed:F0}, {(near?"he stands 6 m off":"he kneels 26 m off")}: nearest {t.gap:F0} m when pressed, {(first>=0?$"first bite after {first:F0} s, short after {set:F0} s by {guest}":"no bite")}, closest {closest:F1} m, {runs*Step:F0} s of flight, blades {t.Blades:F2}, wind {game.weather.Airflow.SurfaceWind.magnitude:F1}, {t.Herd()}"));
                    if(shared || set<0) continue;
                    shared=true;
                    // What a guest has: the tuft as it was pressed, and the packet.
                    float here=t.Blades;
                    using var stream=new MemoryStream();
                    using var writer=new BinaryWriter(stream);
                    writer.Write((byte)1);
                    last.Write(writer);
                    stream.Position=0;
                    var got=new CrewPlants.Change[1];
                    using var reader=new BinaryReader(stream);
                    Check(CrewPlants.Decode(reader,got)==1,"the bite is a sound packet");
                    t.plants.PutSedge(t.rooted);
                    Check(t.Blades==1,"the guest's tuft stands in full before it");
                    t.plants.PutSedge(got[0]);
                    Check(Mathf.Abs(t.Blades-here)<.02f,$"the guest sees the same short tuft, {t.Blades:F2} and {here:F2}");
                    double sun=game.EcologyTime;
                    Check(t.Plug.Blades(sun+300,visible:true)<.7f,"five minutes later it is still short");
                    Check(t.Plug.Blades(sun+1200)<.9f,"fresh shoots cannot supply another cut after twenty minutes");
                    // A 5 g cut on 64/484 m² needs 49,686 seconds of light.
                    const float bare=FloraField.Stubble;
                    Check(FloraField.Bundle==1 && FloraField.SedgeStock(bare,49685)<.9f &&
                        FloraField.SedgeStock(bare,49686)>=.9f,"one dry unit grows on the area of one root");
                    Check(FloraField.SedgeStock(.6f,0)==.6f && FloraField.SedgeStock(bare,86400)==1,
                        "a partial bite keeps its balance in darkness and a full tuft stores no surplus");
                    Check(t.Plug.Blades(sun+SolarSystem.DayOf(0))==1,"a day later it has grown again");
                }
                Check(tries==want && (near?eaten==0:eaten>=want-1),near?$"none of {tries} herds comes with him standing beside it ({eaten} did)":$"{eaten} of {tries} herds eat the planted tuft within five minutes");
            }
            game.weather.GetComponent<FloraField>().ClearHistory();
            LifeLedger.Load(kept);
            game.enabled=true;
        }
    }
}
#endif
