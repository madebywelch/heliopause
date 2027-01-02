using System;
using System.Collections.Generic;
using UnityEngine;
using Change=Heliopause.CrewPlants.Change;
using static Heliopause.OceanWorld;

namespace Heliopause
{
    internal static partial class Knotbloom
    {
        // Only surviving wild sedge roots reach this test. A pocket is closed
        // at .61, where even the last sedge tiller is admitted (FloraField.Grow).
        internal static bool Site(int planet,string biome,float mean,float soil,float trees,float pocket,uint site) =>
            MeadowPair.Arrived && planet==0 && biome=="Meadow" && mean>3 && soil>.4f &&
            trees<.30f && pocket<.61f && Stock(site)==0;

        // Keep the original pink families at their old roots. The next fifth
        // of the lattice can carry white tables, only in open sweeps of turf.
        static uint Stock(uint site) => FloraLineage.Branch(site,17)%5;
        internal static bool Family(uint site) => Stock(site)<=1;
        internal static byte Form(uint site,bool placed=false) =>
            (byte)(!placed && Stock(site)==1 ? PinkForms+site%TableForms : site%PinkForms);

        internal static bool TableSite(in Habitat bed,Vector3 point,uint site) =>
            Stock(site)==1 && bed.BiomeName=="Meadow" && bed.Zone.Celsius>3 &&
            bed.Soil>.4f && bed.Abundance(0)<.30f && bed.StandingCanopy<.18f &&
            Noise(RotateBand(point)*.21f)>.58f+.09f*Hash(site^0xbd371u);

        internal struct Flower
        {
            internal int site,form;
            internal double east,north;
            internal float height,scale;
            internal Quaternion rotation;
            internal uint family;
            internal bool seed;
        }

        // A round schedules animation only. The field owns food across rebuilds.
        internal sealed class Patch
        {
            internal const int Seconds=300;
            // Reserve a distinct balance for a Wickwing return to its tube.
            internal const byte Whole=FoldrayFlight.SipsPerRoot+1;
            internal readonly List<Flower> Flowers=new();
            internal uint Key { get; private set; }
            internal long Round { get; private set; }
            internal float Opening { get; private set; }
            WorldClimate.Day day;
            FloraField field;
            int x,z;
            uint seed;
            double dawn;

            internal void Begin(FloraField field,int x,int z,uint key,double epoch,WorldClimate.Day weather)
            {
                Flowers.Clear();
                (this.field,this.x,this.z,Key,seed,day)=(field,x,z,key,Seed(0),weather);
                Round=(long)Math.Floor(epoch/Seconds);
                Opening=day.Length>0 && day.Mean>3 ? Open(day,epoch) : 0;
                dawn=0;
            }

            internal bool Blooming(double epoch) =>
                LifeClock.Season(Key,epoch,out _) is LifeSeason.Birth or LifeSeason.Plenty;

            Change Balance(int site)
            {
                field.drinks.TryGetValue((seed,x,z,site),out var c);
                return c.dawn>day.Epoch?c:default;
            }

            internal void Add(Flower flower)
            {
                flower.seed=Balance(flower.site).pollinated;
                Flowers.Add(flower);
            }

            internal int Sips(int index) => (uint)index<Flowers.Count?
                Math.Max(0,FoldrayFlight.SipsPerRoot-Balance(Flowers[index].site).spent):0;

            internal bool Wick(int index,out double landing)
            {
                var c=Balance(Flowers[index].site);
                landing=c.time;
                return c.spent==Whole && landing<=day.Epoch;
            }

            internal bool Sip(int index,double epoch,ref uint pollen) => Spend(index,epoch,ref pollen,false);
            internal bool Visit(int index,double epoch,ref uint pollen) => Spend(index,epoch,ref pollen,true);

            bool Spend(int index,double epoch,ref uint pollen,bool whole)
            {
                if(!MeadowPair.Arrived || (uint)index>=Flowers.Count || !double.IsFinite(epoch) ||
                    epoch<0 || epoch>day.Epoch || epoch<day.Epoch+day.Sunrise-day.Length ||
                    !Blooming(epoch) || Open(day,epoch)<.5f || !field.CanDrink(seed)) return false;
                var flower=Flowers[index];
                var c=Balance(flower.site);
                if(c.spent!=0 && (whole || c.spent>=FoldrayFlight.SipsPerRoot || epoch<=c.time)) return false;
                if(c.spent==0)
                {
                    // The solar rate varies over the day. Correct the forecast at the crossing.
                    if(dawn==0)
                    {
                        dawn=day.Epoch+day.Sunrise;
                        for(int i=0;i<3;i++)
                        {
                            var edge=FloraField.FlowerDay(x,z,dawn);
                            dawn+=edge.Sunrise>edge.Length*.5?edge.Sunrise-edge.Length:edge.Sunrise;
                        }
                    }
                    c=new Change {kind=Change.Bloom,seed=seed,x=x,z=z,site=flower.site,dawn=dawn};
                }
                c.time=epoch;
                c.spent=whole?Whole:(byte)(c.spent+1);
                c.pollinated|=pollen!=0 && pollen!=flower.family;
                if(!field.RecordDrink(c)) return false;
                field.PublishDrink(c);
                flower.seed=c.pollinated;
                Flowers[index]=flower;
                pollen=flower.family;
                return true;
            }
        }

