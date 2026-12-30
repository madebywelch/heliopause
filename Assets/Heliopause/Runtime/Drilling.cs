using System;
using System.Collections.Generic;
using UnityEngine;

namespace Heliopause
{
    [Serializable]
    internal struct WellRecord
    {
        public Pool First;
        public Drawdown[] Beds;
        public WellState Own;
        public GroundPump Portable;
        [Serializable] internal struct Visitor { public string Pilot; public WellState Ship; }
        public Visitor[] Guests;

        internal readonly bool Valid(ShipType hull)
        {
            if(!Portable.Valid || !Own.Valid || hull!=ShipType.Turnstone && (Own.Attached || Own.Grams>0)) return false;
            if(First.Kind!=0 && (!First.Valid || !First.Seep)) return false;
            if(Beds is { Length:>0 } && !new PoolStore().Restore(Beds)) return false;
            if(Guests is not { Length:>0 }) return true;
            var names=new HashSet<string>();
            foreach(var row in Guests)
                if(string.IsNullOrEmpty(row.Pilot) || row.Pilot.Length>20 || !row.Ship.Valid || !names.Add(row.Pilot)) return false;
            return true;
        }
    }

    internal sealed class Drilling
    {
        internal readonly Pools Finder=new();
        internal readonly PoolStore Store=new();
        internal readonly Dictionary<string,WellState> Visitors=new();
        internal WellState Own;
        internal GroundPump Portable;
        internal float Drop;
        internal bool Shake;
        internal Vector3 Lead;
        float remainder;

        // The load belongs to this pilot. The pressure belongs to the
        // shared bed, even while the pump is idle or its pilot is away.
        internal WellState Measured(WellState well)
        {
            if(!well.Attached) return well;
            well.Used=Store.Used(well.Bed);
            if(well.Phase==Pump.Dry && well.Used<well.Bed.Stock) well.Phase=Pump.Stopped;
            return well;
        }

        internal static Pool Starter(in LandingSite landing) => landing.World==0 ?
            new Pool { Kind=Pool.Oil, East=(int)Math.Round(landing.East), North=(int)Math.Round(landing.North), Seep=true } : default;

        // The vent breaks through on the forward starboard side of the
        // six metre lens. Keep the drill axis and saved bed where they are.
        internal Vector4 Seep(int world,double east,double north)
        {
            var bed=Finder.First;
            if(!bed.Seep || world!=bed.World || !Store.SurveyReady) return default;
            float x=(float)(bed.East-east)+4, z=(float)ImpactField.Wrap(bed.North-north)+4;
            float left=(bed.Stock-Store.Used(bed))/(float)bed.Stock;
            return new Vector4(x,z,3*Mathf.Sqrt(left),1);
        }

        // Distance from the vent as SeepFilm in Lodes.hlsl bends it, with the
        // two noise bands that break up the outline.
        internal static float Film(Vector2 q)
        {
            float broad=OceanWorld.Noise(new Vector3(q.x*1.3f,q.y*1.3f,2));
            float fine=OceanWorld.Noise(new Vector3(q.x*6,q.y*6,7));
            return q.magnitude*(.85f+.24f*broad+.06f*fine);
        }

        internal const float Apron=4.6f;

        // Oil and the dead rim around it, which stays when the vent runs dry.
        internal bool Barren(int world,double east,double north)
        {
            var seep=Seep(world,east,north);
            var q=new Vector2(-seep.x,-seep.y);
            return seep.w>0 && q.sqrMagnitude<36 && Film(q)<Apron;
        }

        internal void Open(in LandingSite landing,WellRecord saved=default)
        {
            Finder.First=saved.First.Kind!=0 ? saved.First : Starter(landing);
            Store.Restore(saved.Beds);
            Portable=saved.Portable;
            Drop=0;
            Shake=false;
            Lead=default;
            if(Portable.Laid) Finder.Remember(Portable.Bed);
            if(saved.Beds!=null) foreach(var row in saved.Beds) Finder.Remember(row.Bed);
            if(saved.Own.Attached) Finder.Remember(saved.Own.Bed);
            Visitors.Clear();
            if(saved.Guests!=null) foreach(var row in saved.Guests)
            {
                if(row.Ship.Attached) Finder.Remember(row.Ship.Bed);
                Visitors.Add(row.Pilot,Measured(row.Ship));
            }
            Own=Measured(saved.Own);
            // The clock never drills while the game is closed. The pilot checks
            // that the gear still stands on the same bed before resuming.
            if(Own.Running) Own.Phase=Pump.Stopped;
            remainder=0;
        }

