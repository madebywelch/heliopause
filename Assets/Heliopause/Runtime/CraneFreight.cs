using UnityEngine;

namespace Heliopause
{
    // The one with the control of a crane in his hand. What he looks through is
    // what he moves: through her lens the keys drive her and his feet stand, with
    // his own eyes he walks and she stands. V goes from one to the other.
    public sealed partial class Expedition
    {
        // Metres beside a case or a bed at which the hook still finds it.
        internal const float CraneReach=.40f;
        // Seconds in which the hand takes the control and puts it back.
        const float CraneHand=.38f;
        // How far the hook is down while she carries, in metres.
        const float CraneCarry=.2f;
        // The control is in this player's hand.
        internal bool Craning { get; private set; }
        // He looks through her lens, and the keys are hers.
        internal bool CraneDriving => Craning && !Settings.craneEyes && craneTaken>=CraneHand;
        // Her picture fills the view.
        internal bool CraneSeen => craneSight?.Share>=1;
        // Out of its holder: in the hand, or on its way back from it.
        internal bool CraneInHand => Craning || craneAway>0;
        CraneSight craneSight;
        CraneRemote craneRemote;
        CraneMarks craneMarks;
        Vector3 craneGo;
        float craneAsked, craneTaken, craneAway, craneTo=-1;
        // The key has done its work and has to be let go of first.
        bool craneSpent;
        int craneFrame;
        // A saved flight ended with the control in his hand.
        internal bool CraneKept;

        internal int CraneShip => Crew?.Visiting==true ? Crew.Me.Aboard : FreightPeer;
        bool CranePowered => Crew?.Visiting==true ? Crew.Pilot(Crew.Me.Aboard)?.Frame.Power>0 : Power.Live;
        CrewPilot CraneMate => Crew?.Active==true && Crew.Get<CrewCrane>()?.Driver(CraneShip) is int mate and >=0 ? Crew.Pilot(mate) : null;
        bool InHold => !Outside && (Cargo.Controller is HeronCrane
            ? !Crew.Active && !Crew.Connecting && ObservedHull.Air.At(transform.position)==ShipAir.Room.Cabin
            : ObservedHull.Air.At(transform.position)==ShipAir.Room.Cargo);
        bool CraneHands => Freight?.CarriedBy(FreightPeer)==null && Cells.Held==null && Home.Carried==null;

        bool AimCrane(Ray ray)
        {
            if(Craning || Outside || Cargo.Controller is not { } crane || !InHold) return false;
            var to=crane.Control-ray.origin;
            float along=Vector3.Dot(to,ray.direction);
            if(along<.12f || to.sqrMagnitude>1.9f*1.9f || (to-ray.direction*along).sqrMagnitude>.13f*.13f ||
                Physics.Raycast(ray.origin,to.normalized,out var hit,to.magnitude-.16f,Physics.DefaultRaycastLayers,QueryTriggerInteraction.Ignore) &&
                hit.collider.transform!=transform) return false;
            focus=Use.Crane;
            Prompt=CraneMate is CrewPilot mate ? mate.Name+" has the crane" : CraneHands ? "E   Take the crane control" : "Free your hands for the crane control";
            return true;
        }

        // With the control in hand and nothing else to use in front of him.
        void OfferCrane()
        {
            if(!Craning || CraneDriving || Seat!=Station.Walking) return;
            string mine="V   Drive the crane";
            if(focus==Use.None && Target==null) { focus=Use.Crane; mine+="     E   Put the control back"; }
            Prompt=Prompt.Length>0 ? Prompt+"     "+mine : mine;
        }

        void TakeCrane()
        {
            // A click in passing does not give it away.
            if(Craning) { if(Hands.Down(Act.Use)) LeaveCrane(); return; }
            if(CraneMate!=null || !CraneHands) { Refused(); return; }
            Craning=true;
            (craneTaken,craneAway,craneAsked,craneTo)=(0,0,0,-1);
            craneSpent=true;
            Pack.Stow();
            SwitchSound(true);
        }

        void LeaveCrane()
        {
            if(!Craning) return;
            Craning=false;
            craneAway=CraneHand;
            craneGo=default;
            SwitchSound(false);
        }

