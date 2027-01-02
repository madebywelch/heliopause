using System;
using System.Collections.Generic;
using UnityEngine;

namespace Heliopause
{
    internal enum HomeReason : byte { None, Night, Eclipse, Shade, Flat, Clouds, LowSun, Calm, Lee, Storm, Crowded, PartialShade, Folded }

    // Where a panel or a rotor stands. Height above the sea of its ground.
    internal readonly struct HomeSpot
    {
        internal readonly int World;
        internal readonly double Latitude, Longitude;
        internal readonly float Height;
        internal HomeSpot(int world,double east,double north,float height) =>
            (World,Latitude,Longitude,Height)=(world,east/OceanWorld.RadiusOf(world),north/OceanWorld.RadiusOf(world),height);
    }

    // Sun and wind over one place at one time, the same for the game, the
    // preview, the forecast and a home that nobody has looked at for hours.
    internal readonly struct HomeSky
    {
        internal readonly SolarLight Star;
        internal readonly Vector3 Wind; // Level, east and north.
        internal readonly float Cover, Column, Density, Speed, Rain, PressureSeverity;
        internal readonly bool Foul;

        internal HomeSky(in HomeSpot at,double epoch,float seconds)
        {
            Star=SolarSystem.Surface(at.World,at.Latitude,at.Longitude,at.Height,epoch);
            var point=OceanWorld.PointOn(at.World,at.Latitude,at.Longitude);
            var front=new Squall.FrontReading(at.World,point,seconds,at.Height+HomeSources.Hub);
            Rain=front.Rain;
            PressureSeverity=front.Hazard.Severity(front.Storm);
            Foul=OutsideAir.Foul(front.Hazard);
            Wind=new Vector3(front.Wind.x,0,front.Wind.z);
            Speed=Wind.magnitude;
            Density=1.225f*front.Density;
            Column=Squall.DensityFor(at.World,at.Height);
            float overhead=1-Mathf.SmoothStep(0,1,Mathf.InverseLerp(front.CloudBase,front.CloudTop,at.Height));
            Cover=Star.Direction.y>0 && overhead>0 ? overhead*Squall.CoverOn(at.World,
                Squall.LightColumn(at.World,point,Star,at.Height,front.CloudBase,front.CloudTop),seconds) : 0;
        }
    }

    internal static class HomeSources
    {
        internal const float Area=4.5f, Yield=.22f, Stow=30;                     // Solar, square metres, share and m/s.
        internal const float Swept=4.5f, Grip=.32f, Rated=1.5f, Hub=4.2f;         // Rotor, square metres, share, kW and m.
        internal const float Cut=3, Brake=25, Release=20, Shy=22.5f, Lee=.4f;     // Wind, m/s.
        internal const float Wake=15, Taken=.3f; // Metres that a rotor stirs the air, and the part it takes right beside it.

        // A cell that faces the sun, under the air and the cloud on the way.
        internal static float Sun(in SolarLight star,float column,float cover,float speed,float shade,out HomeReason why)
        {
            float up=star.Direction.y;
            why=HomeReason.Night;
            if(!(up>0) || star.Flux<=0) { if(up>0) why=HomeReason.Eclipse; return 0; }
            bool flat=speed>Stow;
            why=star.Visibility<.6f && up>.03f?HomeReason.Eclipse:shade>=1?HomeReason.Shade:shade>0?HomeReason.PartialShade:
                flat?HomeReason.Flat:cover>.35f?HomeReason.Clouds:up<.2f?HomeReason.LowSun:HomeReason.None;
            return Area*Yield*Incident(star.Flux,up,column,cover,flat,shade)*.001f;
        }

        static float Incident(float flux,float up,float column,float cover,bool flat,float shade)
        {
            float mass=1/Mathf.Max(up,.05f);
            float beam=flux*Mathf.Pow(.76f,Mathf.Pow(mass*column,.678f))*(1-.86f*cover);
            float diffuse=flux*up*(.10f+.12f*cover);
            if(flat) beam*=up;
            return beam*(1-shade)+diffuse;
        }

        // Horizontal irradiance divided by clear overhead sun at the same
        // distance and air column. An eclipse dims only the numerator.
        internal static float Daylight(in HomeSky sky)
        {
            float up=sky.Star.Direction.y;
            if(up<=0) return 0;
            float noon=SolarSystem.ReferenceFlux*sky.Star.Irradiance;
            return Incident(sky.Star.Flux,up,sky.Column,sky.Cover,true,0)/Incident(noon,1,sky.Column,0,true,0);
        }
        internal static float Sun(in HomeSky sky,float shade,out HomeReason why) => Sun(sky.Star,sky.Column,sky.Cover,sky.Speed,shade,out why);

