using System;

namespace Heliopause
{
    // Actual step endpoints only. A step spanning the horizon cannot tell us
    // the store or the room temperature in the middle of that step.
    [Serializable]
    internal struct HomeNight
    {
        public bool Recorded, Partial, HasHall, HeatingOff, ShipFed;
        public double First, Last, LowKWh, LowCelsius;
        public ushort Hall;
    }

    [Serializable]
    internal struct HomeNights
    {
        public HomeNight Running, Finished;
        public bool Observed;
        public double Through;

        internal static bool Dark(HomeSpot at,double epoch) =>
            SolarSystem.Surface(at.World,at.Latitude,at.Longitude,at.Height,epoch).Direction.y<=0;

        // A home has no named rooms. Use the largest, breaking ties by cell id.
        internal static HomeAir.Gas Hall(HomeSite site)
        {
            HomeAir.Gas hall=null;
            var rooms=site.Air.Rooms;
            for(int i=0;i<rooms.Count;i++)
            {
                var room=rooms[i];
                if(hall==null || room.Cells>hall.Cells || room.Cells==hall.Cells && room.Room.Id<hall.Room.Id) hall=room;
            }
            return hall;
        }

        internal void Record(HomeSite site,double from,double until,bool dark,float airShare)
        {
            if(!(until>from) || !double.IsFinite(until)) return;
            // With very long absences even consecutive samples can be nights
            // apart. Never combine those readings into a single night.
            double limit=SolarSystem.DayOf(site.Anchor.World)/8;
            bool gap=Observed && Math.Abs(from-Through)>.001;
            bool sparse=until-from>limit;
            if(gap || sparse)
            {
                if(Running.Recorded) Running.Partial=true;
                if(from<Through || until-Through>limit) Finish();
            }
            bool partial=gap || sparse || !Observed && dark && Dark(HomePower.Spot(site),from);
            Observed=true;
            Through=until;
            if(!dark) { Finish(); return; }
            double charge=site.Power.Stored;
            var hall=Hall(site);
            if(!Running.Recorded)
            {
                Running=new HomeNight { Recorded=true, Partial=partial, First=until, LowKWh=charge,
                    HasHall=hall!=null, Hall=hall?.Room.Id??0, LowCelsius=hall?.Celsius??0 };
            }
            Running.Last=until;
            Running.LowKWh=Math.Min(Running.LowKWh,charge);
            Running.ShipFed|=site.Power.Now.Ship>0;
            if(hall==null || !Running.HasHall || hall.Room.Id!=Running.Hall)
            {
                if(hall!=null || Running.HasHall) Running.Partial=true;
            }
            else
            {
                Running.LowCelsius=Math.Min(Running.LowCelsius,hall.Celsius);
                // A thermostat satisfied at its setpoint is still enabled.
                Running.HeatingOff|=hall.Target>0 ? hall.Cooling || site.Power.HeaterShare<=0 :
                    hall.Units==0 || hall.Exposed || airShare<=0;
            }
        }

        void Finish()
        {
            // Retain a complete night in preference to a later fragment.
            if(Running.Recorded && (!Running.Partial || !Finished.Recorded || Finished.Partial)) Finished=Running;
            Running=default;
        }
    }

    internal sealed partial class HomeSite
    {
        internal HomeNights Nights;
    }
}
