using System.Collections.Generic;
using System.IO;
using UnityEngine;

namespace Heliopause
{
    // One vehicle per Sounder. Only its owner samples the wheels and charges
    // the air supply. The crew manifest remains authoritative for the case.
    internal sealed class CrewTrikes : CrewReplica
    {
        // Little-endian header flags plus deck pose, steering and remaining
        // bottle seconds. The wearer line needs a moving swivel endpoint.
        // A service hose uses the fixed sockets already built on each deck.
        internal struct Pose
        {
            const int Bytes=49;
            internal Vector3 Position, Coupling, NavTarget;
            internal Quaternion Rotation;
            internal float Steer, Air, Charge, Speed, Throttle, Slack;
            internal bool Docked, Riding, Loaded, Connected, Powered, Headlamp, Servicing, FreightSelected;
            internal TrikeDash.Scan Scope;
            // Send only the page being viewed. A nearby pilot may have a
            // different job, ramp angle and set of detected wildlife.
            readonly int Size => Bytes+(Connected?16:0)+(Scope.Active?8:Riding?13:0);

            internal static Pose Capture(CargoTrike bike)
            {
                var line=bike.Tether;
                bool attached=!bike.Docked && line.Connected;
                bool nav=bike.Riding && !bike.Scope.Active;
                return new Pose
                {
                    Position=bike.Root.position, Rotation=bike.Root.rotation,
                    Steer=bike.Steer, Air=line.Seconds, Docked=bike.Docked, Riding=bike.Riding,
                    Loaded=bike.Loaded, Connected=attached, Slack=attached?line.Slack:0,
                    Powered=bike.Powered, Headlamp=bike.Headlamp, Charge=bike.ChargeKWh,
                    Speed=bike.Speed, Throttle=bike.Throttle, Servicing=bike.Servicing,
                    Scope=bike.Riding && bike.Scope.Active ? bike.Scope : default,
                    NavTarget=nav?bike.NavTarget:default, FreightSelected=nav && bike.FreightSelected,
                    Coupling=attached?line.Coupling:default
                };
            }

            internal readonly bool Changed(in Pose previous) =>
                Docked!=previous.Docked || Riding!=previous.Riding || Loaded!=previous.Loaded ||
                Connected!=previous.Connected || Slack!=previous.Slack || Servicing!=previous.Servicing ||
                NavTarget!=previous.NavTarget || FreightSelected!=previous.FreightSelected ||
                Scope.Active!=previous.Scope.Active || Scope.Active &&
                    (Scope.Count!=previous.Scope.Count || Scope.Bearing!=previous.Scope.Bearing ||
                    Scope.Range!=previous.Scope.Range || Scope.Kind!=previous.Scope.Kind ||
                    Scope.Sweep!=previous.Scope.Sweep) ||
                Powered!=previous.Powered || Headlamp!=previous.Headlamp || Charge!=previous.Charge ||
                Speed!=previous.Speed || Throttle!=previous.Throttle ||
                Position!=previous.Position || Rotation!=previous.Rotation ||
                Steer!=previous.Steer || Air!=previous.Air || Coupling!=previous.Coupling;

            internal readonly bool Valid()
            {
                if(!(Position.sqrMagnitude<=100000f*100000f &&
                    Quaternion.Dot(Rotation,Rotation) is >=.995f and <=1.005f &&
                    Mathf.Abs(Steer)<=36.01f && Air is >=0 and <=TrikeTether.Capacity)) return false;
                if(!(Charge is >=0 and <=CargoTrike.BatteryKWh && Mathf.Abs(Speed)<=80 &&
                    Mathf.Abs(Throttle)<=1 && Slack is >=0 and <=1)) return false;
                if(!Riding && (Loaded || Powered || Speed!=0 || Throttle!=0)) return false;
                if(Docked && (Riding || Connected || !CargoTrike.InBay(Position,Rotation))) return false;
                if(Servicing && (!Docked || !TrikeModel.InRange(Position,Rotation))) return false;
                const double maxTarget=4*OceanWorld.Radius;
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
                w.Write(Position.x); w.Write(Position.y); w.Write(Position.z);
                w.Write(Rotation.x); w.Write(Rotation.y); w.Write(Rotation.z); w.Write(Rotation.w);
                w.Write(Steer); w.Write(Air); w.Write(Charge); w.Write(Speed); w.Write(Throttle);
                if(Connected) { w.Write(Coupling.x); w.Write(Coupling.y); w.Write(Coupling.z); w.Write(Slack); }
                if(Scope.Active)
                {
                    w.Write(Scope.Count); w.Write(Scope.Kind); w.Write(Scope.Bearing);
                    w.Write(Scope.Range); w.Write(Scope.Sweep);
                }
                else if(Riding)
                {
                    w.Write(FreightSelected);
                    w.Write(NavTarget.x); w.Write(NavTarget.y); w.Write(NavTarget.z);
                }
                return bytes.ToArray();
            }

