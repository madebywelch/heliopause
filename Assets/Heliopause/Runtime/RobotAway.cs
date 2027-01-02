using System;

namespace Heliopause
{
    internal sealed partial class HomePower
    {
        internal bool BankReady => Sum(Batteries)>.3;

        // Whether time alone can get a docked robot ready for an order. A bay
        // without wire, or an empty bank without panel or rotor, never will.
        internal bool CanReady(HomeSite site)
        {
            foreach(var c in site.Crews.Values)
                foreach(var u in c.Units)
                {
                    if(u.Out || !u.Stands || u.Displaced) continue;
                    if(u.Charging) return true; // Ends full, or with the next power step.
                    if(u.Charge<RobotUnit.Ready && (Batteries.Count>0 && makers.Count>0 || BankReady) &&
                        HomeField.Wired(site,site.Fittings[c.Id])) return true;
                }
            return false;
        }

        // On a dedicated server the power clock owns both live and replayed
        // charging. Movement ticks must never draw from the same interval.
        internal void ServerChargers(HomeSite site,float dt)
        {
            if(site.Crews.Count==0) return;
            foreach(var c in site.Crews.Values)
            {
                int source=HomeField.WiredCharger(site,site.Fittings[c.Id],true)?RobotCrew.Home:RobotCrew.None;
                if(c.Source!=source) { c.Source=source; c.Revision++; }
                foreach(var u in c.Units)
                {
                    bool charging=!u.Out && source==RobotCrew.Home && u.Charge<(u.Charging?1:.985f);
                    if(charging!=u.Charging) { u.Charging=charging; c.Revision++; }
                }
            }
            ChargeBuilders(site,dt);
        }

        // An unattended charger has no claim on a ship. Only energy already
        // in the wired bank can move, at the ordinary bank and socket rates.
        internal void ChargeBuilders(HomeSite site,float dt)
        {
            double budget=Math.Min(Batteries.Count*BatteryKW*dt/3600,Sum(Batteries)-.3);
            if(Dark || !(budget>0)) return;
            foreach(var crew in site.Crews.Values)
            {
                if(crew.Source!=RobotCrew.Home) continue;
                foreach(var u in crew.Units)
                {
                    if(u.Out || !u.Charging) continue;
                    double want=u.Demand(dt);
                    double paid=Drain(Batteries,Math.Min(budget,want));
                    Used+=paid;
                    budget-=paid;
                    crew.Deliver(u,paid);
                }
            }
        }
    }

    internal sealed partial class HomeField
    {
        double workSeconds;

        // Crew homes are saved against the older solo flight's epoch. Use
        // the time of this particular home instead, including any unworked
        // remainder if the pilot leaves in the middle of catching up.
        internal double BuilderTime(HomeSite site)
        {
            if(!Host || site.Crews.Count==0 || Of(site) is not { Dormant:true } v ||
                v.Awake || v.Distance<Working || v.Unsafe || Attended(site) || Obstructed(site) || Useful(site)<=0) return 0;
            return FlightRecord.Now-v.Owed;
        }

        internal void RestoreBuilders(HomeSite site,double time)
        {
            if(!Host) return;
            var v=Follow(site);
            Depart(v);
            double now=FlightRecord.Now;
            if(!v.Unsafe && time>0 && time<=now && double.IsFinite(site.Epoch))
                v.Owed=Math.Min(Useful(site),now-time);
        }

        // A held lane was never cleared. A blade still needs a live sweep.
        // Neither unloading the scene nor joining a crew can clear those stops.
        static void Depart(View v)
        {
            foreach(var crew in v.Site.Crews.Values)
            {
                crew.Asked=0;
                if(crew.Source>=0)
                {
                    crew.Source=RobotCrew.None;
                    foreach(var u in crew.Units) { u.Charging=false; u.Ticket=0; u.SocketSeconds=0; }
                    crew.Revision++;
                }
                foreach(var u in crew.Units)
                    if(u.Out && u.Stands && (u.Help || u.Held)) v.Unsafe=true;
            }
        }

        bool Obstructed(HomeSite site)
        {
            bool Near(in Perch spot) => !spot.Sunk && spot.World==site.Anchor.World &&
                site.Local(spot.East,spot.North).sqrMagnitude<HomeLedger.Hose*HomeLedger.Hose;
            foreach(var ride in game.Vehicles) if(ride.Left is Perch left && Near(left)) return true;
            for(int i=0;i<game.Manifest.Capacity;i++)
                if(game.Manifest[i] is { Stage:FreightStage.Ground } job && Near(job.Spot)) return true;
            return false;
        }

        // Give long absences only as much clock as this store and these
        // orders could use. Include a trip home and a recharge at each end.
        double Useful(HomeSite site)
        {
            int wanted=0;
            foreach(var pad in site.Pads.Values) if(!pad.Grading) wanted+=pad.Capacity-pad.Count;
            bool outThere=false;
            int plates=Ledger.Creative?wanted:site.Stock/(int)PadWork.PlateKg;
            foreach(var crew in site.Crews.Values)
                foreach(var u in crew.Units)
                {
                    if(u.Laden && u.Task==RobotTask.Plate) plates++;
                    if(u.Out || !u.Stands && !u.Help) outThere=true;
                }
            int work=Math.Min(wanted,plates);
            if(work==0 && !outThere) return 0;
            double trip=2*HomeLedger.Hose/RobotPlan.Empty;
            double charge=3600*RobotUnit.Room/RobotUnit.FillKW;
            return (work+1)*trip+2*charge;
        }

        // Only the host advances the ledger. Run the same rack, route, weld
        // and battery transitions as a visible crew, without touching the
        // observer's colliders, foliage, ship hold or power bus.
        void Sleep(View v,double now)
        {
            var site=v.Site;
            double gap=now-site.Epoch;
            if(!(gap>=0) || !double.IsFinite(gap)) return;
            Wire(site);
            site.Power.Settle(site,now,Weather);
            double useful=Useful(site);
            if(v.Unsafe || v.Awake || v.Distance<Working || Attended(site) || useful==0 || Obstructed(site))
                v.Owed=0;
            else
            {
                v.Owed=Math.Min(useful,v.Owed+gap);
                double left=Math.Min(workSeconds,v.Owed);
                workSeconds-=left;
                v.Owed-=left;
                people.Clear();
                wheels.Clear();
                for(;left>1e-6;left-=.1)
                {
                    float dt=(float)Math.Min(.1,left);
                    Builders(v,dt,true);
                    site.Power.ChargeBuilders(site,dt);
                }
            }
            if(v.Owed<1e-6) v.Owed=0;
            HomeLedger.Yield(site);
        }
    }
}
