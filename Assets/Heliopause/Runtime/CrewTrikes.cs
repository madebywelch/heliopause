using System.Collections.Generic;
using System.IO;
using Unity.Mathematics;
using UnityEngine;

namespace Heliopause
{
    // Every vehicle in the session, named by its owner and a serial in that
    // owner's fleet. The trike is serial zero of the one channel. Only
    // the owner samples the wheels and charges the air supply. The crew
    // manifest remains authoritative for the case.
    internal sealed class CrewTrikes : CrewReplica
    {
        // Little-endian header flags plus deck pose, steering and remaining
        // bottle seconds. The wearer line needs a moving swivel endpoint.
        // A service hose uses the fixed sockets already built on each deck.
        internal struct Pose
        {
            const int Bytes=47, Afield=9, Rolling=0x80, Soaked=0x30, Airborne=0x08, Hooked=0x04, Strapped=0x02;
            internal const int Standing=0x40;
            internal VehicleKind Kind;
            internal ushort Serial;
            internal bool Lashed; // Straps hold it to the floor of the hold.
            internal bool Loose; // Rolling over or lying where it fell.
            internal bool Flying; // No wheel on the ground. The speed is that of the treads.
            internal bool Hung; // On the crane of its owner's ship.
            // The owner's ship has gone without it. It has a place on a planet
            // instead of a position on that ship's deck.
            internal bool Left;
            internal Perch Spot;
            internal Vector3 Position, Coupling, NavTarget;
            internal Quaternion Rotation;
            internal float Steer, Air, Charge, Speed, Throttle, Slack;
            internal bool Docked, Riding, Loaded, Connected, Powered, Headlamp, Servicing;
            // How far the water has got. Its level each observer works out.
            internal TrikeFlood.Stage Flood;
            internal TrikeDash.Scan Scope;
            // When it came, on this machine's clock.
            internal double Heard;
            // How the frame really went between the last two poses. It swings out
            // in a turn and slides, and the wheels know nothing of either.
            internal Vector3 Way;
            // Send only the page being viewed. A nearby pilot may have a
            // different ramp angle and set of detected wildlife.
            readonly int Size => Bytes+(Left?Afield:0)+(Connected?16:0)+(Scope.Active?8:Riding?12:0);

            internal static Pose Capture(Vehicle bike)
            {
                var line=bike.Tether;
                bool attached=!bike.Docked && line.Connected;
                bool nav=bike.Riding && !bike.Scope.Active;
                return new Pose
                {
                    Position=bike.Left!=null?default:bike.Root.position, Rotation=bike.Left?.Pose??bike.Root.rotation,
                    Kind=bike.Spec.Kind, Serial=bike.Serial, Loose=bike.Loose, Flying=bike.InAir, Lashed=bike.Lashed, Hung=bike.Hung, Left=bike.Left!=null, Spot=bike.Left??default,
                    Steer=Coarse(bike.Steer), Air=bike.Air, Docked=bike.Docked, Riding=bike.Riding,
                    Loaded=bike.Riding && bike.Loaded, Connected=attached, Slack=attached?line.Slack:0,
                    Powered=bike.Powered, Headlamp=bike.Headlamp, Flood=bike.Flooded, Charge=bike.ChargeKWh,
                    Speed=bike.Riding?bike.Spin:0, Throttle=Mathf.Round(bike.Throttle*100)/100, Servicing=bike.Servicing,
                    Scope=bike.Riding && bike.Scope.Active ? bike.Scope : default,
                    NavTarget=nav?bike.NavTarget:default,
                    Coupling=attached?line.Coupling:default
                };
            }

            // In the deck axes of the ship that it is seen or reached from. Of one
            // that has not been left behind that is its owner's.
            internal readonly bool In(in CrewFrame ship,out UnityEngine.Pose pose)
            {
                pose=new UnityEngine.Pose(Position,Rotation);
                return !Left || Spot.Locate(ship,out pose);
            }

