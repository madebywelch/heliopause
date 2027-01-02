using System;
using System.Collections.Generic;
using UnityEngine;

namespace Heliopause
{
    // Search outward from arrival over several frames. Keep the first mild daylight
    // clearing fixed through braking. A night arrival can still use the nearest safe one.
    internal struct LumenSearch
    {
        internal const int World=2;
        internal LandingSite Site;
        LandingSite fallback;
        int sample;
        double east,north;
        List<FloraField.StandingTrunk> trunks;

        // Fits checks the bed and the ramp. A waypoint cannot reserve a clearing
        // like a starting berth, so look for obstructions without removing any.
        bool Blocked(int x,int z,FloraHistory flora)
        {
            const float radius=10;
            if(OceanWorld.OverlapsRock(World,x,z,radius)) return true;
            trunks??=new();
            FloraField.SolidTrunks(World,x,z,radius,flora,OceanWorld.OverlapsRock,trunks);
            return trunks.Count!=0;
        }

        internal static bool Low(float height)
        {
            var gas=WorldAtmosphere.Sample(World,height,1);
            return OutsideAir.Ambient(World,100*gas.OxygenKPa/OutsideAir.SeaLevel,gas.PressureKPa,false);
        }

        internal void Step(double latitude,double longitude,double epoch,FloraHistory flora)
        {
            if(Site.Valid) return;
            double r=OceanWorld.Radius;
            if(sample==0) (east,north)=(Math.Clamp(latitude,-1.52,1.52)*r,longitude*r);
            for(int i=0;i<12;i++)
            {
                if(sample>=256 && fallback.Valid) { Site=fallback; return; }
                int n=sample++;
                double angle=n*2.399963229728653;
                // Keep sampling inside the disc after the first sweep. A single
                // outer ring can stay entirely offshore.
                double distance=n<700 ? 32.0*n*Math.Sqrt(n) :
                    600000*Math.Sqrt((n*.7548776662466927)%1);
                const int grid=OceanWorld.Spacing;
                int x=grid*(int)Math.Round((east+Math.Cos(angle)*distance)/grid);
                int z=grid*(int)Math.Round(Math.IEEERemainder(north+Math.Sin(angle)*distance,2*Math.PI*r)/grid);
                if(Math.Abs(x)>1.54*r) continue;
                float y=OceanWorld.Height(x,z);
                if(y<3 || !Low(y+6) || !LandingSite.Fits(x,z,out var site) || Homes.Occupied(World,x,z,12)) continue;
                float temperature=WorldClimate.Celsius(World,site.Latitude,site.Longitude,y,y,epoch);
                if(Elements.Loses(Outfit.Cabin,temperature)) continue;
                var sun=SolarSystem.Surface(World,site.Latitude,site.Longitude,y,epoch);
                bool day=sun.Direction.y>.05f && sun.Visibility>.5f;
                if(!day && fallback.Valid) continue;
                // At most one unstreamed rock tile survey per frame.
                if(Blocked(x,z,flora)) return;
                if(day) Site=site;
                else fallback=site;
                return;
            }
        }
    }

    public sealed partial class Footing
    {
        internal bool OnDryLand => Grounded && !Climbing && Water<=.05f &&
            TerrainGap(body.position,out float gap) && Mathf.Abs(gap)<.25f;
    }

    public sealed partial class Expedition
    {
        LumenSearch lumenSearch;
        bool lumenWalk;
        internal LandingSite LumenSite => lumenSearch.Site;
        bool AtLumen => OceanWorld.World==LumenSearch.World && !Route.Active && !Route.InTransitSpace;
        bool LumenLanding => AtLumen && FreightLanded && !steps.Overturned && HullAir.Good;
        internal bool NeedRail => LumenLanding && !Outside && !Outfits.Suited(Outfit);

        void TrackLumen()
        {
            if(!AtLumen) { lumenSearch=default; return; }
            if(Lost || AtTitle || QuestDone(Quest.Breath) && QuestDone(Quest.Horizon)) return;
            if(!LumenLanding)
            {
                if(!QuestsHidden && QuestPin is (Quest.Horizon or Quest.Breath) && !QuestDone(QuestPin))
                    lumenSearch.Step(Latitude,SurfaceAngle,BinarySystem.Time,Flora);
                return;
            }
            personalQuests|=1<<(int)Quest.Horizon;
            if(!Outfits.Suited(Outfit)) return;
            if(!lumenWalk && Outside && Seat==Station.Walking && Feet.OnDryLand && headAir.Good) lumenWalk=true;
            if(lumenWalk && !Outside && !DoorOpen && !OnSuit && suitSeconds>=SuitCapacity)
                personalQuests|=1<<(int)Quest.Breath;
        }

        QuestStep LumenFlight()
        {
            if(Outside) return new("Board Swift through the side door.",door:true);
            if(Seat!=Station.Helm) return new("Take the helm of Swift.",helm:true);
            if(Route.Active) return "Stay in warp until arrival.";
            if(AtLumen)
            {
                if(FreightLanded && !HullAir.Good) return "Lift off. Find lower ground with good air.";
                if(!LumenSite.Valid) return "Brake while we look for dry ground.";
                if(InOrbit) return "Brake out of orbit toward Low ground.";
                if(!GearDown) return "Lower the landing gear.";
                return "Land at Low ground or another dry low spot.";
            }
            if(!EngineOn) return "Start the engine.";
            if(!systems.IsOn("Instruments")) return "Turn on Instruments.";
            if(!InOrbit) return "Climb until you reach orbit.";
            if(Route.Assisting || Route.Waiting) return Route.Waiting?"Stay in orbit until the path clears.":"Let Swift line up for warp.";
            if(!Route.DestinationSet || Route.TargetWorld!=LumenSearch.World) return "Choose Lumen on the map. Set waypoint.";
            if(PowerPercent<Transfer.WarpReserve) return $"Charge to {Transfer.WarpReserve}% for warp.";
            if(Route.Detour) return $"Path blocked. Warp to {OceanWorld.Name(Route.Obstacle)} first.";
            if(Route.WaitRequired && !Route.CanWait) return "Coast until the path clears.";
            return "Choose Align + warp on the map.";
        }

