#if UNITY_EDITOR
using System;
using System.IO;
using System.Linq;
using Change=Heliopause.CrewPlants.Change;

namespace Heliopause
{
    public sealed partial class FloraField
    {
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
                Check(Convert.FromBase64String(cases)[0]==4 && field.sedges[plug.Donor].revision==7 &&
                    field.takes.Count==0,"format four keeps the case and starts unpicked");
                Check(!field.CanGather(take,full+.65) && !field.CanGather(take,full+.84) &&
                    field.CanGather(take,full+.7),"Thinning only");
                Check(field.RememberTake(take) && !field.RememberTake(take) && !field.CanGather(take,full+.7) &&
                    field.CropLeft(1,-2,5,full)==.5f,"one player half per crew");
                var mixed=field.CaptureDamage();
                field.RestoreDamage(mixed);
                Check(Convert.FromBase64String(mixed)[0]==5 && field.sedges[plug.Donor].revision==7 &&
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
            var forgotten=crop.buried.Where(c=>double.IsPositiveInfinity(c.recovered)).Select(c=>c.final).ToArray();
            Check(forgotten.Length>0 && forgotten.Length<25 && !crop.Sprouts(full+.9,s=>true).Any() &&
                !crop.Sprouts(full+1.1,s=>false).Any() && !crop.Sprouts(full+2.1,s=>true).Any() &&
                crop.Sprouts(full+1.1,s=>true).SequenceEqual(forgotten),"only forgotten whole caches at free sites next Greenup");
        }
    }
}
#endif