            // A five hundredth of a degree is finer than any eye follows.
            static float Coarse(float degrees) => Mathf.Round(degrees*512)/512;

            internal readonly bool Changed(in Pose previous) =>
                Kind!=previous.Kind || Serial!=previous.Serial || Loose!=previous.Loose || Flying!=previous.Flying || Lashed!=previous.Lashed || Hung!=previous.Hung || Left!=previous.Left ||
                (Left ? !Spot.Same(previous.Spot) : Position!=previous.Position || Rotation!=previous.Rotation) ||
                Docked!=previous.Docked || Riding!=previous.Riding || Loaded!=previous.Loaded ||
                Connected!=previous.Connected || Slack!=previous.Slack || Servicing!=previous.Servicing ||
                Flood!=previous.Flood ||
                NavTarget!=previous.NavTarget ||
                Scope.Active!=previous.Scope.Active || Scope.Active &&
                    (Scope.Count!=previous.Scope.Count || Scope.Bearing!=previous.Scope.Bearing ||
                    Scope.Range!=previous.Scope.Range || Scope.Kind!=previous.Scope.Kind ||
                    Scope.Sweep!=previous.Scope.Sweep) ||
                Powered!=previous.Powered || Headlamp!=previous.Headlamp || Level(previous) ||
                Speed!=previous.Speed || Throttle!=previous.Throttle ||
                Steer!=previous.Steer || Coupling!=previous.Coupling;

            // One that nobody rides fills its cells and its bottle for minutes.
            // A hundredth of either is news enough.
            readonly bool Level(in Pose previous) => Riding || Connected ? Charge!=previous.Charge || Air!=previous.Air :
                Mathf.Abs(Charge-previous.Charge)>CargoTrike.BatteryKWh*.01f || Mathf.Abs(Air-previous.Air)>TrikeTether.Capacity*.01f;

            internal readonly bool Valid(VehicleHold hold=null)
            {
                hold??=VehicleHold.Hauler;
                if(Kind>VehicleKind.Drover || (Serial==0)!=(Kind==VehicleKind.Trike)) return false;
                if(Loose && (Docked || Connected || Speed!=0 || Throttle!=0)) return false;
                if(Flying && (Loose || Docked)) return false;
                if(Lashed && !Docked) return false;
                if(Hung && (Docked || Riding || Servicing || Connected || Loose || Flying || Left)) return false;
                if(Left && (Docked || Riding || Servicing || Connected || !Spot.Valid)) return false;
                if(!(Position.sqrMagnitude<=100000f*100000f &&
                    Quaternion.Dot(Rotation,Rotation) is >=.995f and <=1.005f &&
                    Mathf.Abs(Steer)<=VehicleSpec.Of(Kind).Drive.Bar+.01f && Air is >=0 and <=TrikeTether.Capacity)) return false;
                if(!(Charge is >=0 and <=CargoTrike.BatteryKWh && Mathf.Abs(Speed)<=80 &&
                    Mathf.Abs(Throttle)<=1 && Slack is >=0 and <=1)) return false;
                if(!Riding && (Loaded || Powered || Speed!=0 || Throttle!=0)) return false;
                if(Powered && Flood>=TrikeFlood.Stage.Tripped) return false;
                if(Docked && (Riding || Connected || !hold.Holds(VehicleSpec.Of(Kind),Position,Rotation))) return false;
                if(Servicing && (!Docked || !hold.Serves(VehicleSpec.Of(Kind),Position,Rotation))) return false;
                // The pose does not say which world it is on. No course is longer
                // than half way round the widest.
                double maxTarget=System.Math.PI*OceanWorld.Widest;
                if(Riding && !Scope.Active && !(NavTarget.sqrMagnitude<=maxTarget*maxTarget)) return false;
                if(Scope.Active && (!Riding || Scope.Sweep>=360 || Scope.Bearing>=360 ||
                    Scope.Range>LifeDetector.IdentificationRange*10 || Scope.Kind>3 ||
                    (Scope.Kind==0)!=(Scope.Count==0))) return false;
                return !Connected || Air>0 && Coupling.magnitude is >=.0005f and <=TrikeTether.Reach+.01f;
            }

