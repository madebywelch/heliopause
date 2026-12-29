using UnityEngine;

namespace Heliopause
{
    // Four separate oleo struts carry the hull from first contact to rest and
    // back into the air. Force and torque act on the ship, and the ship's pose
    // alone sets each strut's length. Other crews see the same compression by
    // measuring this pose against their own copy of the ground.
    public sealed partial class ProximityFlight
    {
        // Oil passes freely on the way in until the metering pin narrows the
        // orifice, then the snubber holds the return to a single rebound.
        // Rates are per second and per metre for one ship mass on four legs.
        const float Bump=1.5f, Pin=32, Snub=4, SnubPin=3;
        // Seal drag as a share of the parked load, reached at 1 cm/s.
        const float Stiction=.005f;
        const float ShoeGrip=.8f;
        // Attitude jets, as a share of the torque that would lift two legs.
        const float JetLean=.65f;
        const float StrutStep=1f/240;
        static float JackedStroke => .7f*(LandingGear.UnloadedTravel-LandingSupport.Stop);

        // The struts hold the ship, in contact with the ground or about to.
        internal bool Sprung { get; private set; }
        // Stationary. The deck is the world origin, so it must not creep.
        internal bool Seated { get; private set; }
        // Share of the weight on the struts. The lift jets hold the remainder.
        internal float StrutLoad { get; private set; }
        // The deck has stopped moving, so a ramp can be fitted to the ground.
        internal bool Settled => Sprung ? Seated : Bedded || HullRest || Active || Offshore || Embedded;
        // Loaded shoes lock out the drives. The ship hops, it never taxies.
        internal float DriveShare => Sprung ? Unweighted(StrutLoad) : 1;
        static float Unweighted(float load) => 1-Mathf.Clamp01(2*load);
        const float SetDownDelay=.4f;
        Vector3 sway;
        // Seconds at rest, seconds left alone, and the jets' share given up.
        float seatedMass,calm,idle,relief;
        // Where the load stood when she came to rest: metres to starboard and ahead.
        Vector2 seatedLoad;
        // Depth below the resting height when another solver took over.
        float sag;

        // Measured against the load she settled under, not that of the last frame,
        // so a case pushed slowly over the deck counts as much as one that is dropped.
        bool Reloaded(in ShipMass mass) => Mathf.Abs(mass.Kilograms-seatedMass)>3 ||
            (new Vector2(mass.List,mass.Trim)-seatedLoad).sqrMagnitude>.002f*.002f;

        void Unload()
        {
            Sprung=Seated=false;
            StrutLoad=calm=idle=relief=sag=0;
            sway=Vector3.zero;
        }

        // The other solvers hold the hull at its resting height. Compressed
        // struts leave it lower, and the deck is the world origin, so it has
        // to rise from there without a jump. Returns true if this ends the flight.
        bool Release(Expedition game,bool upright)
        {
            float below=Mathf.Max(0,(float)(hull.Floor(game,elevation,groundNormal)-altitudeMetres));
            var v=Velocity;
            bool down=Active && !lifting && upright && !Offshore && !Tumbling && game.damage.LegsIntact>=3 &&
                v.x*v.x+v.z*v.z<1 && Mathf.Abs(v.y)<=HullDamage.GearLimit;
            Unload();
            if(!down)
            {
                if(Active && !Offshore) sag=below;
                return false;
            }
            ResetTrim();
            Active=false;
            Velocity=Vector3.zero;
            return true;
        }

        // Upward and angular acceleration from all four struts at a trial pose.
        // The arms follow the footprint, while the raked pistons only move the
        // shoes a few centimetres within it.
        float Push(LandingSupport ground,Quaternion pose,Vector3 centre,float height,Vector3 velocity,Vector3 turn,
            float gravity,out Vector3 torque,out float deepest,out int shoes)
        {
            var up=Quaternion.Inverse(pose)*Vector3.up;
            var feet=LandingGear.Feet;
            var gas=LandingSupport.Gas.Charged;
            float limit=(LandingGear.UnloadedTravel-LandingSupport.Stop)*up.y;
            float share=.25f/ground.load, force=0;
            torque=Vector3.zero;
            deepest=0;
            shoes=0;
            for(int i=0;i<4;i++)
            {
                float stroke=ground.pad[i]+feet[0].y+LandingGear.UnloadedTravel*up.y-Vector3.Dot(up,feet[i])-height;
                if(!(stroke>0)) continue;
                deepest=Mathf.Max(deepest,stroke);
                shoes++;
                var arm=pose*(feet[i]-centre);
                float rate=-velocity.y-Vector3.Cross(turn,arm).y;
                float oil=rate>0 ? rate*Mathf.Min(40,Bump+Pin*stroke*rate) : rate*(Snub-SnubPin*rate);
                float lift=share*LandingSupport.Charge(i)*(gravity*(gas.Load(stroke)+Stiction*Mathf.Clamp(rate*100,-1,1))+oil);
                // Bottoming crushes the stop, which gives little of it back.
                if(stroke>limit) lift+=500*(stroke-limit)*(.6f+.4f*Mathf.Clamp(rate*5,-1,1))+15*Mathf.Max(0,rate);
                if(lift<=0) continue;
                force+=lift;
                torque+=Spin(pose,arm,Vector3.up*lift);
            }
            return force;
        }

