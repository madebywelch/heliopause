#if UNITY_EDITOR
using System;
using System.IO;
using System.Linq;
using Change=Heliopause.CrewPlants.Change;

namespace Heliopause
{
    public sealed partial class FloraField
    {
        // Start at the wild view's mature shrub and wait for its next seedling.
        internal (double e,double n,float ground) CheckKeepnutMove(double e,double n)
        {
            if(AimSedge(e,n,out var lift,out string hint) || !lift.Shrub || hint==null || !hint.Contains("too large"))
                throw new InvalidOperationException("Adult Keepnut offered for lifting");
            lift.carrier=3;
            if(AcceptSedge(ref lift,3)) throw new InvalidOperationException("Host accepted an adult");
            int index=ShootAt(lift.Bed,out var patch);
            var original=patch.plants[index];
            BinarySystem.Advance((1.02-original.ecology.Age)*original.ecology.LifetimeSeconds);
            Nourish(patch,1);
            if(!AimSedge(e,n,out lift,out _) || !lift.Shrub) throw new InvalidOperationException("No seedling");
            lift.carrier=3;
            if(!AcceptSedge(ref lift,3)) throw new InvalidOperationException("Guest lift");
            Grow(patch,patch.x,patch.z,1,layers[1]);
            if(ShootAt(lift.Donor,out _)>=0) throw new InvalidOperationException("Donor grew back");
            RestoreDamage(CaptureDamage());
            var recovered=sedges[lift.Donor];
            if(recovered.carrier!=Change.Parked) throw new InvalidOperationException("Guest case lost");
            recovered.carrier=0;
            if(!AcceptSedge(ref recovered,0)) throw new InvalidOperationException("Recover case");
            BinarySystem.Advance(90);
            RestoreDamage(CaptureDamage());
            if(!InHand(out var held) || held.ShrubClock(game.EcologyTime)!=lift.bitten)
                throw new InvalidOperationException("Cold sleep advanced age");
            int gaps=0;
            string last=null;
            foreach(var stand in layers[1].patches.OrderBy(p=>Math.Abs(p.x*(double)ShrubSide-east)+Math.Abs(p.z*(double)ShrubSide-north)))
            for(int i=0;i<ShrubRows*ShrubRows;i++)
            {
                if(stand.x==int.MinValue) continue;
                var site=(stand.x,stand.z,i+Change.ShrubTag);
                if(site==lift.Donor || ShootAt(site,out _)>=0) continue;
                SedgePoint(site,out double u,out double v);
                if(!AimSedge(u,v,out var set,out last) || set.Bed!=site) continue;
                gaps++;
                if(!set.suitable) continue;
                if(!AcceptSedge(ref set,0)) throw new InvalidOperationException("Set Keepnut");
                SedgePoint(set.Bed,out double x,out double z);
                var bed=layers[1].At(set.bedX,set.bedZ);
                Grow(bed,set.bedX,set.bedZ,1,layers[1]);
                if(!AimSedge(x,z,out var press,out _) || press.carrier!=-2 || !AcceptSedge(ref press,0))
                    throw new InvalidOperationException("Press Keepnut");
                RestoreDamage(CaptureDamage());
                Grow(bed,set.bedX,set.bedZ,1,layers[1]);
                int at=ShootAt(set.Bed,out _);
                var young=bed.plants[at];
                BinarySystem.Advance(RootSeconds+original.ecology.LifetimeSeconds*.065);
                Nourish(bed,1);
                var grown=bed.plants[at];
                if(young.lineageSite!=original.lineageSite || young.shrub!=original.shrub || grown.scale<=young.scale)
                    throw new InvalidOperationException("Shrub lineage or growth lost");
                if(AimSedge(x,z,out var again,out hint) || !again.Shrub || hint==null || !hint.Contains("too large") ||
                    AcceptSedge(ref again,0)) throw new InvalidOperationException("Grown transplant offered for lifting");
                UnityEngine.Debug.Log($"LOOK Keepnut guest lift, case recovery, save, set, press and growth {young.scale:F3} to {grown.scale:F3}");
                return (x,z,grown.ground);
            }
            throw new InvalidOperationException($"No lit damp bed in {gaps} gaps. Last reading {last}");
        }