            internal readonly byte[] Write()
            {
                using var bytes=new MemoryStream(Size);
                using var w=new BinaryWriter(bytes);
                w.Write((byte)((Docked?1:0)|(Riding?2:0)|(Loaded?4:0)|(Connected?8:0)|
                    (Powered?16:0)|(Headlamp?32:0)|(Servicing?64:0)|(Scope.Active?128:0)));
                w.Write((byte)((int)Kind|((int)Flood<<4)|(Loose?Rolling:0)|(Left?Standing:0)|(Flying?Airborne:0)|(Hung?Hooked:0)|(Lashed?Strapped:0)));
                w.Write(Serial);
                if(Left) { w.Write((byte)Spot.World); w.Write(Spot.East); w.Write(Spot.North); w.Write(Spot.Level); }
                else { w.Write(Position.x); w.Write(Position.y); w.Write(Position.z); }
                var turn=Left?Spot.Pose:Rotation;
                w.Write(turn.x); w.Write(turn.y); w.Write(turn.z); w.Write(turn.w);
                w.Write((short)Mathf.RoundToInt(Mathf.Clamp(Steer,-63,63)*512)); w.Write(Air); w.Write(Charge); w.Write(Speed);
                w.Write((sbyte)Mathf.RoundToInt(Mathf.Clamp(Throttle,-1.2f,1.2f)*100));
                if(Connected) { w.Write(Coupling.x); w.Write(Coupling.y); w.Write(Coupling.z); w.Write(Slack); }
                if(Scope.Active)
                {
                    w.Write(Scope.Count); w.Write(Scope.Kind); w.Write(Scope.Bearing);
                    w.Write(Scope.Range); w.Write(Scope.Sweep);
                }
                else if(Riding)
                {
                    w.Write(NavTarget.x); w.Write(NavTarget.y); w.Write(NavTarget.z);
                }
                return bytes.ToArray();
            }

            internal static bool Read(BinaryReader r,out Pose pose,VehicleHold hold=null)
            {
                pose=default;
                long size=r.BaseStream.Length-r.BaseStream.Position;
                if(size<Bytes) return false;
                int flags=r.ReadByte();
                pose.Docked=(flags&1)!=0;
                pose.Riding=(flags&2)!=0;
                pose.Loaded=(flags&4)!=0;
                pose.Connected=(flags&8)!=0;
                pose.Powered=(flags&16)!=0;
                pose.Headlamp=(flags&32)!=0;
                pose.Servicing=(flags&64)!=0;
                pose.Scope.Active=(flags&128)!=0;
                int kind=r.ReadByte();
                pose.Kind=(VehicleKind)(kind&~(Rolling|Standing|Soaked|Airborne|Hooked|Strapped));
                pose.Flood=(TrikeFlood.Stage)((kind&Soaked)>>4);
                pose.Loose=(kind&Rolling)!=0;
                pose.Left=(kind&Standing)!=0;
                pose.Flying=(kind&Airborne)!=0;
                pose.Hung=(kind&Hooked)!=0;
                pose.Lashed=(kind&Strapped)!=0;
                if(size!=pose.Size) return false;
                pose.Serial=r.ReadUInt16();
                if(pose.Left) pose.Spot=new Perch { World=r.ReadByte(),East=r.ReadDouble(),North=r.ReadDouble(),Level=r.ReadSingle() };
                else pose.Position=new(r.ReadSingle(),r.ReadSingle(),r.ReadSingle());
                pose.Rotation=new(r.ReadSingle(),r.ReadSingle(),r.ReadSingle(),r.ReadSingle());
                pose.Spot.Pose=pose.Rotation;
                pose.Steer=r.ReadInt16()/512f;
                pose.Air=r.ReadSingle();
                pose.Charge=r.ReadSingle();
                pose.Speed=r.ReadSingle();
                pose.Throttle=r.ReadSByte()/100f;
                if(pose.Connected)
                {
                    pose.Coupling=new(r.ReadSingle(),r.ReadSingle(),r.ReadSingle());
                    pose.Slack=r.ReadSingle();
                }
                if(pose.Scope.Active)
                {
                    pose.Scope.Count=r.ReadByte();
                    pose.Scope.Kind=r.ReadByte();
                    pose.Scope.Bearing=r.ReadUInt16();
                    pose.Scope.Range=r.ReadUInt16();
                    pose.Scope.Sweep=r.ReadUInt16();
                }
                else if(pose.Riding)
                {
                    pose.NavTarget=new(r.ReadSingle(),r.ReadSingle(),r.ReadSingle());
                }
                if(!pose.Valid(hold)) return false;
                pose.Rotation=pose.Rotation.normalized;
                return true;
            }
        }