        // The roll jets form a couple. Keep the lowest point on the ground,
        // with no vertical impulse or free flight between successive bearings.
        bool RollOnGround(Expedition game,Quaternion prior,in ShipMass mass,float dt)
        {
            if(Offshore || !HullRest || groundNormal.y<.88f) return false;
            var inverse=Quaternion.Inverse(prior);
            var normal=inverse*groundNormal;
            float angle=Mathf.Atan2(-normal.x,normal.y);
            float remaining=Mathf.Abs(angle);
            if(remaining<.015f)
            {
                ClearContact();
                hull.Stir();
                return false;
            }
            // Slow down before the first shoe takes weight. Size the couple
            // from the rise of the loaded centre along the next milliradian.
            float side=Mathf.Sign(angle);
            var up=inverse*Vector3.up;
            var next=Quaternion.AngleAxis(-side*.001f*Mathf.Rad2Deg,Vector3.forward)*up;
            float arm=(hull.RollHeight(next)-hull.RollHeight(up))*1000;
            float resistance=Orbit.GravityAt(Position.y)*arm;
            float inertia=game.Hull.Inertia.z;
            float limit=mass.Lift; // Opposed banks, half the lift budget each, 2 m apart.
            float speed=Mathf.Min(remaining*2,Mathf.Lerp(.09f,.26f,Mathf.InverseLerp(.5f,.85f,remaining)));
            float demand=resistance+inertia*Mathf.Clamp((speed-rightRate)/dt,-.45f,.45f);
            float thrust=Mathf.Clamp(demand,-limit,limit);
            rightRate=Mathf.Min(speed,rightRate+dt*(thrust-resistance)/inertia);
            if(rightRate<=0) return false;
            float step=Mathf.Min(remaining,rightRate*dt);
            game.StopTurn(prior*Quaternion.AngleAxis(side*step*Mathf.Rad2Deg,Vector3.forward));
            float floor=hull.Floor(game,elevation,groundNormal);
            var move=Vector3.up*(floor-Position.y);
            var velocity=Vector3.zero;
            if(hull.Resolve(game,prior,ref velocity,ref move,dt,probeOnly:true)>0)
            {
                game.StopTurn(prior);
                return false;
            }
            altitudeMetres=floor;
            Clearance=0;
            RollJet=side*thrust/limit;
            return true;
        }

