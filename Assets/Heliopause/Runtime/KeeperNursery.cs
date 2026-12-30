using UnityEngine;
using Condition=Heliopause.CellarerRoom.Condition;

namespace Heliopause
{
    internal static class KeeperNursery
    {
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
        internal static (Condition Pair,string Starter,string Issue) Read(HomeSite site,ushort mouth,ushort tray,Readings bed,HomeSky? preview=null,bool celsius=true)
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

        // A bad tray stops founding. It never adds to the pair's exposure.
        internal static (Condition Pair,string Starter,string Issue) Check(HomeSite site,ushort mouth,ushort tray,in Readings bed,bool celsius=true)
        {
            var room=CellarerRoom.Read(site,mouth,tray,out string issue,celsius);
            if(room.Cause==CellarerRoom.Fault.Space) return (Condition.Unsupported,null,issue);

            string starter=bed.Covered!=true?"Needs a covered starter tray":
                Band("Starter",bed.StarterC,25,30,celsius) ??
                Band("Starter moisture",bed.StarterWater,.5,.65);

            var pair=room.State;
            void Physical(string name,double? value,double low,double high,double margin,bool? temperature=null)
            {
                string miss=Band(name,value,low,high,temperature);
                if(miss==null) return;
                var state=value is not double v || !double.IsFinite(v)?Condition.Unsupported:
                    v>=low-margin && v<=high+margin?Condition.Copes:Condition.Suffers;
                if(state==Condition.Suffers && pair<state) issue=miss;
                issue??=miss;
                if(state>pair) pair=state;
            }
            Physical("Sand",bed.SandC,22,28,5,celsius);
            Physical("Sand moisture",bed.SandWater,.1,.25,.15);
            Physical("Tray sand",bed.TraySandC,22,28,5,celsius);
            Physical("Tray sand moisture",bed.TraySandWater,.1,.25,.15);
            issue??=bed.Drained==true?null:"Needs drained sand";
            string needs=bed.Day is not bool day?"Mouth light needs a day or night reading":
                Band("Mouth light",bed.MouthLight,day?.05:0,day?.30:.05);
            needs??=bed.DrinkingWater==true?null:"Needs drinking water";
            needs??=bed.StarterFed || bed.SkinGrams>=KeeperSupply.Ration?null:$"Panewort skins {bed.SkinGrams?.ToString() ?? "unknown"}, needs {KeeperSupply.Ration} g";
            if((issue!=null || needs!=null) && pair==Condition.Fine) pair=Condition.Copes;
            return (pair,starter,issue ?? starter ?? needs);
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
        internal static string Preview(HomeSite site,in HomeFitting bed,HomeSky? sky=null,bool celsius=true)
        {
            const string title="Cellarers    ";
            if(!HomeShape.Host(bed,out var mouth)) return title+"Needs a floor";
            foreach(var other in site.Fittings.Values)
            {
                if(other.Kind!=HomeKind.SandBed || other.Id==bed.Id || !HomeShape.Host(other,out var tray)) continue;
                if(!CellarerRoom.Joined(site,mouth,tray)) continue;
                var readings=Measure(site,bed,other);
                return title+(Read(site,mouth,tray,readings,sky,celsius).Issue ?? "Needs a sealed founder case");
            }
            return title+CellarerRoom.Space;
        }
    }
}
