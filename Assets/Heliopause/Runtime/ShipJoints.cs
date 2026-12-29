using UnityEngine;

namespace Heliopause
{
    // The engines of a hull with a plan. Bells hang on balls above the centre of
    // mass, so they lean to push through it. What is left of their swing steers.
    sealed class ShipJoints
    {
        const float Steer=2.2f, Rate=14, Vector=6;
        readonly ShipRig rig;
        readonly ShipType ship;
        readonly string[] bells,nozzles,rams;
        readonly Vector3 pivot,hold;
        Vector3 pose;
        float vector;

        internal ShipJoints(ShipRig rig,ShipType ship)
        {
            this.rig=rig;
            this.ship=ship;
            if(ship.Turning) return;
            bells=System.Array.ConvertAll(rig.Plan.main,o=>o.body);
            nozzles=System.Array.ConvertAll(rig.Plan.lift,o=>o.body);
            var links=new System.Collections.Generic.List<string>(rig.Links("Bell ram"));
            links.AddRange(rig.Links("Lift ram"));
            rams=links.ToArray();
            pivot=rig.Plan.Find(rig.Plan.bodies,b=>b.name==bells[0],bells[0]).pivot;
            hold=new(0,.65f,LandingSupport.Midships+ship.CargoArm);
        }

        // Degrees that the bells lean at rest, so that their thrust passes
        // through the centre of this load.
        internal float Lean(in ShipMass mass)
        {
            var centre=(rig.Plan.balance.centreEmpty*(mass.Kilograms-mass.PayloadKg)+hold*mass.PayloadKg)/mass.Kilograms;
            return Mathf.Atan2(pivot.y-centre.y,centre.z-pivot.z)*Mathf.Rad2Deg;
        }

        // Four engines on shafts, in the order of the plan: fore and aft, port and starboard.
        // Straight down she lifts and lands. On the way the fore pair keeps lifting and the
        // aft pair pushes. The fore pair never blows flatter than this, or its stream would
        // go into the engines behind it. Degrees down from level.
        internal const float Flattest=25;
        static readonly string[] shafts={ "engine fore port","engine fore starboard","engine aft port","engine aft starboard" };
        readonly float[] angles={ 90,90,90,90 }, speeds=new float[4];

        // How far she leans on her engines as wings, and which way she turns.
        internal static float Goal(int i,float push,bool weightless,float turn)
        {
            bool fore=i<2;
            float level=weightless ? fore ? 40 : 4 : fore ? 58 : 10;
            float angle=push>=0 ? Mathf.Lerp(90,level,push) : Mathf.Lerp(90,104,-push);
            // Turning to starboard the port side pushes harder.
            angle+=(i%2==0 ? -7 : 7)*turn;
            return Mathf.Clamp(angle,fore ? Flattest : -10,100);
        }

        // The same on a friend's ship, from the thrust that he sends.
        internal static void Follow(ChannelRig rig,float[] angles,float push,bool weightless,float dt)
        {
            if(rig.Plan is HeronPlan) { HeronModel.SetEngines(rig,angles,push,weightless,0,dt); return; }
            for(int i=0;i<4;i++) rig[shafts[i]]=angles[i]=Mathf.Lerp(angles[i],Goal(i,push,weightless,0),1-Mathf.Exp(-5*dt));
            rig.Pose();
        }

        void Swing(Expedition game,float dt)
        {
            bool live=game.DriveReady && !game.Lost, up=game.Hovering || game.InOrbit;
            float push=live && up && !game.Local.Lifting ? Mathf.Clamp(game.Translation.z,-1,1) : 0;
            // Near the ground they hold her.
            if(up && !game.InOrbit) push*=Mathf.InverseLerp(1.5f,7,game.Local.Clearance);
            float turn=live && up ? Mathf.Clamp(game.Torque.x,-1,1) : 0;
            if(rig.Works.Plan is HeronPlan) { HeronModel.SetEngines(rig.Works,angles,push,game.InOrbit,turn,dt); return; }
            for(int i=0;i<4;i++)
            {
                float next=Mathf.SmoothDamp(angles[i],Goal(i,push,game.InOrbit,turn),ref speeds[i],.28f,120,dt);
                if(Mathf.Abs(next-angles[i])<.0005f) continue;
                angles[i]=next;
                rig.Works[shafts[i]]=next;
            }
            rig.Works.Pose();
        }

        internal void Tick(Expedition game,float dt)
        {
            if(game.Crew?.Visiting==true) return;
            if(ship.Turning) { Swing(game,dt); return; }
            bool live=game.DriveReady && !game.Lost;
            // Pitching down lifts the tail, and a turn to starboard swings it to port.
            var goal=live ? new Vector3(Lean(game.Mass)-Steer*game.Torque.y,-Steer*game.Torque.x,0) : Vector3.zero;
            float push=live && (game.Hovering || game.InOrbit) ? -Vector*Mathf.Clamp(game.Translation.z,-1,1) : 0;
            var next=Vector3.MoveTowards(pose,goal,Rate*dt);
            float turn=Mathf.MoveTowards(vector,push,Rate*dt);
            if(next==pose && turn==vector) return;
            pose=next;
            vector=turn;
            foreach(var bell in bells) rig.Tilt(bell,Quaternion.Euler(pose));
            foreach(var nozzle in nozzles) rig.Turn(nozzle,vector);
            foreach(var ram in rams) rig.Follow(ram);
        }
    }

    public sealed partial class Expedition
    {
        // Null for Kestrel's family, whose nozzles are fixed.
        internal ShipJoints Joints {get;private set;}
    }
}