        QuestPlan LumenPlan(Quest quest)
        {
            bool done=QuestDone(quest), landed=LumenLanding;
            string name=QuestBits.Name(quest);
            var costs=Array.Empty<QuestCost[]>();
            if(quest==Quest.Horizon)
            {
                bool selected=AtLumen || (Route.DestinationSet || Route.Active) && Route.TargetWorld==LumenSearch.World;
                return new(done,name,"Find a place to breathe under Lumen’s clouds.",costs,"",
                    "Landed on Lumen in good air.","Pin Breath on Lumen for a short walk.",
                    (selected,selected?"Set a course for Lumen.":LumenFlight()),
                    (AtLumen,selected && !AtLumen?LumenFlight():"Warp to Lumen."),
                    (landed,AtLumen?LumenFlight():"Brake and land on low, dry ground."));
            }

            bool suited=Outfits.Suited(Outfit);
            bool returning=lumenWalk || Outside && (AirWarning || !suited || !headAir.Good);
            bool full=suited && suitSeconds>=SuitCapacity;
            string air=landed?$"Good air   {HullAir.Oxygen:0.0} kPa oxygen   {Settings.Heat(Elements.Open*1.8f+32)}":"";
            bool ready=suited && (full || Outside || DoorOpen && AirTime(suitSeconds)>Spacewalk.Caution(Outfit));
            QuestStep Prepare()
            {
                if(Seat!=Station.Walking) return new("Leave your seat.",leaveHelm:true);
                if(Outside) return new("Come back inside Swift.",door:true);
                if(!suited) return "Put on a suit from the rail or pack.";
                if(RampUnsealed) return "Close the stern ramp.";
                if(SideHatchOpen) return new("Seal Swift to refill your suit.",door:true);
                return "Keep Ventilation on until your suit is full.";
            }
            QuestStep WalkOut()
            {
                if(returning) return new("Come back inside Swift.",door:true);
                if(Outside) return "Step onto dry ground beside Swift.";
                if(Seat!=Station.Walking) return new("Leave your seat.",leaveHelm:true);
                if(Elements.Loses(Outfit,Elements.Outdoors)) return "Change suit or find milder ground.";
                if(!SideHatchOpen && !steps.CanOpen) return new("Lower the steps at the side door.",door:true);
                return new(SideHatchOpen?"Walk down the steps in your suit.":"Check the air light. Open the side door.",door:true);
            }
            return new(done,name,"Can you breathe here? Try a short walk beside Swift.",costs,air,
                "Back aboard. Suit full.","Good air here. Check again after a climb.",
                (landed,landed?"Land on low, dry ground on Lumen.":LumenFlight()),
                (lumenWalk || ready,!landed || ready || lumenWalk?"Put on a suit with a full tank.":Prepare()),
                (lumenWalk || Outside || SideHatchOpen,!landed || !ready || Outside || SideHatchOpen || lumenWalk?
                    "Check the air and open the side door.":WalkOut()),
                (lumenWalk,!landed || !ready || !SideHatchOpen && !Outside || lumenWalk?"Walk on dry ground beside Swift.":WalkOut()),
                (landed && !Outside && lumenWalk,new QuestStep("Come back inside Swift.",door:true)),
                (false,lumenWalk && !Outside?Prepare():"Seal Swift and refill your suit."));
        }
    }

    public sealed partial class Instruments
    {
        bool LumenMark(float w,float h,float scale)
        {
            if(questCard.width==0 || visorQuest is not (Quest.Horizon or Quest.Breath) ||
                game.QuestDone(visorQuest) || !CanShowPin() || game.Crew.Visiting) return false;
            if(game.Seat==Expedition.Station.Helm)
            {
                if(game.LumenSite.Valid && (!game.FreightLanded || !game.HullAir.Good))
                {
                    var site=game.LumenSite;
                    DrawPin(w,h,scale,PlacePoint(site.Latitude,site.Longitude,0),"Low ground",Brass,keepLabel:true);
                    return true;
                }
                if(game.InOrbit && OceanWorld.World!=LumenSearch.World && !game.Route.DestinationSet &&
                    game.pointer.Sky(LumenSearch.World).Seen)
                {
                    var ray=Quaternion.Inverse(game.Rotation)*(Vector3)FlightScenery.Disc(LumenSearch.World);
                    DrawPin(w,h,scale,game.eyes.transform.position+ray*(float)(game.pointer.RangeKm(LumenSearch.World)*1000),"Lumen",Brass,keepLabel:true);
                    return true;
                }
            }
            if(game.Seat!=Expedition.Station.Walking || game.Hull!=ShipType.Swift) return false;
            if(visorPlan.Helm)
            {
                if(!game.PointingAtHelm) HelmMark(w,h,scale);
                return true;
            }
            if(visorQuest==Quest.Breath && game.NeedRail && game.Model.Rig.Plan.suits?.pegs is { Length:2 } tips)
            {
                DrawPin(w,h,scale,(tips[0]+tips[1])*.5f-Vector3.up*.6f,"Suit rail",Brass);
                return true;
            }
            return false;
        }
    }
}
