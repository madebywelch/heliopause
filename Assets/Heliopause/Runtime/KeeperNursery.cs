using UnityEngine;
using Condition=Heliopause.CellarerRoom.Condition;

namespace Heliopause
{
    internal static class KeeperNursery
    {
        internal enum Fault
        {
            None, Space, Room, SandHeat, SandWater, TrayHeat, TrayWater, Drainage,
            Cover, StarterHeat, StarterWater, Clock, Light, Water, Skins
        }

        // All fractions are measured at the bed. Zero light at night is a reading.
        internal struct Readings
        {
            public double? SandC, SandWater, TraySandC, TraySandWater, MouthLight, StarterC, StarterWater;
            public bool? Drained, Day, DrinkingWater, Covered;
            public int? SkinGrams;
            public bool StarterFed;
        }

        static string Band(string name,double? value,double low,double high,bool? celsius=null)
        {
            if(value>=low && value<=high) return null;
            if(celsius is bool useC) return CellarerRoom.TemperatureIssue(name,value,low,high,useC);
            string actual=value is double v && double.IsFinite(v)?$"{v:0.###}":"unknown";
            return $"{name} {actual}, needs {low} to {high}";
        }

        // Read again at release after the host has settled the home. Guests
        // preview with their local sky because only the host runs the power clock.
        internal static (Condition Pair,string Starter,string Issue,Fault Cause) Read(HomeSite site,ushort mouth,ushort tray,Readings bed,HomeSky? preview=null,bool celsius=true)
        {
            // Loose stock and wick water do not belong to the founders.
            KeeperSupply.Read(site,mouth,ref bed);
            bed.Day=null;
            bed.MouthLight=null;
            if(site.Cells.TryGetValue(mouth,out var room) && room.Cells.Count>0 && site.Anchor.Valid)
            {
                if(!preview.HasValue && double.IsFinite(site.Epoch) && float.IsFinite((float)site.Weather))
                {
                    var at=HomeShape.Centre(mouth);
                    site.Plan(at,out double east,out double north);
                    var spot=new HomeSpot(site.Anchor.World,east,north,Mathf.Max(0,site.Anchor.Level+at.y+.92f));
                    preview=new HomeSky(spot,site.Epoch,(float)site.Weather);
                }
                if(preview is HomeSky sky) Light(site,mouth,room,sky,ref bed);
            }
            return Check(site,mouth,tray,bed,celsius);
        }

        static void Light(HomeSite site,ushort mouth,HomeShape.Room room,in HomeSky sky,ref Readings bed)
        {
            var star=sky.Star;
            if(!(star.Distance>0) || !float.IsFinite(star.Direction.y) || !(star.Irradiance>0) ||
               !float.IsFinite(star.Flux) || !float.IsFinite(sky.Column) || !float.IsFinite(sky.Cover)) return;
            bed.Day=star.Direction.y>0;
            float lamps=0;
            if(!site.Power.Dark) HomeField.RoomLights(site,(cell,power)=>
            {
                if(site.Cells.TryGetValue(cell,out var lit) && lit==room) lamps+=power;
            });
            double daylight=HomeSources.Daylight(sky)*(1-HomeField.Dim(site,mouth));
            bed.MouthLight=daylight+HomeField.Bounce(room,lamps);
        }

        static readonly KeeperBand sandWater=new(.1,.25,.15);

