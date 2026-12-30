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
            var state=Condition.Fine;
            var cause=Fault.None;
            string problem=null;
            void Band(Fault fault,string name,double value,double low,double high,double margin)
            {
                if(value>=low && value<=high) return;
                var severity=!double.IsFinite(value)?Condition.Unsupported:value>=low-margin && value<=high+margin?Condition.Copes:Condition.Suffers;
                if(severity<=state) return;
                state=severity;
                cause=fault;
                if(fault==Fault.Temperature)
                {
                    problem=TemperatureIssue(name,value,low,high,celsius);
                    return;
                }
                string actual=double.IsFinite(value)?$"{value:0.##} kPa":"unknown";
                problem=$"{name} {actual}, needs {low} to {high} kPa";
            }

            Band(Fault.Pressure,"Pressure",gas.Pressure,60,105,5);
            // Filtered reserve is a percentage of sea-level oxygen, independent of room pressure.
            Band(Fault.Oxygen,"Oxygen",gas.Oxygen*OutsideAir.SeaLevel/100,6,22,2);
            Band(Fault.Temperature,"Room",gas.Celsius,22,Ceiling,5);
            issue=problem;
            if(state==Condition.Fine && (gas.Exposed || gas.Venting || gas.ThroughDoor))
            {
                issue="Close the path to outside";
                return (Condition.Copes,Fault.Seal);
            }
            return (state,cause);
        }
    }
}
