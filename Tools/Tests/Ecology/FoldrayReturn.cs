using System;
using System.IO;
using UnityEngine;

namespace Heliopause
{
    public sealed partial class FloraField
    {
        internal FoldrayFamily CheckReturn(double start)
        {
            static void Check(bool ok,string what)
            {
                if(!ok) throw new InvalidOperationException("Foldray "+what);
            }
            var (_,e,n)=FoldrayFamily.Bank;
            Check(FoldrayFamily.Here,"wrong terrain");
            var survey=RayRoutes(e,n,start);
            var routes=survey.routes;
            Check(survey.Funded,"unfunded bank");
            var patch=new Knotbloom.Patch();
            var f=new FoldrayFamily();
            float h=OceanWorld.IntactHeight(e,n);
            var day=WorldClimate.DayAt(0,e/OceanWorld.Radius,n/OceanWorld.Radius,h,start);
            // Pick a return toward the open side for a view from the grass.
            routes.RemoveAll(r=>r.d<3 || r.dz<.65*r.d);
            double now=start;
            for(;now<start+day.Length;now+=10)
            {
                if(day.Sun(now-start)<.32f) continue;
                var sky=WorldClimate.DayAt(WorldClimate.Way(0,now),0,e/OceanWorld.Radius,n/OceanWorld.Radius,h);
                if(FoldrayFamily.Window(sky,now) && f.Launch(this,routes,patch,now)) break;
            }
            Check(f.Flying && !f.paid,"no departure");
            now+=f.distance;
            f.Advance(this,patch,now,f.distance,true);
            Check(f.paid && f.sugar==0 && f.pearls==0,"credit before return or no debit");
            Check(LifeLedger.Load(Convert.ToBase64String(new byte[]{1,0,0,0,0})) && LifeLedger.Foldrays==null,"old save");
            // Version 4, returning with pollen, two helpers and a growing young.
            const string previous="BAAAAAAAAAAACQAAAJABAAACAAAAAAAAAAAAQEAAAAAAAAAyQAAAAAAAgFVAAAAAAAAAEEAAAAAAAAAQQAAAAAAAAAAAAAAAAAAAEEAAAIA+DAAAAA8AAAAHAAAAAQAAAAAAAAAAewAAAAAAAAA1AwAAAgAAAAIAAADIAAAACQAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAA=";
            Check(!LifeLedger.Load(previous[..^4]) && LifeLedger.Foldrays==null,"truncated v4 case");
            Check(LifeLedger.Load(previous),"v4 save");
            string migrated=LifeLedger.Save();
            Check(LifeLedger.Load(migrated) && LifeLedger.Foldrays is {paid:true,age:4,distance:4,pearls:9,youngMg:400},"v4 flight");
            var brood=LifeLedger.Foldrays;
            brood.Night();
            Check(brood.upkeep==268,"v4 helpers");
            brood.Work(3600,false,0);
            Check(brood.pearls==9 && brood.opened>0,"v4 second cup");
            LifeLedger.Foldrays=f;
            string saved=LifeLedger.Save();
            RestoreDamage(CaptureDamage());
            Check(LifeLedger.Load(saved),"reload");
            f=LifeLedger.Foldrays;
            Check(f.paid && f.sugar==0 && f.age==f.distance,"lost load");
            Flowers(f.x,f.z,now,patch);
            int i=patch.Flowers.FindIndex(a=>a.site==f.site);
            Check(i>=0 && patch.Sips(i)==FoldrayFlight.SipsPerRoot-1,"lost flower debit");
            using var bytes=new MemoryStream();
            using var writer=new BinaryWriter(bytes);
            f.Write(writer);
            bytes.Position=0;
            using var reader=new BinaryReader(bytes);
            using var replica=new CrewFoldray(game.Crew,game);
            Check(replica.Receive(0,reader)==Verdict.Applied && LifeLedger.Foldrays.paid,"late guest");
            var guest=LifeLedger.Foldrays;
            Check(guest.age==f.age && guest.dx==f.dx && guest.dz==f.dz,"guest path");
            LifeLedger.Foldrays=f;
            game.Fauna.Tick(0,false);
            Check(f.age==f.distance && f.paid,"away time");
            const double gap=297200;
            var poor=new FoldrayFamily { pearls=FoldrayFamily.Reserve };
            Check(!poor.Paused,"funded brood");
            poor.Work(3600,true,0);
            Check(poor.Paused && poor.pearls==8 && poor.opened>0,"bad day");
            var night=new FoldrayFamily { pearls=FoldrayFamily.Reserve };
            night.Work(gap,false,0);
            Check(night.pearls==0 && Math.Abs(night.opened-RestBalance(9,gap))<.01,"night");
            Debug.Log($"LOOK Foldray paid at {now:R} route {f.dx:F3},{f.dz:F3} length {f.distance:F3} reload guest bad day and night passed");
            BinarySystem.Reset(now+f.distance-1.3);
            f.Advance(this,patch,BinarySystem.Time,f.distance-1.3,true);
            return f;
        }
    }
}
