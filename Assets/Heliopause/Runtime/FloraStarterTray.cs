using System;
using System.Collections.Generic;

namespace Heliopause
{
    // One covered tray per sand pan. The 20 cm gravel break isolates the
    // loose plug from both tray and reservoir. Water is grams / saturated grams.
    internal sealed class FloraStarterTray
    {
        const double SandCapacity=4500000, TrayCapacity=1000;
        double sandGrams=SandCapacity*.20, trayGrams=TrayCapacity*.58;
        internal double SandWater => sandGrams/SandCapacity;
        internal double TrayWater => trayGrams/TrayCapacity;
        internal double SandC { get; private set; }
        internal double TrayC { get; private set; }
        internal HomeAir.Gas Room { get; private set; }

        // A fitting can move, or a wall can split its room. Keep the contents by id.
        internal static void Follow(HomeSite site)
        {
            List<ushort> lost=null;
            foreach(var id in site.Beds.Keys)
                if(!site.Fittings.TryGetValue(id,out var f) || f.Kind!=HomeKind.SandBed) (lost??=new()).Add(id);
            if(lost!=null) foreach(var id in lost) site.Beds.Remove(id);
            foreach(var f in site.Fittings.Values)
            {
                if(f.Kind!=HomeKind.SandBed) continue;
                var gas=HomeShape.Host(f,out var cell) && site.Cells.TryGetValue(cell,out var room)?site.Air.At(room):null;
                if(!site.Beds.TryGetValue(f.Id,out var bed))
                    site.Beds[f.Id]=bed=new FloraStarterTray { SandC=gas?.Celsius??0, TrayC=gas?.Celsius??0 };
                bed.Room=gas;
            }
        }

        // State zero also gives pre-wick beds a connected reservoir.
        static bool Wick(HomeFitting f) => (f.State&HomeFitting.On)==0;

        internal static void Step(HomeSite site,double seconds)
        {
            foreach(var pair in site.Beds)
                if(pair.Value.Room is HomeAir.Gas gas)
                    pair.Value.Advance(seconds,gas.Celsius,Wick(site.Fittings[pair.Key]));
        }

        // Empty beds generate no heat. The small tray follows air faster than
        // buried sand. Under the cover condensate returns to the wick store.
        internal void Advance(double seconds,double air,bool wick)
        {
            if(!(seconds>0) || !double.IsFinite(air)) return;
            SandC=Approach(SandC,air,900);
            TrayC=Approach(TrayC,air,180);
            sandGrams=Approach(sandGrams,SandCapacity*.15,1800);
            trayGrams=Approach(trayGrams,wick?TrayCapacity*.58:0,wick?120:900);

            double Approach(double value,double target,double tau) => target+(value-target)*Math.Exp(-seconds/tau);
        }

        internal void Restore(double sand,double tray,double sandWater,double trayWater)
        {
            SandC=sand;
            TrayC=tray;
            sandGrams=sandWater*SandCapacity;
            trayGrams=trayWater*TrayCapacity;
        }

        internal string Prompt(HomeFitting f,FlightSettings settings)
        {
            string Heat(double c) => settings.Heat((float)c*1.8f+32);
            return $"E   {(Wick(f)?"Stop":"Start")} wick    Sand {Heat(SandC)} {SandWater:0%}    Covered tray {Heat(TrayC)} {TrayWater:0%}"+
                (Room==null?"    Room open":"");
        }
    }
}
