namespace Heliopause
{
    // Indoor founders only. A suitable room still needs drained sand and a living starter.
    internal static class CellarerRoom
    {
        internal enum Condition { Fine, Copes, Suffers, Unsupported }
        internal enum Fault { None, Space, Seal, Pressure, Oxygen, Temperature }

        // Air can flow around a partition even when the sand bed cannot span it.
        static bool Joined(HomeSite site,ushort mouth,ushort tray)
        {
            for(int side=0;side<4;side++)
                if(HomeShape.Next(mouth,side,out var next) && next==tray)
                    return !site.Parts.ContainsKey(HomeShape.Edge(mouth,side,HomeShape.Storey(mouth)));
            return false;
        }

        // Resolve both bed cells again after a wall edit. A room id can survive a split.
        internal static (Condition State,Fault Cause) Read(HomeSite site,ushort mouth,ushort tray)
        {
            if(!site.Cells.TryGetValue(mouth,out var room) || !site.Cells.TryGetValue(tray,out var other) ||
               room!=other || !Joined(site,mouth,tray) || site.Air.At(room) is not HomeAir.Gas gas)
                return (Condition.Unsupported,Fault.Space);

            // A seal warning must never hide a dangerous reading.
            var state=Condition.Fine;
            var cause=Fault.None;
            void Band(Fault fault,double value,double low,double high,double margin)
            {
                if(value>=low && value<=high) return;
                var severity=value>=low-margin && value<=high+margin?Condition.Copes:Condition.Suffers;
                if(severity<=state) return;
                state=severity;
                cause=fault;
            }

            Band(Fault.Pressure,gas.Pressure,60,105,5);
            // Filtered reserve is a percentage of sea-level oxygen, independent of room pressure.
            Band(Fault.Oxygen,gas.Oxygen*OutsideAir.SeaLevel/100,6,22,2);
            Band(Fault.Temperature,gas.Celsius,22,28,5);
            if(state==Condition.Fine && gas.Exposed) return (Condition.Copes,Fault.Seal);
            return (state,cause);
        }
    }
}
