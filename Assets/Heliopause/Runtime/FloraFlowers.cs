using System;
using System.Collections.Generic;
using UnityEngine;
using static Heliopause.OceanWorld;

namespace Heliopause
{
    internal static partial class Knotbloom
    {
        // Only surviving wild sedge roots reach this test. A pocket is closed
        // at .61, where even the last sedge tiller is admitted (FloraField.Grow).
        internal static bool Site(int planet,string biome,float mean,float soil,float trees,float pocket,uint site) =>
            MeadowPair.Arrived && planet==0 && biome=="Meadow" && mean>3 && soil>.4f &&
            trees<.30f && pocket<.61f && Family(site);

        internal static bool Family(uint site) => FloraLineage.Branch(site,17)%5==0;

        internal struct Flower
        {
            internal int site,form;
            internal double east,north;
            internal float height,scale;
            internal Quaternion rotation;
            internal uint family;
            internal bool seed;
        }

        // A clock round is replayed in landing order by the flight, including
        // after streaming back in. No visits are inferred from time alone.
        internal sealed class Patch
        {
            internal const int Seconds=300;
            internal readonly List<Flower> Flowers=new();
            internal uint Key { get; private set; }
            internal long Round { get; private set; }
            internal float Opening { get; private set; }
            internal int NectarMg { get; private set; }
            internal int PollenMg { get; private set; }
            WorldClimate.Day day;
            double last;

            internal void Begin(uint key,double epoch,WorldClimate.Day weather)
            {
                Flowers.Clear();
                Key=key;
                Round=(long)Math.Floor(epoch/Seconds);
                last=Round*(double)Seconds;
                day=weather;
                Opening=day.Length>0 && day.Mean>3 ? Open(day,epoch) : 0;
                NectarMg=PollenMg=0;
            }

            internal void Add(Flower flower)
            {
                Flowers.Add(flower);
                // One Wickwing ration per flowering crown (hp-xt2mc).
                NectarMg+=50;
                PollenMg+=10;
            }

            internal bool Visit(int index,double epoch,ref uint pollen)
            {
                if(!MeadowPair.Arrived || (uint)index>=Flowers.Count || !double.IsFinite(epoch) ||
                    epoch<last || epoch>day.Epoch || NectarMg<50 || PollenMg<10 || Open(day,epoch)<.5f) return false;
                last=epoch;
                NectarMg-=50;
                PollenMg-=10;
                var flower=Flowers[index];
                flower.seed|=pollen!=0 && pollen!=flower.family;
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
        static WorldClimate.Day FlowerDay(int x,int z,double epoch)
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
                result.Begin(0,epoch,default);
                return;
            }
            var day=FlowerDay(x,z,epoch);
            result.Begin(SiteSeed(0,x,z),epoch,day);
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