        internal bool DistantHarvest()
        {
            // The Tidewillow edge of keepnut-cost, outside the landing ring.
            int year=FirstYear;
            int mature=0,rich=0,lean=0,buried=0,free=0;
            KeepnutCrop.Cache? first=null;
            for(int z=102;z<=122;z++)
            for(int x=-565;x<=-545;x++)
            {
                var patch=layers[1].At(x,z);
                if(patch.x==x && patch.z==z) continue;
                var crop=NutCrop(x,z,year);
                var stand=Nuts(x,z,year);
                int count=stand.born.Keys.Count(k=>stand.Age(k)>=2);
                mature+=count;
                if(count>=4) rich++;
                if(count>=7) lean++;
                free+=stand.gaps.Count;
                buried+=crop.buried.Count;
                foreach(var cache in crop.buried)
                {
                    if(double.IsPositiveInfinity(cache.recovered)) first??=cache;
                }
            }
            string totals=$"{mature} mature, {rich} full patches, {lean} lean, {free} gaps, {buried} buried";
            UnityEngine.Debug.Log(totals);
            if(first is not KeepnutCrop.Cache found) throw new InvalidOperationException(totals);
            var root=found.trip.source;
            var take=new Change{kind=Change.Nuts,seed=seed,x=root.Item1,z=root.Item2,site=root.Item3,time=year};
            NutPoint(root,out double e,out double n);
            var pilot=new CrewFrame{Grounded=true,Outside=true,Spot=new Place(0,e,n,1)};
            if(!take.WithinReach(default,pilot)) throw new InvalidOperationException("visitor on foot");
            pilot.Spot=new Place(0,e+10,n,1);
            if(take.WithinReach(default,pilot)) throw new InvalidOperationException("visitor out of reach");
            BinarySystem.Reset(found.trip.when);
            int half=Keepnut.Half(seed,year);
            if(!Pick(take,out int picked) || picked!=half || Pick(take,out _))
                throw new InvalidOperationException($"pick {root}, {picked} of {half}, foraging {Foraging}");
            var current=NutCrop(take.x,take.z,year);
            float left=CropLeft(take.x,take.z,take.site,year)*200;
            int debited=current.TakenBy(root,LifeClock.Now);
            if(debited<4 || Math.Abs(left-(half-debited))>.0001f)
                throw new InvalidOperationException($"bird and guest debit at {root}, {left:R} left of {half}, {debited} taken");
            if(NutAge(found.final,year)!=-1 || NutAge(found.final,year+1)!=0)
                throw new InvalidOperationException($"Greenup at {found.final}");
            RestoreDamage(CaptureDamage());
            return NutAge(found.final,year+2)==1 && NutAge(found.final,year+3)==2 &&
                NutAge(root,year+3)>=5 && takes.ContainsKey(root);
        }

        internal bool CanGather(Change take,double year) => Available(take,year);
    }