        // A pilot may own any number, but nobody may fill our memory.
        const int Most=64;
        readonly Dictionary<(int peer,int serial),Pose> states=new();
        readonly Dictionary<(int peer,int serial),Proxy> views=new();
        // Dictionaries cannot change while they are read.
        readonly List<(int peer,int serial)> known=new();

        internal CrewTrikes(CrewSession crew,Expedition game):base(crew,game) {}

        // The trike that belongs in this ship's hold.
        internal bool TryPose(int peer,out Pose pose) => TryPose(peer,0,out pose);
        internal bool TryPose(int peer,int serial,out Pose pose) => states.TryGetValue((peer,serial),out pose);

        internal bool Riding(int peer) => peer==crew.LocalPeer ? game.Mounted!=null : Ridden(peer,out _);

        // What a pilot is driving. Nobody drives two.
        internal bool Ridden(int peer,out Pose pose)
        {
            pose=default;
            if(Pilot(peer)?.Aboard!=peer) return false;
            foreach(var pair in states)
                if(pair.Key.peer==peer && pair.Value.Riding) { pose=pair.Value; return true; }
            return false;
        }

        internal void Offer(int ship,ref ShipCargo.LiftSearch search)
        {
            foreach(var pair in states)
            {
                var p=pair.Value;
                if(pair.Key.peer!=ship || p.Hung || p.Left || p.Riding || p.Loose || p.Flying ||
                    !views.TryGetValue(pair.Key,out var view)) continue;
                search.Offer(p.Serial,VehicleSpec.Of(p.Kind),p.Position,p.Rotation,view.Ring);
            }
        }

        internal bool Hanging(int ship,out Pose pose,out Transform root,out Vector3 ring,out float kg)
        {
            foreach(var pair in states)
                if(pair.Key.peer==ship && pair.Value.Hung && views.TryGetValue(pair.Key,out var view))
                {
                    (pose,root,ring,kg)=(pair.Value,view.Root,view.Ring,view.Weight);
                    return true;
                }
            (pose,root,ring,kg)=(default,null,default,0);
            return false;
        }

        // What the vehicles in a ship's hold weigh.
        internal float Stowed(int peer,out bool riding,out bool within)
        {
            riding=within=false;
            float sum=0;
            var hold=Pilot(peer)?.Hull.Garage;
            if(hold==null) return 0;
            foreach(var pair in states)
            {
                if(pair.Key.peer!=peer) continue;
                var pose=pair.Value;
                var spec=VehicleSpec.Of(pose.Kind);
                riding|=pose.Riding;
                if(pose.Left || !pose.Hung && !hold.Holds(spec,pose.Position,pose.Rotation)) continue;
                within|=pose.Riding;
                sum+=spec.Kilograms(pose.Air,game.Cells.Ledger.Count(CellPlace.Bay,peer,vehicle:pair.Key.serial));
            }
            return sum;
        }

        int Owned(int peer)
        {
            int n=0;
            foreach(var pair in states) if(pair.Key.peer==peer) n++;
            return n;
        }

        void Forget((int peer,int serial) id)
        {
            states.Remove(id);
            if(views.Remove(id,out var view)) view.Dispose();
        }

