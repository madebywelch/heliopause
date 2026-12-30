using Condition=Heliopause.CellarerRoom.Condition;

namespace Heliopause
{
    internal static class KeeperNursery
    {
        // All fractions are measured at the bed. Zero light at night is a reading.
        internal struct Readings
        {
            public double? SandC, SandWater, MouthLight, StarterC, StarterWater;
            public bool? Drained, Day, DrinkingWater, Covered;
            public int? SkinGrams;
        }

        static string Band(string name,double? value,double low,double high,string unit)
        {
            if(value>=low && value<=high) return null;
            string actual=value is double v && double.IsFinite(v)?$"{v:0.###}{unit}":"unknown";
            return $"{name} {actual}, needs {low} to {high}{unit}";
        }

        // A bad tray stops founding. It never adds to the pair's exposure.
        internal static (Condition Pair,string Starter,string Issue) Read(HomeSite site,ushort mouth,ushort tray,in Readings bed)
        {
            var room=CellarerRoom.Read(site,mouth,tray,out string issue);
            if(room.Cause==CellarerRoom.Fault.Space) return (Condition.Unsupported,null,issue);

            string starter=bed.Covered!=true?"Needs a covered starter tray":
                Band("Starter",bed.StarterC,25,30," °C") ??
                Band("Starter moisture",bed.StarterWater,.5,.65,"");

            var pair=room.State;
            void Physical(string name,double? value,double low,double high,double margin,string unit)
            {
                string miss=Band(name,value,low,high,unit);
                if(miss==null) return;
                var state=value is not double v || !double.IsFinite(v)?Condition.Unsupported:
                    v>=low-margin && v<=high+margin?Condition.Copes:Condition.Suffers;
                if(state==Condition.Suffers && pair<state) issue=miss;
                issue??=miss;
                if(state>pair) pair=state;
            }
            Physical("Sand",bed.SandC,22,28,5," °C");
            Physical("Sand moisture",bed.SandWater,.1,.25,.15,"");
            issue??=bed.Drained==true?null:"Needs drained sand";
            issue??=bed.Day is not bool day?"Mouth light needs a day or night reading":
                Band("Mouth light",bed.MouthLight,day?.05:0,day?.30:.05,"");
            issue??=bed.DrinkingWater==true?null:"Needs drinking water";
            issue??=bed.SkinGrams>=30?null:$"Panewort skins {bed.SkinGrams?.ToString() ?? "unknown"}, needs 30 g";
            if(issue!=null && pair==Condition.Fine) pair=Condition.Copes;
            return (pair,starter,issue ?? starter);
        }

        // Preview an unassigned bed. Never substitute a nearby room for a missing half.
        internal static string Preview(HomeSite site,in HomeFitting bed)
        {
            const string title="Cellarers    ";
            if(!HomeShape.Host(bed,out var mouth)) return title+"Needs a floor";
            foreach(var other in site.Fittings.Values)
            {
                if(other.Kind!=HomeKind.SandBed || other.Id==bed.Id || !HomeShape.Host(other,out var tray)) continue;
                if(!CellarerRoom.Joined(site,mouth,tray)) continue;
                return title+Read(site,mouth,tray,default).Issue;
            }
            return title+CellarerRoom.Space;
        }
    }
}