        internal static float Open(in WorldClimate.Day day,double epoch)
        {
            double offset=epoch-day.Epoch;
            return Opening(day.Sun(offset),day.At(offset));
        }
    }

    public sealed partial class FloraField
    {
        // Only a local minimum among the nine patch ranks can grow a spiral.
        // Compare coordinates even for dry or unloaded neighbours. The two
        // metre margins then keep roots at least twelve metres apart.
        void SelectIvory(Patch patch)
        {
            static uint Rank(int x,int z) => FloraLineage.Branch(FloraLineage.Branch(0x49564f52u,x),z);
            uint rank=Rank(patch.x,patch.z);
            for(int dz=-1;dz<=1;dz++)
                for(int dx=-1;dx<=1;dx++)
                    if((dx!=0 || dz!=0) && Rank(patch.x+dx,patch.z+dz)<=rank) return;

            var plants=patch.plants[..patch.count];
            int best=-1;
            float wet=.80f;
            for(int i=0;i<plants.Length;i++)
            {
                ref readonly var p=ref plants[i];
                if(!p.bloom || p.transplanted || p.water<wet ||
                    p.root.x<2 || p.root.z<2 || p.root.x>GrassSide-2 || p.root.z>GrassSide-2) continue;
                if(best>=0 && p.water==wet && p.lineageSite>=plants[best].lineageSite) continue;
                best=i;
                wet=p.water;
            }
            if(best<0) return;
            ref var flower=ref plants[best];
            double e=patch.x*(double)GrassSide+flower.root.x,n=patch.z*(double)GrassSide+flower.root.z;
            if(!Channel(e,n,flower.ground,out _) && !ChannelBank(e,n,flower.ground,flower.rotation*Vector3.up)) return;
            // Keep the nectar ledger, dawn refill and dusk visitors on the same
            // root. Flowers passes its model to the pollinator landing lookup.
            flower.flowerForm=Knotbloom.Ivory;
            approaching[flower.Model]=true;
        }

        internal const int MaxDrinks=8192;
        internal readonly Dictionary<(uint,int,int,int),Change> drinks=new();

        internal bool CanDrink(uint terrain) => World==0 && world==0 && seed==terrain &&
            (game.Crew?.Active!=true || game.Crew.IsHost);

        internal void PublishDrink(Change c) => game.Crew?.Get<CrewPlants>()?.Drink(c);

        double nextExpiry=double.PositiveInfinity;

        internal void PruneDrinks(double now)
        {
            if(now<nextExpiry) return;
            nextExpiry=double.PositiveInfinity;
            List<(uint,int,int,int)> expired=null;
            foreach(var c in drinks.Values)
            {
                if(c.dawn<=now) (expired??=new()).Add(c.Crown);
                else nextExpiry=Math.Min(nextExpiry,c.dawn);
            }
            if(expired!=null) foreach(var key in expired) drinks.Remove(key);
        }

        internal bool RecordDrink(Change c)
        {
            if(drinks.TryGetValue(c.Crown,out var old))
            {
                if(c.time<=old.time) return false;
            }
            else if(drinks.Count>=MaxDrinks)
            {
                // Refuse new claims before discarding any live debit.
                PruneDrinks(c.time);
                if(drinks.Count>=MaxDrinks) return false;
            }
            nextExpiry=Math.Min(nextExpiry,c.dawn);
            drinks[c.Crown]=c;
            return true;
        }

        internal static WorldClimate.Day FlowerDay(int x,int z,double epoch)
        {
            double e=(x+.5)*GrassSide,n=(z+.5)*GrassSide;
            return WorldClimate.DayAt(0,e/Radius,n/Radius,IntactHeight(e,n),epoch);
        }

        internal void Flowers(int x,int z,double epoch,Knotbloom.Patch result)
        {
            var patch=layers[3].At(x,z);
            if(!MeadowPair.Arrived || World!=0 || world!=0 || seed!=Seed(0) || patch.x!=x || patch.z!=z
                || !patch.flowers || patch.count==0)
            {
                result.Begin(this,x,z,0,epoch,default);
                return;
            }
            var day=FlowerDay(x,z,epoch);
            result.Begin(this,x,z,SiteSeed(0,x,z),epoch,day);
            if(day.Mean<=3 || Knotbloom.Leaves(day.Low)<=0) return;
            foreach(ref readonly var p in patch.plants[..patch.count])
            {
                if(!p.bloom || p.buried || p.harm.Dead || p.scale<=0) continue;
                if(p.transplanted && (!sedgeBeds.TryGetValue((x,z,p.site),out var donor) || !sedges[donor].Rooted(epoch))) continue;
                result.Add(new Knotbloom.Flower {
                    site=p.site,form=p.Model-KnotFirst,family=p.lineageSite,
                    east=x*(double)GrassSide+p.root.x,north=z*(double)GrassSide+p.root.z,
                    height=p.root.y,scale=p.scale,rotation=p.rotation
                });
            }
            // Cover and Reground can remove a plant by moving the last one.
            result.Flowers.Sort((a,b)=>a.site.CompareTo(b.site));
        }
    }
}