        // Returns false when the ordinary flight and crash solvers apply: in
        // the air, on fewer than four legs, on the belly, or arriving faster
        // than the struts can take. Shoes that already bear slide to a stop.
        bool Ride(Expedition game,Vector3 input,float limit,float dt,Quaternion prior,in ShipMass mass,Vector3 wind,Vector3 correction)
        {
            if(Seated && !Active) return true;
            var pose=game.Rotation;
            var ground=hull.Struts(!Active);
            var v=Velocity;
            bool upright=Vector3.Dot(pose*Vector3.up,groundNormal)>.82f;
            if(ground==null || Offshore || Tumbling || HullRest || !upright)
                return Sprung && Release(game,upright);
            float height=(float)(altitudeMetres-elevation);
            float gravity=Orbit.GravityAt(Position.y);
            var centre=new Vector3(ground.list,0,LandingSupport.Midships+ground.trim);
            // Read the helm's turn as a rate request. Loaded shoes push back,
            // and the attitude jets can lean the ship but never tip it over.
            (pose*Quaternion.Inverse(prior)).ToAngleAxis(out float angle,out var axis);
            if(angle>180) angle-=360;
            var helm=Mathf.Abs(angle)>1e-4f ? axis*(angle*Mathf.Deg2Rad/dt) : Vector3.zero;
            var spin=Sprung?sway:helm;
            if(!Sprung)
            {
                float reach=Active ? .05f+dt*(Mathf.Max(0,-v.y)+20*helm.magnitude+gravity*dt) : 0;
                Push(ground,pose,centre,height-reach,v,Vector3.zero,gravity,out _,out float near,out _);
                if(near==0) return false;
                // A leg refitted under a leaning wreck starts far below the
                // ground. Jack the hull up before trusting the gas to hold it.
                if((!Active || toppling) && near>JackedStroke) return false;
            }
            int steps=Mathf.CeilToInt(dt/StrutStep);
            float step=dt/steps, carried=0, stroke=liftStroke, touch=ContactSpeed;
            float density=Squall.DensityAt(Position.y);
            bool letDown=idle>SetDownDelay || idle>.1f && input.y<0;
            float jets=Active && limit>0 ? (letDown ? .2f : 1)*(1-Mathf.Exp(-4.8f*step)) : 0;
            var lean=Spin(Quaternion.identity,LandingGear.Feet[1]-centre,Vector3.up*(JetLean*gravity*step));
            bool planted=Sprung, touching=Sprung, arrived=false, belly=false;
            var rotation=prior;
            var move=Vector3.zero;
            Vector3 torque;
            float force=0;
            for(int i=0;i<steps;i++)
            {
                var before=rotation;
                var jet=(helm-spin)*jets;
                if(touching)
                {
                    jet=Quaternion.Inverse(rotation)*jet;
                    jet.x=Mathf.Clamp(jet.x,-Mathf.Abs(lean.x),Mathf.Abs(lean.x));
                    jet.z=Mathf.Clamp(jet.z,-Mathf.Abs(lean.z),Mathf.Abs(lean.z));
                    jet=rotation*jet;
                }
                spin+=jet;
                // Loaded shoes resist being screwed round on the spot.
                spin.y*=1-Mathf.Clamp01(force/gravity);
                float rate=spin.magnitude;
                if(rate>1e-9f) rotation=Quaternion.AngleAxis(rate*Mathf.Rad2Deg*step,spin/rate)*rotation;
                // Turn about the load centre, not the deck datum.
                move+=before*centre-rotation*centre;
                force=Push(ground,rotation,centre,height+move.y,v,spin,gravity,out torque,out float deepest,out _);
                bool contact=deepest>0;
                touching=contact;
                if(contact && !planted)
                {
                    float closing=-Vector3.Dot(v,groundNormal);
                    if(Active && (closing>HullDamage.ShearSpeed ||
                        Vector3.ProjectOnPlane(v,groundNormal).sqrMagnitude>=1)) return false;
                    planted=arrived=true;
                    touch=Mathf.Max(0,closing);
                }
                var acceleration=new Vector3(0,force-gravity,0);
                if(Active)
                {
                    // Once the shoes touch, ease the descent and let the jets
                    // give up exactly the weight that the struts pick up.
                    var command=input;
                    if(contact)
                    {
                        float free=Unweighted(force/gravity);
                        command.x*=free;
                        command.z*=free;
                        if(letDown) command.y=-1;
                        else if(command.y<0) command.y*=.35f;
                    }
                    var thrust=Thrust(rotation,command,limit,game.Holding,v,Vector3.down*gravity,
                        Mathf.Max(0,height),density,step,correction,game.EngineSpool,mass.AccelerationScale*game.BoostGain,mass.DragScale,game.Boosting,mass.Lift);
                    if(lifting)
                    {
                        stroke=Mathf.Min(1,stroke+step*Mathf.Lerp(.45f,1,game.EngineSpool)/.84f);
                        thrust.y*=Mathf.SmoothStep(0,1,stroke);
                    }
                    else if(contact) thrust.y=Mathf.Max(0,thrust.y-force)*(1-relief);
                    acceleration+=thrust+Drag(wind-v,density,rotation,mass.DragScale);
                }
                v+=acceleration*step;
                var slew=spin;
                // Soil works under the shoes as the hull rocks on them.
                spin=(spin+torque*step)*Mathf.Exp(-step*Mathf.Min(1,force/gravity));
                if(contact)
                {
                    // The shoes stay put while the hull rocks above them.
                    var slip=v+Vector3.Cross(slew,rotation*new Vector3(0,LandingGear.Feet[0].y,0));
                    slip.y=0;
                    v-=Vector3.ClampMagnitude(slip,ShoeGrip*force*step);
                }
                move+=v*step;
                carried+=force;
                float floor=hull.Belly(Quaternion.Inverse(rotation)*Vector3.up,elevation);
                if(height+move.y>=floor) continue;
                // A ridge under the keel is rigid. Meet it without a rebound.
                belly=true;
                move.y=floor-height;
                v.y=Mathf.Max(0,v.y);
                spin*=Mathf.Exp(-6*step);
            }
            if(!planted) return false;

            Sprung=true;
            Seated=HullRest=false;
            StrutLoad=carried/(steps*gravity);
            liftStroke=stroke;
            // Past their rating the struts bottom out. The legs still hold
            // up to the shear speed, but the flight computer cuts the drives.
            if(arrived && Active && touch>HullDamage.GearLimit)
            {
                HardLanding=true;
                Impact=Mathf.Max(Impact,Mathf.Clamp01(touch/12));
            }
            if(arrived) Contacts.Add(game,"Ground",rotation*(LandingGear.Feet[0]+LandingGear.Feet[3])*.5f,touch);
            if(arrived && Active) game.Hands.Bump(touch);
            ContactSpeed=touch;
            AngularVelocity=Vector3.zero;
            sway=spin;
            game.Rest(rotation*Quaternion.Inverse(SeaRotation));
            crushDelay=Mathf.Max(0,crushDelay-dt);
            if(Active)
            {
                Impact=Mathf.Max(Impact,hull.Resolve(game,prior,ref v,ref move,dt));
                // A trunk or a rock face beside the hull has stopped it from rocking on.
                if(Quaternion.Angle(game.Rotation,rotation)>.05f) sway=Vector3.zero;
            }
            east+=move.x;
            north+=move.z;
            altitudeMetres+=move.y;
            Velocity=v;
            Clearance=Mathf.Max(0,(float)altitudeMetres-hull.Floor(game,elevation,groundNormal));

            if(Active)
            {
                Push(ground,rotation,centre,(float)(altitudeMetres-elevation),v,sway,gravity,out _,out float deepest,out int shoes);
                if(deepest==0 && v.y>=0)
                {
                    var free=sway;
                    Unload();
                    AngularVelocity=Vector3.ClampMagnitude(free-helm,.24f);
                    return true;
                }
                // A pilot who steers, or holds a hover, keeps part of the weight on
                // the jets. Left alone on any shoe, or with C held, the jets hand
                // the rest over and finish the landing.
                bool descending=!lifting && input.y<=0 && !(game.Holding && limit>0);
                bool steady=helm.sqrMagnitude<.0001f;
                // They let her down at the pace of any descent, however far the ground
                // falls away below the other shoes, and let go where she stands.
                idle=descending && steady && input.x==0 && input.z==0 && shoes>0 && v.sqrMagnitude<4 ? idle+dt : 0;
                relief=letDown && idle>0 && v.sqrMagnitude<.09f ? Mathf.Min(1,relief+2.5f*dt) : Mathf.Max(0,relief-3*dt);
                // Hand over from flight only when the ship stands by itself.
                bool still=v.sqrMagnitude<.01f && sway.sqrMagnitude<.0004f && steady;
                calm=still && descending && (StrutLoad>.85f || belly) ? calm+dt : 0;
                if(calm<.2f) return true;
                ResetTrim();
                Active=false;
                return true;
            }
            if(v.sqrMagnitude>9e-6f || sway.sqrMagnitude>3.6e-7f) return true;
            // Weigh the gas alone. Drag in the seals also balances a slow creep.
            force=Push(ground,rotation,centre,(float)(altitudeMetres-elevation),Vector3.zero,Vector3.zero,
                gravity,out torque,out _,out _);
            // A looser balance of the moments would swallow a load moved across the deck.
            if(Mathf.Abs(force-gravity)<.001f*gravity && torque.sqrMagnitude<6e-8f*gravity*gravity)
            {
                Seated=true;
                seatedMass=mass.Kilograms;
                seatedLoad=new(mass.List,mass.Trim);
                Velocity=sway=Vector3.zero;
                game.StopTurn(rotation*Quaternion.Inverse(SeaRotation));
            }
            return true;
        }
    }

    public sealed partial class Expedition
    {
        // The struts turned the hull. Leave the helm's own rates alone.
        internal void Rest(Quaternion pose) => Orient(pose);
    }
}