    public static partial class RunChecks
    {
        [EcologyCheck]
        static void KeepnutHarvest(Expedition game)
        {
            var field=game.weather.GetComponent<FloraField>();
            var saved=field.CaptureDamage();
            uint seed=OceanWorld.Seed(0);
            int full=Enumerable.Range(64,128).First(y=>Keepnut.Half(seed,y)==100);
            int poor=Enumerable.Range(full+1,128).First(y=>Keepnut.Half(seed,y)==50);
            var take=new Change {kind=Change.Nuts,seed=seed,x=1,z=-2,site=5,time=full};
            try
            {
                field.RestoreDamage(Convert.ToBase64String(new byte[]{3,0,0,0,0,0,0}));
                Check(field.takes.Count==0 && field.CropLeft(1,-2,5,full)==1,"old saves start unpicked");
                var plug=new Change {kind=Change.Sedge,seed=seed,x=1,z=-2,site=5,carrier=-2,
                    line=3*FloraField.LinesPerSpecies,size=1,clipped=1,caseId=1,revision=7};
                field.PutSedge(plug);
                var cases=field.CaptureDamage();
                field.RestoreDamage(cases);
                Check(field.sedges[plug.Donor].revision==7 &&
                    field.takes.Count==0,"case survives reload and starts unpicked");
                Check(!field.CanGather(take,full+.65) && !field.CanGather(take,full+.84) &&
                    field.CanGather(take,full+.7),"Thinning only");
                Check(field.RememberTake(take) && !field.RememberTake(take) && !field.CanGather(take,full+.7) &&
                    field.CropLeft(1,-2,5,full)==.5f,"one player half per crew");
                var mixed=field.CaptureDamage();
                field.RestoreDamage(mixed);
                Check(field.sedges[plug.Donor].revision==7 &&
                    field.takes.ContainsKey(take.Donor),"case and harvest share coordinates in separate plant layers");
                Check(field.CropLeft(1,-2,5,full)==.5f && field.CropLeft(1,-2,5,poor)==.5f,"save and poor year");
                using var stream=new MemoryStream();
                using var writer=new BinaryWriter(stream);
                writer.Write((byte)1);
                field.takes.Values.Single().Write(writer);
                stream.Position=0;
                using var reader=new BinaryReader(stream);
                var packet=new Change[1];
                field.ClearHistory();
                Check(CrewPlants.Decode(reader,packet)==1 && packet[0].kind==Change.Nuts &&
                    field.RememberTake(packet[0]) && !field.CanGather(take,full+.7),"guest replay");
                take.time=poor;
                Check(field.CanGather(take,poor+.7) && field.RememberTake(take) && !field.RememberTake(packet[0]) &&
                    field.CropLeft(1,-2,5,poor)==.25f,"poor crop leaves 50 for birds and rejects stale replay");
            }
            finally { field.RestoreDamage(saved); }

            var roots=new[]{(1,-2,5),(0,-1,3)};
            var absent=new KeepnutCrop(full,roots,t=>false,t=>null,s=>true);
            Check(absent.Taken(roots[0])==0 && absent.buried.Count==0,"no Pocketbill, no debit");
            var crowded=new KeepnutCrop(poor,roots,t=>true,t=>(4,4,4),s=>true);
            Check(crowded.buried.Count==1 && crowded.eaten.Count==75 &&
                roots.Sum(crowded.Taken)==76,"pool odd pairs, first claim wins, no charge for failed burial");
            var crop=new KeepnutCrop(full,roots,t=>true,t=>(t.source.Item1,t.ordinal,0),s=>true);
            Check(crop.eaten.Count==150 && crop.buried.Count==50 && roots.All(s=>crop.Taken(s)==100) &&
                crop.eaten.All(t=>LifeClock.Season(0,t.when,out _)==LifeSeason.Thinning),"three meals to a burial");
            var trip=crop.buried[0].trip;
            Check(crop.TakenBy(trip.source,trip.when-.001)==3 && crop.TakenBy(trip.source,trip.when)==4,
                "a burial debits the source at the scheduled instant");
            var forgotten=crop.buried.Where(c=>double.IsPositiveInfinity(c.recovered)).Select(c=>c.final).ToArray();
            Check(forgotten.Length>0 && forgotten.Length<25 && !crop.Sprouts(full+.9,s=>true).Any() &&
                !crop.Sprouts(full+1.1,s=>false).Any() && !crop.Sprouts(full+2.1,s=>true).Any() &&
                crop.Sprouts(full+1.1,s=>true).SequenceEqual(forgotten),"only forgotten whole caches at free sites next Greenup");

            var plan=KeepnutPair.Plan;
            bool arrived=KeepnutPair.Arrived;
            double now=LifeClock.Now;
            try
            {
                field.ClearHistory();
                KeepnutPair.Arrived=true;
                KeepnutPair.Plan=(year,mature,gaps)=>
                {
                    var free=gaps.ToArray();
                    return new KeepnutCrop(year,mature,t=>true,
                        t=>free.Length==0?null:free[t.ordinal/4%free.Length],free.Contains);
                };
                Check(field.DistantHarvest(),"distant guest pick, cache age through save and patch reconstruction");
            }
            finally
            {
                BinarySystem.Reset(now);
                KeepnutPair.Plan=plan;
                KeepnutPair.Arrived=arrived;
                field.RestoreDamage(saved);
            }
        }
    }
}
#endif
