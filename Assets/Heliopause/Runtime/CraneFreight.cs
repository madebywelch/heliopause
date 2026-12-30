using UnityEngine;
using static UnityEngine.Mathf;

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
            ? !Crew.Connecting && ObservedHull.Air.At(transform.position)==ShipAir.Room.Cabin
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
            if(control is HeronCrane frame) return DriveFrame(frame,k,dt,listening);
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

        const float FrameGrip=.055f, FrameLevel=.985f;
        readonly Collider[] frameBlocks=new Collider[16];

        internal static bool FrameRated(float kg,float frame,float aboard,float ship) =>
            float.IsFinite(kg) && float.IsFinite(frame) && float.IsFinite(aboard) && float.IsFinite(ship) &&
            kg>0 && kg<=frame && aboard>=0 && aboard+kg<=ship;

        internal string FrameBlocked()
        {
            if(Crew is { Connecting:true }) return "Joining crew";
            if(Crew?.Visiting==true)
            {
                var ship=Crew.Pilot(CraneShip);
                if(ship==null || ship.Aboard!=ship.Peer || ship.Away || ship.Frame.Lost) return "Captain away";
                if(!CranePowered) return "No power";
                if(ship.Frame.Engine) return "Stop the engines";
                if(!FreightLanded || !ship.Frame.Gear || !ship.Frame.Landed ||
                    (ship.Frame.Rotation*Vector3.up).y<FrameLevel || Crew.Get<CrewDamage>()?.For(ship.Peer)?.LostGear>0)
                    return "Settle on level ground";
                return null;
            }
            if(Crew?.Active==true && Cargo.House.State!=0) return "Greenhouse requires solo play";
            if(!Power.Live) return "No power";
            if(EngineOn) return "Stop the engines";
            if(!FreightLanded || !Local.Settled || Jacking || !GearDown || damage.LegsIntact!=Hull.Legs.Length ||
                (Rotation*Vector3.up).y<FrameLevel) return "Settle on level ground";
            return null;
        }

        bool FrameFloor(Pose from,out Perch ground,out Pose at)
        {
            ground=default;
            at=from;
            if(!Physics.Raycast(from.position+Vector3.up*.03f,Vector3.down,out var hit,4,Physics.DefaultRaycastLayers,
                QueryTriggerInteraction.Ignore) || !GroundBed.Terrain(hit.collider) || hit.normal.y<FrameLevel) return false;
            var up=hit.normal;
            at=new(hit.point+up*LeftCases.Stoop,Quaternion.FromToRotation(Vector3.up,up)*from.rotation);
            ground=Perch.Capture(this,at.position,at.rotation);
            if(!ground.Valid || ground.Sunk || ground.Level-LeftCases.Stoop<=OceanWorld.Waterline(ground.East,ground.North)+.05f &&
                Waters.Depth(hit.point)>.05f) return false;
            for(int i=0;i<4;i++)
            {
                var p=hit.point+at.rotation*new Vector3((i&1)==0?-.17f:.17f,.08f,(i&2)==0?-.09f:.09f);
                if(!Physics.Raycast(p,-up,out var foot,.11f,Physics.DefaultRaycastLayers,QueryTriggerInteraction.Ignore) ||
                    !GroundBed.Terrain(foot.collider) || Abs(foot.distance-.08f)>.025f) return false;
            }
            int count=Physics.OverlapBoxNonAlloc(at.position+up*.035f,FreightCase.Size*.5f,frameBlocks,
                at.rotation,Physics.DefaultRaycastLayers,QueryTriggerInteraction.Ignore);
            if(count!=0) return false;
            // Cases left on land have no colliders.
            float apart=FreightCase.Size.x*FreightCase.Size.x+FreightCase.Size.z*FreightCase.Size.z;
            for(int i=0;i<(Freight?.Capacity??0);i++)
                if(Freight[i] is { OnGround:true } job && job.Spot.Locate(this,out var other) &&
                    (at.position-other.position).sqrMagnitude<apart) return false;
            return true;
        }

        internal Shipment Beneath(HeronCrane frame,out Pose at)
        {
            at=default;
            var hook=frame.Case().position;
            float best=CraneReach*CraneReach;
            Shipment found=null;
            for(int i=0;i<(Freight?.Capacity??0);i++)
            {
                var job=Freight[i];
                if(job is not { Stage:FreightStage.Ground } || !job.Own || job.Spot.Sunk ||
                    !job.Spot.Locate(this,out var here) || (here.rotation*Vector3.up).y<FrameLevel || !frame.InReach(here.position)) continue;
                var delta=here.position-hook;
                float off=delta.x*delta.x+delta.z*delta.z;
                if(off>=best || delta.y>FrameGrip || delta.y< -3) continue;
                (found,at,best)=(job,here,off);
            }
            return found;
        }

        // Recheck contact when the ledger changes. Never trust a supplied pose.
        internal bool ChangeFrame(Shipment job,bool take,int peer)
        {
            var frame=Cargo.Controller as HeronCrane;
            if(Cargo.House.State!=0 || job==null || frame==null || FrameBlocked()!=null) return false;
            if(peer==FreightPeer ? !CraneDriving : Craning || CraneMate?.Peer!=peer) return false;
            var grip=frame.Case();
            if(take)
            {
                if(Manifest.Hoisted!=null || Beneath(frame,out var at)!=job ||
                    Vector3.Distance(grip.position,at.position)>FrameGrip ||
                    grip.position.y<at.position.y || Abs(frame.ToCase(at.rotation))>.5f ||
                    !FrameRated(job.Kilograms,frame.RatedKg,Mass.LoadKg,Hull.LoadKg) ||
                    frame.Contact!=null || !frame.Attach(true)) return false;
                Map.Collected(job.Spot,job.Contents);
                (job.Rest,job.Turn)=(grip.position,grip.rotation);
                job.Stage=FreightStage.Hoisted;
            }
            else
            {
                if(Manifest.Hoisted!=job || !FrameFloor(grip,out var ground,out var at) ||
                    Vector3.Distance(grip.position,at.position)>FrameGrip || !frame.Attach(false)) return false;
                job.Stage=FreightStage.Ground;
                job.Spot=ground;
            }
            job.Carrier=-1;
            return true;
        }

        bool DriveFrame(HeronCrane frame,Hands k,float dt,bool listening)
        {
            var held=Freight?.Hoisted;
            frame.RoofApproach=false;
            if(held==null && Crew?.Active!=true)
            {
                bool foundRoof=RoofTarget(frame,out var site,out var room,out var pose);
                frame.RoofApproach=foundRoof;
                if(foundRoof || Cargo.House.State!=0) return DriveRoof(frame,k,dt,listening,site,room,pose);
            }
            var grip=frame.Case();
            string blocked=FrameBlocked();
            bool loaded=held!=null;
            Pose place;
            bool fits;
            Shipment under=null;
            if(loaded) fits=FrameFloor(grip,out _,out place);
            else
            {
                under=Beneath(frame,out place);
                fits=under!=null && FrameRated(under.Kilograms,frame.RatedKg,Mass.LoadKg,Hull.LoadKg);
            }
            var to=place.position-grip.position;
            bool aligned=loaded || new Vector2(to.x,to.z).magnitude<.005f;
            string contact=!loaded && fits && aligned && Abs(to.y)<FrameGrip ? frame.Contact : null;
            float angle=under==null ? 0 : frame.ToCase(place.rotation);
            bool found=loaded ? fits : under!=null;
            craneMarks=new CraneMarks
            {
                Loaded=loaded,Powered=CranePowered,Fits=fits,
                Ground=found ? place.position.y-LeftCases.Stoop : Cargo.Ground(frame.Hook),
                Target=found ? place : null
            };
            if(!AtControl(dt)) { return false; }
            if(listening && k.Down(Act.Use)) { LeaveCrane(); return true; }
            // Taking weight compresses the struts. Pause while they settle but
            // keep the same stroke for as long as the pilot holds the trigger.
            bool pressed=listening && k.Held(Act.Grab);
            bool ready=listening && k.Context==Ctx.Crane && !Paused && !Lost && blocked==null, grasp=ready && pressed;
            if(!pressed || !CranePowered)
            {
                craneTo=-1;
                if(listening && !pressed) craneSpent=false;
            }
            var go=ready ? k.Haul : Vector3.zero;
            float turn=ready ? (k.Held(Act.CaretRight)||k.Held(Act.TurnRight)?1:0)
                -(k.Held(Act.CaretLeft)||k.Held(Act.TurnLeft)?1:0) : 0;
            string action=loaded ? fits?"Hold F   Set down":"No room below" :
                under==null?"Move over a case":fits?"Hold F   Grab":"Load too heavy";
            bool lifting=grasp && craneSpent && loaded && craneTo==0;
            if(lifting)
            {
                go=Vector3.up;
                turn=0;
            }
            if(grasp && !craneSpent)
            {
                go=Vector3.zero;
                turn=0;
                if(!fits || contact!=null) { craneSpent=true; Refused(); }
                else if(!aligned) go=Vector3.ClampMagnitude(new Vector3(to.x,0,to.z)*22,1);
                else if(Abs(angle)>.5f)
                {
                    // Clear the jaws before turning. Never turn a case in place
                    // to match a misaligned frame as it is picked up.
                    if(frame.Pose.Drop<=1) go.y=-1;
                    else turn=Sign(angle);
                }
                else if(!loaded && to.y>0) go.y=.25f;
                else if(-to.y>(loaded ? FrameGrip*.7f : .006f)) go.y=-Min(1,-to.y*30);
                else if(Crew?.Visiting!=true || Crew.Get<CrewCrane>()?.AtStop(CraneShip,frame.Pose)==true)
                {
                    craneSpent=true;
                    int slot=(held??under).Slot;
                    var change=loaded?FreightAction.SetDown:FreightAction.Hook;
                    if(Crew?.Visiting==true ? Crew.RequestFreight(slot,change) : Manifest.Act(this,slot,change,FreightPeer))
                    {
                        if(sounds) sounds.Cargo(!loaded);
                        if(!loaded) craneTo=0;
                    }
                    else Refused();
                }
            }
            craneGo=go;
            frame.Drive(go,turn,dt);
            craneMarks.Does=blocked??contact??frame.Refusal??(lifting?"LIFTING":loaded ? fits?"F  SET DOWN":"NO ROOM" :
                under==null?null:!fits?"OVER LIMIT":grasp && Abs(angle)>.5f?"ALIGNING":"F  GRAB");
            string turnKeys=k.OnPad ? "D-pad" : "Left/right arrows";
            Prompt=(blocked??contact??frame.Refusal??(lifting?"Release to stop":action))+
                "     W A S D   Move     "+turnKeys+"   Turn     Ctrl   Lower     Space   Stow     V   Walk     E   Put back";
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
            if(mine && craneMarks.Loaded && !craneMarks.Roof && craneMarks.Vehicle==null && craneMarks.Target is Pose place) Likeness(place,craneMarks.Fits);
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