        // A pose carries no time, but they are taken fifteen times a second. The
        // nearest whole number of those after the last one is a better guess
        // than the moment this one got through.
        static double Tick(double last,double now)
        {
            const double send=1/15d;
            if(now-last>1) return now;
            double at=last+send*System.Math.Max(1,System.Math.Round((now-last)/send));
            return System.Math.Max(last+.25*send,at+.1*(now-at));
        }

        internal override Verdict Receive(int source,BinaryReader reader)
        {
            var owner=Pilot(source);
            // Without its ship nobody can say whether it stands in a hold.
            if(owner==null) return Verdict.Ignored;
            if(!Pose.Read(reader,out var pose,owner.Hull?.Garage)) return Verdict.Malformed;
            if(source==crew.LocalPeer) return Verdict.Ignored;
            var id=(source,(int)pose.Serial);
            if(!owner.Trike || (states.TryGetValue(id,out var prior) ? prior.Kind!=pose.Kind : Owned(source)>=Most)) return Verdict.Malformed;
            if(owner.Aboard!=source)
            {
                if(pose.Riding) return Verdict.Ignored;
                pose.Servicing=false;
            }
            // Neither the ground nor a berth is a place to have driven from.
            bool Still(in Pose p) => p.Docked || p.Left;
            pose.Heard=Tick(prior.Heard,Time.unscaledTimeAsDouble);
            double since=pose.Heard-prior.Heard;
            pose.Way=Still(pose) || Still(prior) || since is <=0 or >1.5 ? pose.Rotation*Vector3.forward*pose.Speed : (pose.Position-prior.Position)/(float)since;
            states[id]=pose;
            // The host issues what a new vehicle brings with it.
            if(crew.IsHost && pose.Serial>0) crew.Get<CrewCells>().Ledger.Equip(source,pose.Serial);
            return Verdict.Applied;
        }

        // Each vehicle is a fact of its own. One that was left behind stands far
        // from its owner, and people around it have to know.
        internal override int Slot(System.ReadOnlySpan<byte> payload) => payload[2]|payload[3]<<8;
        internal override bool Apart(System.ReadOnlySpan<byte> payload) => (payload[1]&Pose.Standing)!=0;

        internal override void Left(int peer)
        {
            known.Clear();
            foreach(var id in states.Keys) if(id.peer==peer) known.Add(id);
            foreach(var id in known) Forget(id);
        }

        internal override void Tick(float dt,bool publish)
        {
            int mine=crew.LocalPeer;
            foreach(var local in game.Vehicles)
            {
                local.Frame.Visible(!crew.Visiting,local.InView);
                if(!publish) continue;
                var pose=Pose.Capture(local);
                if(pose.Valid(game.Hull.Garage) && (!states.TryGetValue((mine,local.Serial),out var old) || pose.Changed(old)))
                {
                    states[(mine,local.Serial)]=pose;
                    Send(pose.Write());
                }
            }

            // Place the proxy in its own interpolated ship frame, including
            // the observer's parked vehicle while aboard someone else's ship.
            float blend=float.IsFinite(dt)?1-Mathf.Exp(-18*Mathf.Clamp(dt,0,.25f)):1;
            known.Clear();
            foreach(var id in states.Keys) known.Add(id);
            foreach(var id in known)
            {
                int peer=id.peer;
                var pose=states[id];
                var owner=Pilot(peer);
                if(owner==null) continue;
                // A roster update can precede the owner's final detached
                // snapshot. Do not revive that hose on return or late join.
                if(pose.Servicing && (owner.Aboard!=peer || owner.Frame.Lost))
                {
                    pose.Servicing=false;
                    // Keep our last published sample until Send observes the change.
                    if(peer!=mine) states[id]=pose;
                }
                views.TryGetValue(id,out var view);
                // One that stands on its planet is there whatever became of the ship.
                Vector3 position=default;
                var rotation=Quaternion.identity;
                UnityEngine.Pose stand=default;
                bool drawn=pose.Left ? pose.Spot.Locate(game,out stand) : !owner.Frame.Lost && !(pose.Riding && owner.Aboard!=peer) &&
                    crew.DeckPose(peer,out position,out rotation);
                if(pose.Left) (position,rotation)=(stand.position,Quaternion.Inverse(game.Rotation));
                else if(drawn && !pose.Docked && !pose.Hung) CrewCoordinates.Lay(crew.Berth,owner.Frame,pose.Position,ref position,ref rotation);
                if(!drawn || (peer==mine && !crew.Visiting) ||
                    (game.eyes.transform.position-position-rotation*pose.Position).sqrMagnitude>350*350)
                {
                    view?.Hide();
                    continue;
                }
                if(view==null) views[id]=view=new Proxy(game,peer,pose.Kind,id.serial);
                view.Show(game,owner,pose,position,rotation,blend,dt);
                if(!pose.Docked && !pose.Left && !pose.Hung) crew.Get<CrewTracks>()?.Trike(peer,view.Root,pose.Riding,id.serial);
            }
        }