        internal static float Solar(in HomeSky sky,in HomeFitting f,out HomeReason why)
        {
            if(f.Folded) { why=HomeReason.Folded; return 0; }
            // Beam is linear in exposed area. Diffuse light reaches every leaf.
            return Leaves(f.Kind)*Sun(sky,f.SolarShade,out why);
        }

        internal static int Leaves(HomeKind kind) => kind==HomeKind.SolarArray?20:1;

        internal static float Rotor(float speed,float density) =>
            speed<Cut?0:Mathf.Min(Rated,.5f*density*Swept*Grip*speed*speed*speed*.001f);

        // The brake holds until the gale has clearly passed.
        internal static bool Braked(bool stopped,float speed) => stopped?speed>=Release:speed>Brake;

        // Part of the wind's power that is left for a rotor among others, as a
        // mean over every direction the wind may come from.
        internal static float Room(HomeSite site,Vector3 at,ushort self)
        {
            float left=1;
            foreach(var f in site.Fittings.Values)
            {
                if(f.Kind!=HomeKind.Turbine || f.Id==self) continue;
                float gap=new Vector2(f.Position.x-at.x,f.Position.z-at.z).magnitude;
                if(gap<Wake) left*=1-Taken*(1-gap/Wake);
            }
            return left;
        }

        internal static float Wind(in HomeSky sky,bool lee,ref bool stopped,out HomeReason why,float room=1)
        {
            float speed=sky.Speed*(lee?Lee:1);
            stopped=Braked(stopped,speed);
            why=stopped?HomeReason.Storm:speed<Cut?HomeReason.Calm:lee?HomeReason.Lee:room<.75f?HomeReason.Crowded:HomeReason.None;
            return stopped?0:room*Rotor(speed,sky.Density);
        }

        internal static string Explain(HomeReason why,float speed) => why switch
        {
            HomeReason.Night=>"Night side", HomeReason.Eclipse=>"Eclipse", HomeReason.Shade=>"In shade", HomeReason.Clouds=>"Clouds", HomeReason.LowSun=>"Low sun",
            HomeReason.PartialShade=>"Partly shaded", HomeReason.Folded=>"Folded",
            HomeReason.Flat=>$"Lying flat, {speed:0} m/s", HomeReason.Calm=>$"Calm, {speed:0} m/s", HomeReason.Lee=>$"Sheltered, {speed:0} m/s", HomeReason.Crowded=>"Too close to others",
            HomeReason.Storm=>$"Stopped for storm, {speed:0} m/s", _=>""
        };

        // A cheap local day preview while moving the placement cursor.
        internal const int Samples=24;
        internal static float Forecast(HomeKind kind,in HomeSpot at,double epoch,float seconds,float room=1)
        {
            float sum=0;
            bool stopped=false;
            for(int i=0;i<Samples;i++)
            {
                float t=(float)((i+.5)*SolarSystem.DayOf(at.World)/Samples);
                var sky=new HomeSky(at,epoch+t,seconds+t);
                sum+=kind!=HomeKind.Turbine?Leaves(kind)*Sun(sky,0,out _):Wind(sky,false,ref stopped,out _,room);
            }
            return sum/Samples;
        }
    }

    internal sealed partial class HomePower
    {
        const int Steps=64, Gusts=4;
        // Panels and rotors, in the order of their fittings.
        readonly List<ushort> makers=new();
        internal IReadOnlyList<ushort> Makers => makers;
        readonly Dictionary<ushort,float> spread=new();
        internal float Room(ushort turbine) => spread.TryGetValue(turbine,out float room)?room:1;
        void Crowd(HomeSite site)
        {
            spread.Clear();
            foreach(ushort id in makers) if(site.Fittings[id] is { Kind:HomeKind.Turbine } f) spread[id]=HomeSources.Room(site,f.Position,id);
        }

        internal static HomeSpot Spot(HomeSite site) => new(site.Anchor.World,site.Anchor.East,site.Anchor.North,Mathf.Max(0,site.Anchor.Level));

        internal static float Outside(HomeSite site,double epoch)
        {
            var at=Spot(site);
            return WorldClimate.Celsius(at.World,at.Latitude,at.Longitude,at.Height,at.Height,epoch);
        }