        // One frame with the control in hand. True while the keys drive the crane.
        bool DriveCrane(Hands k,float dt,bool listening)
        {
            var control=Cargo.Controller;
            if(CraneKept && control!=null)
            {
                // As it was, and not taken once more.
                CraneKept=false;
                if(InHold && CraneHands && Seat==Station.Walking) (Craning,craneTaken)=(true,CraneHand);
            }
            craneAway=Mathf.Max(0,craneAway-dt);
            if(!Craning) return false;
            craneTaken+=dt;
            if(control==null || Seat!=Station.Walking || Exterior || ChangingSeat || Walk.Floating || Fall.Loose || !InHold || !CraneHands ||
                CraneMate is CrewPilot mate && mate.Peer<FreightPeer)
            {
                LeaveCrane();
                return false;
            }
            if(listening && k.Down(Act.View))
            {
                Settings.craneEyes=!Settings.craneEyes;
                Settings.Save();
                craneSpent=true;
                SwitchSound(!Settings.craneEyes);
            }
            if(control is HeronCrane frame)
            {
                craneMarks=new CraneMarks { Powered=CranePowered, Ground=Cargo.Ground(frame.Hook) };
                if(!AtControl(dt)) return false;
                craneGo=listening ? k.Haul : default;
                Prompt=frame.Drive(k,listening ? dt : 0);
                if(listening && k.Down(Act.Use)) LeaveCrane();
                return true;
            }
            var crane=Cargo.Crane;
            var held=Freight?.Hoisted;
            bool powered=CranePowered;
            craneAsked=Mathf.Max(0,craneAsked-dt);
            var hung=crane.Carried;
            bool loaded=held!=null || hung!=null;
            craneMarks=new CraneMarks { Loaded=loaded, Powered=powered, Vehicle=hung, Ground=Cargo.Ground(crane.Hook) };
            Shipment under=null;
            ShipCargo.LiftSearch? lift=null;
            Pose place=default;
            if(held!=null)
            {
                craneMarks.Fits=Cargo.Landing(held,crane.Case(),out place);
                craneMarks.Target=place;
                craneMarks.Ground=place.position.y-ShipCargo.Feet;
            }
            else if(hung!=null)
            {
                place=Cargo.Rest;
                (craneMarks.Fits,craneMarks.Target,craneMarks.Ground)=(Cargo.Rests,place,place.position.y);
            }
            else if((under=Cargo.Under(crane.Hook,out place))!=null) craneMarks.Target=place;
            else if((lift=Cargo.Lift(crane.Hook,false,out place))!=null) (craneMarks.Target,craneMarks.Vehicle)=(place,lift.Value.Spec);
            if(!AtControl(dt)) return false;
            // How far the hook or the load is over what it would touch next.
            float gap=loaded ? crane.Case().position.y-place.position.y : crane.Hook.y-(lift!=null ? 0 : FreightCase.Hang)-place.position.y;
            var near=loaded ? null : Cargo.Below(crane.Hook);
            bool found=under!=null || lift!=null, reached=near!=null || lift!=null && Cargo.Lift(crane.Hook,true,out _)?.Serial==lift.Value.Serial;
            bool ready=listening && powered && craneAsked==0, press=ready && k.Down(Act.Grab), hold=ready && k.Held(Act.Grab);
            if(listening && !k.Held(Act.Grab)) craneSpent=false;
            var go=Vector3.zero;
            if(listening && powered)
            {
                // The bow is up in the picture, so the keys are the axes of the ship.
                var haul=k.Haul;
                go=new Vector3(haul.x,haul.y,haul.z);
                if(Mathf.Abs(go.x)<.3f*Mathf.Abs(go.z)) go.x=0;
                else if(Mathf.Abs(go.z)<.3f*Mathf.Abs(go.x)) go.z=0;
                // Slower where she is about to take hold or to set down.
                float calm=loaded ? gap<.35f ? .5f : 1 : found ? .6f : 1;
                (go.x,go.z)=(go.x*calm,go.z*calm);
                if(haul.y!=0) craneTo=-1;
            }
            craneGo=Vector3.MoveTowards(craneGo,go,6*dt);
            var push=craneGo;
            // With the stick let go of she centres herself over what lies below.
            float off=0;
            if(go.x==0 && go.z==0 && powered && hung==null && Cargo.Centre(held!=null,out var middle,out float turn))
            {
                var to=middle-(held!=null ? crane.Case().position : crane.Hook);
                off=new Vector2(to.x,to.z).magnitude;
                push.x=Mathf.Clamp(to.x*3,-.3f,.3f);
                push.z=Mathf.Clamp(to.z*2,-.2f,.2f);
                if(held!=null) crane.Facing=turn;
            }
            bool work=(press || hold) && !craneSpent;
            string does=null;
            if(loaded)
            {
                does=craneMarks.Fits ? gap<.06f ? "F  LET GO" : "F  SET DOWN" : "NO ROOM";
                if(work && !craneMarks.Fits) { craneSpent=true; Refused(); }
                else if(work && hung!=null && gap<.06f) Grabbed(Cargo.Hoist(Cargo.HangingSerial,false),false,0); // Clear of the driver's head.
                else if(work && held!=null && (gap<.06f || Cargo.BedAt(crane.Case().position,out _))) Grab(held,null);
                else if(work) push.y=-Mathf.Clamp(gap*2.4f,.16f,1);
            }
            else if(found)
            {
                does="F  GRAB";
                if(work && reached && off<.09f)
                {
                    if(near!=null) Grab(null,near);
                    else
                    {
                        int serial=lift.Value.Serial;
                        // The folded array needs the last centimetres above the bridge plate.
                        Grabbed(Cargo.Hoist(serial,true),true,serial==ShipCargo.ArraySerial ? 0 : CraneCarry);
                    }
                }
                // The last of the way only when she hangs over the grip.
                else if(work) push.y=off<.12f || gap>.55f ? -Mathf.Clamp(gap*2.2f+.12f,.16f,1) : 0;
            }
            else if(work) { craneSpent=true; Refused(); }
            // What has just been hooked or let go of is left behind by itself.
            if(craneTo>=0 && !work)
            {
                if(crane.Pose.Drop<=craneTo+.01f) craneTo=-1;
                else if(craneAsked==0) push.y=Mathf.Clamp((crane.Pose.Drop-craneTo)*3,.15f,.8f);
            }
            craneMarks.Does=powered ? does : "NO POWER";
            crane.Push=push;
            Prompt=(!powered ? "No power" : does==null ? "Move over a load" : loaded ? craneMarks.Fits ? "Hold F   Set down" : hung!=null && Cargo.Crowded ? "Somebody stands too close" : "No room here" : "Hold F   Grab "+(under!=null ? under.Contents : lift.Value.Spec.Name))+
                "     W A S D   Move     Space   Up     Ctrl   Down     V   Walk     E   Put back";
            if(listening && k.Down(Act.Use)) LeaveCrane();
            return true;
        }