            internal static bool Read(BinaryReader r,out Pose pose)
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
                if(size!=pose.Size) return false;
                pose.Position=new(r.ReadSingle(),r.ReadSingle(),r.ReadSingle());
                pose.Rotation=new(r.ReadSingle(),r.ReadSingle(),r.ReadSingle(),r.ReadSingle());
                pose.Steer=r.ReadSingle();
                pose.Air=r.ReadSingle();
                pose.Charge=r.ReadSingle();
                pose.Speed=r.ReadSingle();
                pose.Throttle=r.ReadSingle();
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
                    byte freight=r.ReadByte();
                    if(freight>1) return false;
                    pose.FreightSelected=freight==1;
                    pose.NavTarget=new(r.ReadSingle(),r.ReadSingle(),r.ReadSingle());
                }
                if(!pose.Valid()) return false;
                pose.Rotation=pose.Rotation.normalized;
                return true;
            }
        }

        readonly Dictionary<int,Pose> states=new(CrewCoordinates.Capacity);
        readonly Dictionary<int,Proxy> views=new(CrewCoordinates.Capacity);

        internal CrewTrikes(CrewSession crew,Expedition game):base(crew,game) {}

        internal bool TryPose(int peer,out Pose pose) => states.TryGetValue(peer,out pose);

        internal bool Away(int peer) => peer==crew.LocalPeer ? game.Trike?.Docked==false :
            states.TryGetValue(peer,out var pose) && !pose.Docked;

        internal bool Riding(int peer) => peer==crew.LocalPeer ? game.Trike?.Riding==true :
            states.TryGetValue(peer,out var pose) && pose.Riding && Pilot(peer)?.Aboard==peer;

        internal override Verdict Receive(int source,BinaryReader reader)
        {
            if(!Pose.Read(reader,out var pose)) return Verdict.Malformed;
            var owner=Pilot(source);
            if(owner==null || source==crew.LocalPeer) return Verdict.Ignored;
            if(!owner.Sounder) return Verdict.Malformed;
            if(owner.Aboard!=source)
            {
                if(!pose.Docked) return Verdict.Ignored;
                pose.Servicing=false;
            }
            states[source]=pose;
            return Verdict.Applied;
        }

        internal override void Joined(int peer)
        {
            foreach(var pair in states)
                if(pair.Key!=peer) Replay(pair.Key,pair.Value.Write(),peer);
        }

        internal override void Left(int peer)
        {
            states.Remove(peer);
            if(views.Remove(peer,out var view)) view.Dispose();
        }

        internal override void Tick(float dt,bool publish)
        {
            int mine=crew.LocalPeer;
            var local=game.Trike;
            if(local!=null)
            {
                local.Model.Visible(!crew.Visiting && crew.Me.Sounder);
                if(publish && crew.Me.Sounder)
                {
                    var pose=Pose.Capture(local);
                    if(pose.Valid() && (!states.TryGetValue(mine,out var old) || pose.Changed(old)))
                    {
                        states[mine]=pose;
                        Send(pose.Write());
                    }
                }
            }

            // Place the proxy in its own interpolated ship frame, including
            // the observer's parked vehicle while aboard someone else's ship.
            float blend=float.IsFinite(dt)?1-Mathf.Exp(-18*Mathf.Clamp(dt,0,.25f)):1;
            foreach(var owner in crew.Pilots)
            {
                int peer=owner.Peer;
                if(!states.TryGetValue(peer,out var pose)) continue;
                // A roster update can precede the owner's final detached
                // snapshot. Do not revive that hose on return or late join.
                if(pose.Servicing && (owner.Aboard!=peer || owner.Frame.Lost))
                {
                    pose.Servicing=false;
                    // Keep our last published sample until Send observes the change.
                    if(peer!=mine) states[peer]=pose;
                }
                views.TryGetValue(peer,out var view);
                if(owner.Frame.Lost || (peer==mine && !crew.Visiting) ||
                    (!pose.Docked && owner.Aboard!=peer) ||
                    !crew.DeckPose(peer,out var position,out var rotation) ||
                    (game.eyes.transform.position-position-rotation*pose.Position).sqrMagnitude>350*350)
                {
                    view?.Hide();
                    continue;
                }
                if(view==null) views[peer]=view=new Proxy(game,peer);
                view.Show(game,owner,pose,position,rotation,blend,dt);
                if(!pose.Docked) crew.Get<CrewTracks>()?.Trike(peer,view.Root,pose.Riding);
            }
        }

        public override void Dispose()
        {
            foreach(var view in views.Values) view.Dispose();
            views.Clear();
            states.Clear();
            game.Trike?.DisconnectService();
            game.Trike?.Model.Visible(true);
        }

        sealed class Proxy
        {
            readonly Transform deck;
            readonly TrikeModel model;
            readonly TrikeCells bays;
            TrikeRider rider;
            TrikeHose hose;
            TrikeAudio audio;
            TrikeDash dash;
            Transform parcel;
            Vector3 coupling;
            bool attached,visible,simple;
            Renderer[] shell;
            float steer,roll;
            const float Earshot=70;

            internal Transform Root => model.Root;

            internal Proxy(Expedition game,int peer)
            {
                deck=new GameObject("Crew trike frame "+peer).transform;
                model=new TrikeModel(deck);
                model.Contact();
                bays=new TrikeCells(game.Cells,model,peer);
            }

            internal void Show(Expedition game,CrewPilot owner,in Pose pose,Vector3 position,Quaternion rotation,float blend,float dt)
            {
                // Smooth only within the owner's deck. Observer camera motion
                // cannot drag the bike or cause the wheels to spin in place.
                deck.SetPositionAndRotation(position,rotation);
                Vector3 from=Root.localPosition;
                bool snap=!visible || pose.Docked || (pose.Position-from).sqrMagnitude>4;
                float t=snap?1:blend;
                var facing=Quaternion.Slerp(Root.localRotation,pose.Rotation,t);
                var to=Vector3.Lerp(from,pose.Position,t);
                float travel=snap?0:Vector3.Dot(to-from,facing*Vector3.forward);
                Root.SetLocalPositionAndRotation(to,facing);
                steer=Mathf.Lerp(steer,pose.Steer,t);
                model.Drive(steer,travel);
                // Compression is never sent. The same springs follow the same
                // path here, over the same ground.
                Shipment cargo=null;
                if(pose.Loaded)
                    foreach(var job in owner.Freight)
                        if(job.Stage==FreightStage.Carried && job.Carrier==owner.Peer) { cargo=job; break; }
                bool flying=!owner.Frame.Landed;
                model.Springs.Carry(ShipMass.VehicleKg(pose.Air,game.Cells.Ledger.Count(CellPlace.Bay,owner.Peer)),pose.Riding,cargo?.Kilograms??0);
                if(!visible) model.Springs.Forget();
                model.Suspend(flying?Vector3.up:Quaternion.Inverse(owner.Frame.Rotation)*Vector3.up,
                    flying?9.81f:Orbit.GravityAt(owner.Frame.Altitude),CargoRamp.TipAt(owner.Frame.RampProgress,owner.Frame.RampSlope,out _,out _),dt);
                model.Pose();
                model.SetPower(pose.Powered,pose.Headlamp);
                if(!visible) deck.gameObject.SetActive(true);
                model.Service(pose.Servicing);
                bays.Tick(owner.Peer,dt);
                visible=true;
                // A machine across the field is one small mesh in the crowd. Keep
                // the real one for its wheels, its springs and its voice.
                float range=(game.eyes.transform.position-Root.position).magnitude;
                bool small=game.Throng?.Ready(Throng.Trikes)==true && !pose.Connected && !pose.Servicing &&
                    range>(cargo!=null?60:simple?14:16);
                if(small) game.Throng.Trike(owner.Peer,Root,pose.Steer,roll+=travel/TrikeModel.Radius*Mathf.Rad2Deg,pose.Riding,pose.Powered,pose.Headlamp);
                if(small!=simple)
                {
                    simple=small;
                    if(small) shell=System.Array.FindAll(deck.GetComponentsInChildren<Renderer>(true),part=>!part.forceRenderingOff);
                    foreach(var part in shell) if(part) part.forceRenderingOff=small;
                }
                audio??=new TrikeAudio(game,model);
                if(range>Earshot) audio.Stop();
                else audio.Tick(pose.Powered,pose.Speed,pose.Throttle,pose.Connected || pose.Servicing,false,dt,pose.Loaded);
                if((pose.Riding || pose.Servicing) && !small)
                {
                    dash??=new TrikeDash(model,game);
                    var target=position+rotation*pose.NavTarget;
                    dash.Render(pose.Powered,pose.Headlamp,TrikeDash.Bays.Read(game.Cells.Ledger,owner.Peer),pose.Speed,
                        100*pose.Air/TrikeTether.Capacity,target,pose.FreightSelected?"JOB":"RAMP",pose.FreightSelected,pose.FreightSelected?"RAMP":null,
                        controls:false,inside:pose.Docked,scan:pose.Scope,servicing:pose.Servicing);
                }
                else dash?.Hide();

                if(pose.Riding && !small && game.pilot)
                {
                    rider??=new TrikeRider(game.pilot,model,owner.Peer);
                    rider.Show(model.Fork);
                }
                else rider?.Hide();

                if(cargo!=null)
                {
                    if(!parcel) parcel=FreightCase.Build(model.CargoMount);
                    if(!parcel.gameObject.activeSelf) parcel.gameObject.SetActive(true);
                    FreightCase.Condition(parcel,cargo.Condition,cargo.Kind);
                }
                else if(parcel && parcel.gameObject.activeSelf) parcel.gameObject.SetActive(false);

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
                dash?.Dispose();
                hose?.Dispose();
                bays.Dispose();
                model.Dispose();
                if(deck) Object.Destroy(deck.gameObject);
            }
        }
    }
}