        // Someone is near and nobody is in. Lamps burn as they were left and the
        // air is held, and kept warm or cool. Wall heaters take over temperature control even while away.
        internal static Load Idle(HomeSite site,double? epoch=null)
        {
            var load=new Load { Press=site.Stock<HomeLedger.Heap?site.Power.Presses*PressKW:0, Heat=Furnaces.Load(site) };
            load.Outside=Outside(site,epoch??BinarySystem.Time);
            float hold=WorldClimate.Keep(load.Outside);
            foreach(var g in site.Air.Rooms)
            {
                if(g.Units==0) continue;
                double idle=UnitKW*g.Units+CellKW*g.Cells;
                load.Air+=idle;
                // The air circuit pays for holding temperature and up to
                // another idle load to recover from a 20 degree shortfall.
                if(!g.Exposed && g.Target==0) load.Air+=idle*(hold+Math.Min(1,Math.Abs(HomeAir.Comfort-g.Celsius)/20));
            }
            load.Lights=Lighting(site);
            return load;
        }

        internal static double Lighting(HomeSite site)
        {
            double lights=0;
            foreach(var f in site.Fittings.Values)
            {
                if(f.Kind==HomeKind.Lamp && (f.State&HomeFitting.On)!=0) lights+=LampKW;
                else if(f.Kind is HomeKind.Panel or HomeKind.Printer or HomeKind.Furnace or HomeKind.Thermometer
                    or HomeKind.Heater or HomeKind.Cooler) lights+=PanelKW;
            }
            foreach(var p in site.Parts.Values)
            {
                if(p.Kind==HomeKind.FieldDoor) lights+=LampKW;
                if(HomeShape.Doorway(p.Kind) && !p.Framed && p.Is(HomePart.AutoClose)) lights+=DoorKW;
            }
            return lights;
        }

        // Every source together. A turbine keeps its brake in its own state.
        internal void Gather(HomeSite site,in HomeSky sky,out double sun,out double wind)
        {
            sun=wind=0;
            foreach(ushort id in makers)
            {
                var f=site.Fittings[id];
                bool hidden=(f.State&HomeFitting.Shade)!=0;
                if(f.Kind!=HomeKind.Turbine) { sun+=HomeSources.Solar(sky,f,out _); continue; }
                bool stopped=(f.State&HomeFitting.Stopped)!=0, was=stopped;
                wind+=HomeSources.Wind(sky,hidden,ref stopped,out _,Room(id));
                if(stopped==was) continue;
                f.State=(byte)(f.State^HomeFitting.Stopped);
                site.Fittings[id]=f;
            }
        }

        // Catch up on the time that nobody was near, in at most 64 steps. Both
        // clocks run in a line. Gusts are shorter than a step, so the wind is
        // looked at four times in each. Lamps go out behind the last to leave and
        // closed rooms hold, so presses, heaters and furnaces work. Returns the part of the
        // time in which there was power to fill a room.
        internal float Settle(HomeSite site,double epoch,double seconds,bool server=false)
        {
            double gone=epoch-site.Epoch;
            if(!(gone>0) || !double.IsFinite(gone)) { site.Clock(epoch,seconds); return Share; }
            int count=(int)Math.Clamp(Math.Ceiling(gone/60),1,Steps);
            double from=site.Epoch, sky0=site.Weather, share=0;
            var load=new Load { Press=Idle(site).Press };
            // The printer feed stays on the low-power circuit while the lamps sleep.
            foreach(var f in site.Fittings.Values) if(f.Kind==HomeKind.Printer) load.Lights+=PanelKW;
            var at=Spot(site);
            for(int i=0;i<count;i++)
            {
                double sun=0, wind=0;
                for(int g=0;g<Gusts && makers.Count>0;g++)
                {
                    double t=(i+(g+.5)/Gusts)/count;
                    var sky=new HomeSky(at,from+gone*t,(float)(sky0+(seconds-sky0)*t));
                    Gather(site,sky,out double s,out double w);
                    sun+=s/Gusts;
                    wind+=w/Gusts;
                }
                load.Heat=Furnaces.Load(site,gone/count);
                if(site.Air.Rooms.Count>0)
                {
                    load.Outside=Outside(site,from+gone*(i+1)/count);
                    load.Heating=site.Air.Heating(gone/count,load.Outside);
                }
                Step(gone/count,sun,wind,load);
                if(server) ServerChargers(site,(float)(gone/count));
                if(site.Air.Rooms.Count>0) site.Air.Condition(gone/count,load.Outside,0,HeaterShare);
                double until=from+gone*(i+1)/count;
                site.Nights.Record(site,from+gone*i/count,until,HomeNights.Dark(at,until),0);
                Furnaces.Run(site,false,gone/count);
                if(Stored>1e-6 || sun+wind>0) share+=1.0/count;
            }
            site.Clock(epoch,seconds);
            return (float)share;
        }
    }
}
