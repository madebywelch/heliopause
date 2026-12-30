namespace Heliopause
{
    // Indoor founders only. A suitable room still needs drained sand and a living starter.
    internal static class CellarerRoom
    {
        internal enum Condition { Fine, Copes, Suffers, Unsupported }
        internal enum Fault { None, Space, Seal, Pressure, Oxygen, Temperature }

        internal const string Space="Join two sand beds in one closed room";

        // Air can flow around a partition even when the sand bed cannot span it.
        internal static bool Joined(HomeSite site,ushort mouth,ushort tray)
        {
            for(int side=0;side<4;side++)
                if(HomeShape.Next(mouth,side,out var next) && next==tray)
                    return !site.Parts.ContainsKey(HomeShape.Edge(mouth,side,HomeShape.Storey(mouth)));
            return false;
        }

        internal const double Ceiling=28;
        internal static readonly KeeperBand Heat=new(22,Ceiling,5);
        static readonly KeeperBand pressure=new(60,105,5),oxygen=new(6,22,2);

        internal static HomeAir.Gas Air(HomeSite site,ushort mouth,ushort tray) =>
            site.Cells.TryGetValue(mouth,out var room) && site.Cells.TryGetValue(tray,out var other) &&
            room==other && Joined(site,mouth,tray)?site.Air.At(room):null;

        internal static string TemperatureIssue(string name,double? value,double low,double high,bool celsius)
        {
            string Display(double c) => (celsius?c:c*1.8+32).ToString("0.#");
            string min=Display(low),max=Display(high);
            string unit=celsius?"°C":"°F";
            string actual="unknown";
            if(value is double v && double.IsFinite(v))
            {
                string reading=Display(v);
                // A miss can round to the limit while the bed is still warming or cooling.
                if(reading==min) reading="below "+reading;
                else if(reading==max) reading="above "+reading;
                actual=$"{reading} {unit}";
            }
            return $"{name} {actual}, needs {min} to {max} {unit}";
        }

        // Resolve both bed cells again after a wall edit. A room id can survive a split.
        internal static (Condition State,Fault Cause) Read(HomeSite site,ushort mouth,ushort tray) =>
            Read(site,mouth,tray,out _);

        internal static (Condition State,Fault Cause) Read(HomeSite site,ushort mouth,ushort tray,out string issue,bool celsius=true)
        {
            issue=Space;
            if(Air(site,mouth,tray) is not {} gas)
                return (Condition.Unsupported,Fault.Space);

            // A seal warning must never hide a dangerous reading.
            KeeperReading reading=default;
            var cause=Fault.None;
            if(pressure.Check(ref reading,"Pressure",gas.Pressure,unit:" kPa")) cause=Fault.Pressure;
            // Filtered reserve is a percentage of sea-level oxygen, independent of room pressure.
            if(oxygen.Check(ref reading,"Oxygen",gas.Oxygen*OutsideAir.SeaLevel/100,unit:" kPa")) cause=Fault.Oxygen;
            if(Heat.Check(ref reading,"Room",gas.Celsius,celsius)) cause=Fault.Temperature;
            issue=reading.Issue;
            if(reading.Suitable && (gas.Exposed || gas.Venting || gas.ThroughDoor))
            {
                issue="Close the path to outside";
                return (Condition.Copes,Fault.Seal);
            }
            return (reading.Pair,cause);
        }
    }
}