        internal WellRecord Capture()
        {
            var saved=new WellRecord { First=Finder.First, Portable=Portable, Beds=Store.Capture(), Own=Measured(Own) };
            if(Visitors.Count>0)
            {
                saved.Guests=new WellRecord.Visitor[Visitors.Count];
                int i=0;
                foreach(var pair in Visitors)
                    saved.Guests[i++]=new WellRecord.Visitor { Pilot=pair.Key, Ship=Measured(pair.Value) };
            }
            return saved;
        }

        // The port stand marked Clamp in TurnstonePlan, on the open drill deck.
        internal static bool AtConsole(Vector3 feet) => feet.x< -1.17f && Mathf.Abs(feet.y-.18f)<.4f &&
            (feet-new Vector3(-1.53f,.18f,2.8f)).sqrMagnitude<=1;

        internal static Place Axis(in CrewFrame ship) =>
            Place.Of(ship).Offset(ship.Rotation*new Vector3(0,0,2.35f));

        // The hole is under the drill, not under the ship's centre or the helm.
        internal bool Locate(in CrewFrame ship,out Pool bed,out Vector3 offset)
        {
            bed=default;
            offset=default;
            if(ship.Orbit || ship.InTransfer || ship.Altitude>3000 || !CrewCoordinates.Valid(ship) ||
                (uint)ship.World>=OceanWorld.WorldCount) return false;
            return Finder.Near(Axis(ship),out bed,out offset);
        }

        internal static bool Settled(in CrewFrame ship) => ship.Landed && !ship.Afloat && !ship.Lost &&
            ship.Gear && ship.Integrity>0 && ship.Velocity.sqrMagnitude<1;

        internal static bool Fixed(in CrewFrame ship) => Settled(ship) && (ship.Rotation*Vector3.up).y>.985f;

        internal bool Over(in CrewFrame ship,out Pool bed) =>
            Locate(ship,out bed,out var offset) && offset.sqrMagnitude<=bed.Radius*bed.Radius && Fixed(ship);

        internal bool Ask(ref WellState well,in CrewFrame ship,WellOrder order)
        {
            bool ready=Over(ship,out var bed) && ship.Power>1;
            return well.Order(order,Store,bed,ready);
        }

        internal void Run(ref WellState well,in CrewFrame ship,float dt,ref float pending)
        {
            if(!well.Running || !(dt>0 && float.IsFinite(dt))) { pending=0; return; }
            pending+=Math.Min(1,dt);
            if(pending<WellState.Step) return;
            bool fixedDown=Over(ship,out var here) && here.Key==well.Bed.Key;
            while(pending>=WellState.Step)
            {
                pending-=WellState.Step;
                well.Advance(Store,fixedDown,ship.Power>1 || well.Phase==Pump.Lifting && ship.Power>0);
            }
        }

        internal float Power(Expedition game,float dt)
        {
            if(!Own.Running || dt<=0) return 0;
            float load=Own.KW;
            if(game.Crew?.Active!=true || game.Crew.IsHost) Run(ref Own,game.WellFrame,dt,ref remainder);
            return load;
        }
    }

    public sealed partial class Expedition
    {
        internal readonly Drilling Drill=new();
        internal CrewFrame WellFrame => new()
        {
            World=OceanWorld.World, Latitude=Latitude, Longitude=SurfaceAngle, Altitude=Altitude,
            Rotation=Rotation, Landed=FreightLanded && !Jacking && damage.LegsIntact==4, Orbit=InOrbit,
            Integrity=damage.Integrity, Power=PowerPercent, Velocity=PilotVelocity, Gear=GearDown
        };
        internal WellState Well => Crew?.Visiting==true ? Crew.Get<CrewWells>()?.See(Crew.Me.Aboard)??default : Drill.Own;
        internal bool DrillLocked => Drill.Own.Attached || Crew?.Get<CrewWells>()?.Awaiting==true;

        internal bool AtWellConsole => Seat==Station.Walking && Hull==ShipType.Turnstone && Crew?.Visiting!=true &&
            !Exterior && !Outside && !ChangingSeat && !Dressing && !Walk.Floating && !Fall.Loose && !Lost &&
            Drilling.AtConsole(transform.position);

        internal bool WellAction(WellOrder order)
        {
            if(Hull!=ShipType.Turnstone || Crew?.Visiting==true) return false;
            if(Seat!=Station.Helm && (!AtWellConsole || PowerPercent<=0 || !systems.IsOn("Instruments"))) return false;
            return Crew?.Active==true && !Crew.IsHost ? Crew.Get<CrewWells>().Request(order) :
                Drill.Ask(ref Drill.Own,WellFrame,order);
        }
    }
}
