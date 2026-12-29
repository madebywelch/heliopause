using System;
using UnityEngine;

namespace Heliopause
{
    // The way a ship opens its hold to the ground. The leaf that keeps the air in
    // is also the ramp. When it may move and how it follows the ground is the
    // same for every hull. The shape of the leaves belongs to each.
    public abstract class SternGate : IDisposable
    {
        public Transform Root {get;private protected set;}
        public float Progress {get;private protected set;}
        // Share of the opening that air can pass.
        public float Aperture {get;private protected set;}
        // Degrees below the deck.
        public float SlopeDegrees {get;private protected set;}
        // The far edge of the ramp on the centre line.
        public Vector3 Tip {get;private protected set;}
        // The sill that it hinges on.
        internal abstract Vector3 Sill {get;}
        // How far aft its switch inside the hold is.
        internal abstract float Switch {get;}
        // Half the width and the height of the clear opening.
        internal abstract Vector2 Portal {get;}
        public bool Safe => Progress==0;
        public bool Open => Progress==1;
        public bool Moving => !Safe && !Open;
        public abstract bool Walkable {get;}
        // False when the toe hangs or lands on ground too steep to step onto.
        internal bool Footed {get;private protected set;}
        // The leaf that rain meets at the seal, if it stands in the opening.
        public virtual BoxCollider Interlock => null;

        private protected readonly bool contacts;
        private protected bool disposed;
        // The struts have moved the deck since the toe was fitted, or somebody
        // has dug or poured near it.
        bool shifted;
        int dug;
        float fitted, settled;
        bool measured;

        private protected SternGate(bool contacts) => this.contacts=contacts;

        // Seconds for the whole stroke.
        private protected abstract float Duration {get;}
        // Someone on, under or in front of it.
        public abstract bool Blocked(Vector3 deckFeet);
        // Opening moves away from the hold. A passenger waiting against the gate
        // or riding on top is safe. Anyone underneath stops it.
        public abstract bool BlocksLowering(Vector3 feet);
        internal abstract bool IsRider(Vector3 feet);
        internal abstract bool IsTread(in RaycastHit hit);
        // Whether a wheel rolls on this and not against it, and how much higher a
        // tyre rides that still rests on the edge of the tread before.
        internal abstract bool SupportsWheels(Collider shape);
        internal virtual float TyreRise(Vector3 hit,Vector3 up,float radius) => 0;
        internal abstract bool RiderMotion(Vector3 feet,out Vector3 carry);
        public abstract bool Aim(Ray ray);
        internal abstract bool Fit(out float slope,bool flight=false);
        public abstract void Pose(float progress,float slopeDegrees);
        internal virtual void LightWork(bool deck) {}
        private protected virtual void Release() {}

        // Degrees that it opens to with nothing below to stand on.
        private protected abstract float Level {get;}
        // Half the depth and half the width of what stands on the ground.
        internal abstract Vector2 Foot {get;}
        // The mark that the toe presses into the ground, how much lower the drawn
        // tread is there than the solid one, and what becomes of it without the ship.
        internal float Sunk {get;private protected set;}
        internal virtual void Bed(Expedition game,bool landed,float dt) {}
        internal virtual void Depart(Expedition game) {}
        internal virtual float Drop(Vector3 deck) => 0;

        // Hinge and far edge of the open ramp of any ship, from what crews send.
        internal static (Vector3 sill,Vector3 tip) Line(ShipType ship,float progress,float slope)
        {
            if(ship.Plan==null) return (CargoRamp.Hinge,CargoRamp.TipAt(progress,slope,out _,out _));
            var ramp=ShipPlan.Load(ship.Plan).ramp;
            return (ramp.hinge,ramp.hinge+Quaternion.Euler(ramp.slope-slope,0,0)*(ramp.toe-ramp.hinge));
        }

        // Only something solid in the way keeps it shut. Anywhere but on settled
        // ground it runs out as far as it does over level ground.
        public bool CanDeploy(Expedition game)
        {
            if(disposed || !contacts || game.Lost || game.AtTitle) return false;
            if(!Safe) return true;
            if(!Fit(out float slope,!game.FreightLanded)) return false;
            SlopeDegrees=slope;
            return true;
        }

        public void Tick(Expedition game,float dt,bool requested)
        {
            if(disposed || !(dt>0) || !float.IsFinite(dt)) return;
            float target=requested?1:0;
            if(Progress!=target)
            {
                bool occupied=requested
                    ? BlocksLowering(game.transform.position) || game.Crew?.RampSweepBlocked==true
                    : InUse(game);
                // Hold the gate until the struts stop moving, then measure. In orbit none do.
                if(!occupied && (!requested || !Safe || (game.InOrbit || game.Local.Settled) && CanDeploy(game)))
                    Pose(Mathf.MoveTowards(Progress,target,dt/Duration),SlopeDegrees);
                (fitted,measured)=(SlopeDegrees,true);
            }
            bool stirred=false;
            if(Safe) shifted=false;
            else if(!game.Local.Settled || game.Aloft || GroundLedger.Stirred(ref dug,game.Latitude*OceanWorld.Radius,
                game.SurfaceAngle*OceanWorld.Radius,30)) shifted=true;
            // Freight changes the ride height. Follow it with the toe once
            // the deck is still and nobody is on or under the ramp. One that was open
            // in the air comes down level and finds the ground the same way.
            if(Open && requested && measured && game.FreightLanded && game.Local.Settled &&
                (shifted || fitted!=SlopeDegrees) && !InUse(game))
            {
                if(shifted) fitted=Fit(out float slope) ? slope : SlopeDegrees;
                shifted=false;
                Pose(Progress,Mathf.MoveTowards(SlopeDegrees,fitted,2*dt));
            }
            // Held out into the stream it shivers, unless somebody stands on it.
            else if(Open && requested && game.Aloft && game.Ram>.02f && !InUse(game))
            {
                // One that was fitted to the ground eases out to level first.
                settled=Mathf.MoveTowards(settled,Level,6*dt);
                Pose(Progress,settled+1.1f*Mathf.Min(1,game.Ram)*Mathf.Sin(Time.time*17)*Mathf.Sin(Time.time*5.3f+1));
                stirred=true;
            }
            if(!stirred) settled=SlopeDegrees;
            LightWork(!Safe && game.systems.IsOn("Deck"));
            Bed(game,game.FreightLanded,dt);
        }

        bool InUse(Expedition game) => Blocked(game.transform.position) ||
            game.Crew?.RampBlocked==true || game.VehicleOnRamp;

        public void Dispose()
        {
            if(disposed) return;
            disposed=true;
            Release();
        }
    }
}
