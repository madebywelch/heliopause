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

        internal void Tick(Expedition game,float dt)
        {
            if(game.Crew?.Visiting==true) return;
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
