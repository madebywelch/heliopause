using System;
using System.Collections;
using UnityEngine;

namespace Heliopause
{
    public static partial class LookViews
    {
        [LookView("foldray-paid")]
        static IEnumerator FoldrayPaid(Vector3 spot,Vector3 light)
        {
            deadline+=600;
            RunChecks.Planting t=null;
            // 821 sets the survey epoch. Meadow 72 is a spiral index, not a planting seed.
            foreach(var step in RunChecks.Plant(game,821,4,true,x=>t=x)) yield return step;
            if(t.fault!=null) throw new InvalidOperationException(t.fault);
            var (bank,east,north)=FoldrayFamily.Bank;
            t.feetEast=east;
            t.feetNorth=north;
            for(int i=0;i<90;i++)
            {
                t.Stand(true);
                game.weather.Simulate(game,1f/60);
                t.plants.Refresh(false);
                if(i%6==0) yield return null;
            }
            if(!game.weather.DebugPanel.Set(game,WeatherPreset.Live))
                throw new InvalidOperationException("Cannot restore live weather");
            double start=BinarySystem.Time;
            t.plants.FoldrayBank(bank,east,north,start,true);
            if(!FoldrayFamily.Here) yield break;
            t.plants.ClearHistory();
            LifeLedger.Clear();
            // Use the actual field tick to settle, leave mid-return, stream the
            // grass out and back, then finish the delivery with no away debt.
            for(int i=0;i<400 && LifeLedger.Foldrays==null;i++) game.Fauna.Tick(.02f,false);
            if(LifeLedger.Foldrays==null) throw new InvalidOperationException("No family at the funded bank");
            var family=t.plants.CheckReturn(start);
            double age=family.age;
            t.feetEast+=200;
            for(int pass=0;pass<2;pass++)
            {
                for(int i=0;i<90;i++)
                {
                    t.Stand(true);
                    game.weather.Simulate(game,1f/60);
                    t.plants.Refresh(false);
                    if(i%6==0) yield return null;
                }
                if(pass==0)
                {
                    BinarySystem.Advance(400000);
                    game.Fauna.Tick(.1f,false);
                    if(family.age!=age || !family.paid) throw new InvalidOperationException("Away delivery");
                    t.feetEast=east;
                }
            }
            for(int i=0;i<25;i++) { BinarySystem.Advance(.1); game.Fauna.Tick(.1f,false); }
            if(family.paid || family.sugar is <159 or >160) throw new InvalidOperationException("Streamed delivery lost or doubled");
            Debug.Log("LOOK Foldray streamed return passed");
        }

        [LookView("foldray-banks")]
        static IEnumerator FoldrayBanks(Vector3 spot,Vector3 light)
        {
            deadline+=600;
            // Pasture setup loads the meadow but moves the lip with the wind.
            // Compare the same stones surveyed in hp-i0y0a.
            foreach(var (seed,east,north) in new[]
            {
                FoldrayFamily.Bank821,
                (991,1516.0372157096863,-75416.563123226166),
                (1047,17884.266324996948,-73725.99356508255),
                (1002,-70540.4198770523,-42011.554539203644)
            })
            {
                RunChecks.Planting t=null;
                foreach(var step in RunChecks.Plant(game,seed,4,true,x=>t=x)) yield return step;
                if(t.fault!=null) throw new InvalidOperationException(t.fault);
                if(!game.weather.DebugPanel.Set(game,WeatherPreset.Live))
                    throw new InvalidOperationException("Cannot restore live weather");
                t.plants.FoldrayBank(seed,east,north,BinarySystem.Time);
            }
        }
    }
}