        public override void Dispose()
        {
            foreach(var view in views.Values) view.Dispose();
            views.Clear();
            states.Clear();
            if(game==null) return;
            foreach(var local in game.Vehicles)
            {
                local.DisconnectService();
                local.Frame.Visible(true,local.InView);
            }
        }

        sealed class Proxy
        {
            readonly Transform deck;
            readonly BoxCollider hull;
            readonly VehicleModel model;
            readonly VehicleCells bays;
            readonly VehicleBed bed;
            readonly int serial;
            readonly SnowCoat coat;
            TrikeRider rider;
            VisorHinge glass;
            TrikeHose hose;
            VehicleLash lash;
            TrikeAudio audio;
            TrikeDash dash;
            LiftingStraps straps;
            Vector3 coupling, slip;
            Waters.Wash wash;
            bool attached,visible,simple,stood;
            Renderer[] shell;
            float steer,roll;
            readonly CrewPlayback way=new();
            const float Earshot=70;

            internal Transform Root => model.Root;
            internal Vector3 Ring { get; private set; }
            internal float Weight { get; private set; }

            internal Proxy(Expedition game,int peer,VehicleKind kind,int serial)
            {
                this.serial=serial;
                deck=new GameObject("Crew "+VehicleSpec.Of(kind).Callsign.ToLowerInvariant()+" frame "+peer+(serial>0?" "+serial:"")).transform;
                model=VehicleModel.Build(kind,deck);
                hull=model.Contact();
                bays=new VehicleCells(game.Cells,model,peer,serial);
                bed=new VehicleBed(game,model,serial);
                coat=model.Coat;
            }