        bool AtControl(float dt)
        {
            if(!CraneDriving) { craneGo=default; craneTo=-1; craneSpent=true; return false; }

            focus=Use.None;
            Target=null;
            Feet.Face(ref yaw,ref pitch);
            Feet.Walk(Vector3.zero,false,false,Feet.Crouched,dt,false);
            eyes.transform.localRotation=Feet.Gaze(pitch);
            Walk.Depart(false);
            Fall.Depart();
            return true;
        }

        void Grab(Shipment held,Shipment near)
        {
            Grabbed(held!=null ? Cargo.SetDown(held,Cargo.Crane.Case()) : Cargo.Take(near),near!=null);
        }

        void Grabbed(bool done,bool took,float up=CraneCarry)
        {
            craneSpent=true;
            // Another machine decides for a guest. She waits for its word.
            if(done && Crew.Visiting) craneAsked=.35f;
            if(!done) { Refused(); return; }
            // High enough to pass over whatever stands about.
            craneTo=Mathf.Min(up,Cargo.Crane.Pose.Drop);
            if(sounds) sounds.Cargo(took);
        }

        // --- What he sees of it ---

        // The hand with the control, from HeldTools.
        internal void HoldCrane(Transform mount,ToolGrip hand,float dt)
        {
            if(SystemInfo.graphicsDeviceType==UnityEngine.Rendering.GraphicsDeviceType.Null) return;
            if(Cargo.Controller is not { } crane) return;
            craneFrame=Time.frameCount;
            craneSight??=new CraneSight(this);
            craneRemote??=new CraneRemote(this,mount,craneSight);
            craneRemote.Show(true);
            var at=crane.Holder;
            var holder=new Pose(crane.Deck.TransformPoint(at.position),crane.Deck.rotation*at.rotation);
            craneRemote.Pose(Tools,mount,hand,Craning,holder,CraneDriving ? craneGo : default,dt);
        }

        // Last of all, when the hand and the crane are where they belong.
        void SeeCrane(float dt)
        {
            var crane=Cargo.Controller;
            bool mine=Craning && crane!=null, his=!mine && crane!=null && CraneMate!=null;
            if(crane!=null) crane.Empty=CraneInHand || his;
            if((mine || his) && craneSight==null && SystemInfo.graphicsDeviceType!=UnityEngine.Rendering.GraphicsDeviceType.Null) craneSight=new CraneSight(this);
            craneSight?.Light(crane,(mine || his) && CranePowered);
            bool shown=mine || crane!=null && craneAway>0 && craneSight?.Share>0;
            if(craneFrame!=Time.frameCount) craneRemote?.Show(false);
            if(!shown || craneRemote==null || craneSight==null) { craneSight?.Close(); return; }
            // Over the open floor too he sees where the load would stand.
            if(mine && craneMarks.Loaded && craneMarks.Vehicle==null && craneMarks.Target is Pose place) Likeness(place,craneMarks.Fits);
            craneSight.Tick(crane,CraneDriving,craneRemote.Glass,CraneRemote.Extent,craneMarks,crane.Moving,dt);
        }

        void ForgetCrane()
        {
            craneSight?.Dispose();
            craneRemote?.Release();
            (craneSight,craneRemote)=(null,null);
        }
    }
}