        // A bad tray stops founding. It never adds to the pair's exposure.
        internal static (Condition Pair,string Starter,string Issue,Fault Cause) Check(HomeSite site,ushort mouth,ushort tray,in Readings bed,bool celsius=true)
        {
            var room=CellarerRoom.Read(site,mouth,tray,out string issue,celsius);
            if(room.Cause==CellarerRoom.Fault.Space) return (Condition.Unsupported,null,issue,Fault.Space);

            var reading=new KeeperReading(room.State,issue);
            var cause=issue==null?Fault.None:Fault.Room;
            if(CellarerRoom.Heat.Check(ref reading,"Sand",bed.SandC,celsius)) cause=Fault.SandHeat;
            if(sandWater.Check(ref reading,"Sand moisture",bed.SandWater)) cause=Fault.SandWater;
            if(CellarerRoom.Heat.Check(ref reading,"Tray sand",bed.TraySandC,celsius)) cause=Fault.TrayHeat;
            if(sandWater.Check(ref reading,"Tray sand moisture",bed.TraySandWater)) cause=Fault.TrayWater;
            var pair=reading.Pair;
            issue=reading.Issue;
            if(issue==null && bed.Drained!=true) (issue,cause)=("Needs drained sand",Fault.Drainage);

            var starterCause=Fault.Cover;
            string starter="Needs a covered starter tray";
            if(bed.Covered==true)
            {
                starter=Band("Starter",bed.StarterC,25,30,celsius);
                starterCause=Fault.StarterHeat;
                if(starter==null)
                {
                    starter=Band("Starter moisture",bed.StarterWater,.5,.65);
                    starterCause=Fault.StarterWater;
                }
            }

            string needs;
            Fault need;
            if(bed.Day is not bool day) (needs,need)=("Mouth light needs a day or night reading",Fault.Clock);
            else
            {
                needs=Band("Mouth light",bed.MouthLight,day?.05:0,day?.30:.05);
                need=Fault.Light;
            }
            if(needs==null && bed.DrinkingWater!=true) (needs,need)=("Needs drinking water",Fault.Water);
            if(needs==null && !bed.StarterFed && !(bed.SkinGrams>=KeeperSupply.Ration))
                (needs,need)=($"Panewort skins {bed.SkinGrams?.ToString() ?? "unknown"}, needs {KeeperSupply.Ration} g",Fault.Skins);
            if((issue!=null || needs!=null) && pair==Condition.Fine) pair=Condition.Copes;
            if(issue==null) cause=starter!=null?starterCause:needs!=null?need:Fault.None;
            return (pair,starter,issue ?? starter ?? needs,cause);
        }

        // The gravel break drains each pan. Only the second pan holds the starter.
        internal static Readings Measure(HomeSite site,in HomeFitting mouth,in HomeFitting tray)
        {
            FloraStarterTray Pan(HomeFitting fitting) =>
                HomeShape.Host(fitting,out var cell) && site.Cells.TryGetValue(cell,out var room) &&
                site.Beds.TryGetValue(fitting.Id,out var pan) && pan.Room!=null && pan.Room==site.Air.At(room)?pan:null;
            var a=Pan(mouth);
            var b=Pan(tray);
            return new Readings {
                SandC=a?.SandC, SandWater=a?.SandWater, TraySandC=b?.SandC, TraySandWater=b?.SandWater,
                Drained=a!=null && b!=null, Covered=b!=null, StarterC=b?.TrayC, StarterWater=b?.TrayWater
            };
        }

        // Preview an unassigned bed. Never substitute a nearby room for a missing half.
        internal static string Preview(HomeSite site,in HomeFitting bed,HomeSky? sky=null,bool celsius=true) =>
            Preview(site,bed,out _,sky,celsius);

        internal static string Preview(HomeSite site,in HomeFitting bed,out Fault cause,HomeSky? sky=null,bool celsius=true)
        {
            cause=Fault.Space;
            const string title="Cellarers    ";
            if(!HomeShape.Host(bed,out var mouth)) return title+"Needs a floor";
            foreach(var other in site.Fittings.Values)
            {
                if(other.Kind!=HomeKind.SandBed || other.Id==bed.Id || !HomeShape.Host(other,out var tray)) continue;
                if(!CellarerRoom.Joined(site,mouth,tray)) continue;
                var readings=Measure(site,bed,other);
                var result=Read(site,mouth,tray,readings,sky,celsius);
                cause=result.Cause;
                return title+(result.Issue ?? "Ready for Cellarers");
            }
            return title+CellarerRoom.Space;
        }
    }
}
