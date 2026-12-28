using System;

namespace Heliopause
{
    internal sealed partial class HomePower
    {
        internal bool BankReady => Sum(Batteries)>.3;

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
                    double want=Math.Min((1-u.Charge)*RobotUnit.Room,RobotUnit.FillKW*dt/3600);
                    double paid=Drain(Batteries,Math.Min(budget,want));
                    Used+=paid;
                    budget-=paid;
                    u.Charge=Math.Min(1,u.Charge+(float)(paid/RobotUnit.Room));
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
                    foreach(var u in crew.Units) u.Charging=false;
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
        static double Useful(HomeSite site)
        {
            int wanted=0;
            foreach(var pad in site.Pads.Values) if(!pad.Grading) wanted+=pad.Capacity-pad.Count;
            bool outThere=false;
            int plates=site.Stock/(int)PadWork.PlateKg;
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
            double start=site.Weather;
            site.Power.Settle(site,now,Weather);
            double useful=Useful(site);
            if(v.Unsafe || v.Awake || v.Distance<Working || Attended(site) || useful==0 || Obstructed(site))
                v.Owed=0;
            else
            {
                v.Owed=Math.Min(useful,v.Owed+gap);
                double left=Math.Min(workSeconds,v.Owed);
                workSeconds-=left;
                var at=HomePower.Spot(site);
                var point=OceanWorld.PointOn(at.World,at.Latitude,at.Longitude);
                people.Clear();
                wheels.Clear();
                while(left>1e-6)
                {
                    double piece=Math.Min(2,left);
                    // Offline time precedes the current clock. During live
                    // travel the two clocks can advance at different rates.
                    double sky=v.Owed>gap ? Weather-v.Owed+piece/2 : start+(Weather-start)*(1-(v.Owed-piece/2)/gap);
                    if(sky<0) sky+=1<<17; // Journey.Sky wraps long absences.
                    var front=new Squall.FrontReading(at.World,point,(float)sky,at.Height+HomeSources.Hub);
                    if(!HomeSky.Severe(front))
                    {
                        for(double rest=piece;rest>1e-6;rest-=.1)
                        {
                            float dt=(float)Math.Min(.1,rest);
                            Builders(v,dt,true);
                            site.Power.ChargeBuilders(site,dt);
                        }
                    }
                    v.Owed-=piece;
                    left-=piece;
                }
            }
            if(v.Owed<1e-6) v.Owed=0;
            HomeLedger.Yield(site);
        }
    }
}