            internal void Show(Expedition game,CrewPilot owner,in Pose pose,Vector3 position,Quaternion rotation,float blend,float dt)
            {
                // Smooth only within the owner's deck. Observer camera motion
                // cannot drag the bike or cause the wheels to spin in place.
                deck.SetPositionAndRotation(position,rotation);
                if(model.Hold!=owner.Hull.Garage) model.Bind(owner.Hull.Garage);
                Vector3 from=Root.localPosition;
                if(!visible || pose.Docked || pose.Left) way.Clear();
                var seen=way.Sample(pose.Heard,new CrewPlayback.Pose { At=(float3)pose.Position,Turn=pose.Rotation,Still=pose.Way==Vector3.zero,Speed=pose.Way },Time.unscaledTimeAsDouble,true);
                var to=(Vector3)(float3)seen.At;
                var facing=seen.Turn;
                bool snap=!visible || pose.Docked || pose.Left || (to-from).sqrMagnitude>9;
                float t=snap?1:blend;
                // The strapped cases are in the manifest that everybody has.
                var manifest=owner.Peer==game.FreightPeer?game.Manifest:owner.Mirror;
                bed.Tick(owner.Peer,manifest,!pose.Riding && !pose.Loose && !pose.Hung,pose.Loaded?manifest?.CarriedBy(owner.Peer):null);
                float bare=model.Spec.Kilograms(pose.Air,game.Cells.Ledger.Count(CellPlace.Bay,owner.Peer,vehicle:serial));
                if(pose.Hung!=(straps!=null)) slip=new(float.NaN,0,0);
                var ring=Ring=model.Spec.Over(bare,bed.Load);
                Weight=bare+bed.Kilograms;
                if(!pose.Hung || straps!=null && (straps.Ring-ring).sqrMagnitude>.03f*.03f) { straps?.Dispose(); straps=null; }
                if(pose.Hung) straps??=new LiftingStraps(model.Spec,ring,model.Body);
                // Its place and the hook come over the wire apart. On the deck where both are seen the hook has it.
                if(pose.Hung && game.Cargo.HookOf(owner.Peer) is Vector3 hook)
                {
                    var on=hook-facing*straps.Ring;
                    slip=float.IsNaN(slip.x)?Vector3.ClampMagnitude(from-on,visible?.4f:0):slip*Mathf.Exp(-9*dt);
                    to=on+slip;
                }
                // It may turn up where somebody stands. They get to walk out of it.
                bool close=(position+rotation*to-game.transform.position).sqrMagnitude<4;
                if(!close) hull.enabled=true;
                else if(!visible || (to-from).sqrMagnitude>1) hull.enabled=false;
                float travel=snap?0:Vector3.Dot(to-from,facing*Vector3.forward);
                Root.SetLocalPositionAndRotation(to,facing);
                steer=Mathf.Lerp(steer,pose.Steer,t);
                model.Drive(steer,pose.Flying?pose.Speed*dt:travel,pose.Speed);
                // Compression is never sent. The same springs follow the same
                // path here, over the same ground.
                bool flying=!pose.Left && !owner.Frame.Landed;
                model.Springs.Burden(bare,pose.Riding,bed.Load);
                float water=pose.Docked || pose.Hung ? 0 : game.Waters.Depth(Root.position);
                float buoyed=Wading.TrikeLoad(water,bare+bed.Kilograms+(pose.Riding?model.Spec.RiderKg:0),model.Spec);
                if(!visible) { model.Springs.Forget(); stood=false; }
                // A deck can turn solid some frames after its ship is seen. Until
                // then the wheels stand level, or the deck throws them up later.
                var bedding=Vehicle.Survey(model,out bool solid);
                stood|=solid;
                if(pose.Loose) model.Springs.Hang();
                else if(pose.Hung) model.Springs.Hang(Mathf.Exp(-9*dt));
                else if(pose.Flying) model.Springs.Coast(Root.localPosition,flying?Vector3.up:Quaternion.Inverse(owner.Frame.Rotation)*Vector3.up,dt);
                else if(pose.Left) model.Suspend(Vector3.up,Orbit.GravityAt(pose.Spot.Level)*buoyed,new Vector3(0,0,1e6f),stood?bedding:default,dt); // Open ground.
                else model.Suspend(flying?Vector3.up:Quaternion.Inverse(owner.Frame.Rotation)*Vector3.up,
                    flying?9.81f:Orbit.GravityAt(owner.Frame.Altitude)*buoyed,owner.Hull.Garage.Tip(owner.Frame.RampProgress,owner.Frame.RampSlope),stood?bedding:default,dt,game.Crew.Ramp(owner.Peer));
                model.Press(pose.Throttle,false,dt);
                model.Pose();
                if(pose.Lashed) lash??=new VehicleLash(model);
                lash?.Show(pose.Lashed);
                // Tripped motors leave the rider's lamp burning on wet contacts.
                bool spare=pose.Riding && pose.Flood==TrikeFlood.Stage.Tripped && pose.Headlamp && pose.Charge>0;
                model.SetPower(pose.Powered || spare,pose.Headlamp);
                model.Falter(TrikeFlood.Flicker(pose.Flood,game.weather.Airflow.SeaTime));
                game.Waters.Roll(model,ref wash,water,pose.Speed,pose.Throttle,pose.Flood,dt);
                if(!visible) deck.gameObject.SetActive(true);
                model.Service(pose.Servicing);
                bays.Tick(owner.Peer,dt);
                coat.Tick(game,pose.Docked || pose.Hung,pose.Riding?.02f:0,dt);
                visible=true;
                // A machine across the field is one small mesh in the crowd. Keep
                // the real one for its wheels, its springs and its voice.
                float range=(game.eyes.transform.position-Root.position).magnitude;
                bool small=pose.Kind==VehicleKind.Trike && game.Throng?.Ready(Throng.Trikes)==true && !pose.Connected && !pose.Servicing && !pose.Hung &&
                    range>(bed.Kilograms>0?60:simple?14:16);
                if(small) game.Throng.Trike(owner.Peer,Root,pose.Steer,roll+=travel/TrikeModel.Radius*Mathf.Rad2Deg,pose.Riding,pose.Powered,pose.Headlamp,
                    game.Crew.Get<CrewGear>()?.Worn(owner.Peer)??Outfit.Field,game.Crew.Get<CrewGear>()?.Sealed(owner.Peer)==false?0:1);
                if(small!=simple)
                {
                    simple=small;
                    if(small) shell=System.Array.FindAll(deck.GetComponentsInChildren<Renderer>(true),part=>!part.forceRenderingOff);
                    foreach(var part in shell) if(part) part.forceRenderingOff=small;
                }
                audio??=new TrikeAudio(game,model);
                if(range>Earshot) audio.Stop();
                else audio.Tick(pose.Powered,pose.Speed,pose.Throttle,pose.Connected || pose.Servicing,false,dt,bed.Kilograms>0,water,pose.Flood,pose.Flying);
                if((pose.Riding || pose.Servicing) && !small)
                {
                    dash??=new TrikeDash(model,game);
                    var target=position+rotation*pose.NavTarget;
                    dash.Render(pose.Powered,pose.Headlamp,TrikeDash.Bays.Read(game.Cells.Ledger,owner.Peer,serial),pose.Speed,
                        100*pose.Air/TrikeTether.Capacity,target,
                        controls:false,inside:pose.Docked,scan:pose.Scope,servicing:pose.Servicing,water:pose.Flood);
                }
                else dash?.Hide();

                if(pose.Riding && !small && game.pilot)
                {
                    rider??=new TrikeRider(game.pilot,model,owner.Peer);
                    glass.Step(dt,game.Crew.Get<CrewGear>()?.Sealed(owner.Peer)!=false);
                    rider.Wear(game.Suits,game.Crew.Get<CrewGear>()?.Worn(owner.Peer)??Outfit.Field,owner.Peer);
                    rider.Show(model.Fork,glass.Shut,true,TrikeRider.Lean(model.Spec,pose.Speed,pose.Steer));
                }
                else rider?.Hide();

                if(pose.Connected)
                {
                    hose??=new TrikeHose();
                    coupling=attached?Vector3.Lerp(coupling,pose.Coupling,t):pose.Coupling;
                    var port=model.AirPort;
                    var up=rotation*(Quaternion.Inverse(owner.Frame.Rotation)*Vector3.up);
                    if(hose.Curve(port,port.TransformPoint(coupling),up,pose.Riding,pose.Slack,dt))
                        hose.Render(port);
                    else hose.Hide();
                }
                else if(attached) hose.Hide();
                attached=pose.Connected;
            }

            internal void Hide()
            {
                if(!visible) return;
                deck.gameObject.SetActive(false);
                bays.Rest();
                audio?.Stop();
                visible=false;
            }

            internal void Dispose()
            {
                if(deck) deck.gameObject.SetActive(false);
                straps?.Dispose();
                dash?.Dispose();
                hose?.Dispose();
                lash?.Dispose();
                bays.Dispose();
                bed.Dispose();
                model.Dispose();
                if(deck) Object.Destroy(deck.gameObject);
            }
        }
    }
}
