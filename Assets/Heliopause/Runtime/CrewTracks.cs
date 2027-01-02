using System;
using System.Collections.Generic;
using System.IO;
using UnityEngine;

namespace Heliopause
{
    // Render moving contacts from the same interpolated poses as the models.
    // Only heel strikes need a separate message. Refit each tread to the
    // observer's streamed triangles instead of transmitting decal geometry.
    internal sealed class CrewTracks : CrewReplica
    {
        // The plants bend around the nearest three of each kind. Their shader
        // has room for no more, and one step away nobody can tell.
        const int Others=3;
        readonly float[] peopleRange=new float[Others], hullRange=new float[Others], bikeRange=new float[Others];
        readonly Vector4[] walkers=new Vector4[Others*6], ships=new Vector4[Others], trikes=new Vector4[Others];
        readonly Vector4[] access=new Vector4[Others*2], supports=new Vector4[Others*8];
        readonly Matrix4x4[] hullFrames=new Matrix4x4[Others], bikeFrames=new Matrix4x4[Others];
        int frame=-1, people, hulls, bikes;
        // Section map of a ship nearby that is not the class underfoot. Flora.shader has room for one.
        Texture2D alternate;
        ShipType mapped;
        StrikeData outgoing;
        readonly Dictionary<int,StrikeData> pending=new();
        readonly Dictionary<int,float> next=new();

        internal CrewTracks(CrewSession crew,Expedition game):base(crew,game) {}

        internal struct StrikeData
        {
            // A print belongs to the ground, not to the ship its maker came in.
            internal const int Size=42;
            internal uint seed;
            internal Place sole;
            internal Vector3 axis;
            internal bool left, running;
            internal bool Live => axis.sqrMagnitude>.99f;

            internal byte[] Encode()
            {
                using var stream=new MemoryStream(Size);
                using var writer=new BinaryWriter(stream);
                writer.Write((byte)sole.World);
                writer.Write(seed);
                writer.Write(sole.East); writer.Write(sole.North); writer.Write(sole.Level);
                writer.Write(axis.x); writer.Write(axis.y); writer.Write(axis.z);
                writer.Write((byte)((left?1:0)|(running?2:0)));
                return stream.ToArray();
            }

            internal static bool Read(BinaryReader reader,out StrikeData data)
            {
                data=default;
                if(reader.BaseStream.Length-reader.BaseStream.Position!=Size) return false;
                int world=reader.ReadByte();
                data.seed=reader.ReadUInt32();
                double east=reader.ReadDouble(),north=reader.ReadDouble(),level=reader.ReadDouble();
                if(!Place.Valid(world,east,north) || !(level is >=Place.Floor and <=100000)) return false;
                data.sole=new(world,east,north,level);
                data.axis=new(reader.ReadSingle(),reader.ReadSingle(),reader.ReadSingle());
                byte gait=reader.ReadByte();
                data.left=(gait&1)!=0;
                data.running=(gait&2)!=0;
                return gait<=3 && data.axis.sqrMagnitude is >=.995f and <=1.005f;
            }
        }

        internal void Strike(Vector3 point,Vector3 forward,bool left,bool running)
        {
            if(!crew.Active || crew.Pilots.Length<2 || !float.IsFinite(point.sqrMagnitude) ||
                !(forward.sqrMagnitude>.001f)) return;
            var berth=crew.Berth;
            if(berth.Orbit) return;
            outgoing=new StrikeData{seed=OceanWorld.Seed(berth.World),sole=Place.Of(berth).Tread(berth.Rotation*point),
                axis=berth.Rotation*forward.normalized,left=left,running=running};
        }

        // The walker's ship may be out of sight, on another planet or lost.
        // Only the walker has to be where the boot came down.
        internal override Verdict Receive(int source,BinaryReader reader)
        {
            if(!StrikeData.Read(reader,out var step)) return Verdict.Malformed;
            var pilot=Pilot(source);
            if(pilot==null || !pilot.Frame.Grounded || step.sole.World!=pilot.Frame.Spot.World ||
                step.seed!=OceanWorld.Seed(step.sole.World) ||
                Place.Distance(pilot.Frame.Spot,step.sole)>3) return Verdict.Ignored;
            // A burst of delayed messages must not replay dozens of complete
            // sole fits in one frame. Only the latest nearby strike survives.
            if(game!=null) pending[source]=step;
            return Verdict.Applied;
        }

        internal override void Tick(float dt,bool publish)
        {
            if(publish && outgoing.Live)
            {
                if(outgoing.sole.World==crew.Berth.World && game.Outside) Send(outgoing.Encode());
                outgoing=default;
            }
            foreach(var (peer,step) in pending)
            {
                if(next.TryGetValue(peer,out float free) && Time.unscaledTime<free || game.InOrbit || step.sole.World!=crew.Berth.World ||
                    step.seed!=OceanWorld.Seed(step.sole.World) ||
                    !CrewCoordinates.Relative(crew.Berth,step.sole,out var point,out var rotation)) continue;
                if((point-game.eyes.transform.position).sqrMagnitude>75*75) continue;
                next[peer]=Time.unscaledTime+.09f;
                Footprints.Stamp(game,point,rotation*step.axis,step.left,Quaternion.Inverse(game.Rotation)*Vector3.up,true,step.running,peer);
            }
            pending.Clear();
        }

        internal override void Left(int peer)
        {
            pending.Remove(peer);
            next.Remove(peer);
            game?.Feet?.boots.Forget(peer);
            frame=-1;
        }

        void Begin()
        {
            if(frame==Time.frameCount) return;
            frame=Time.frameCount;
            people=hulls=bikes=0;
        }

        // A place among the nearest, or -1.
        int Among(float[] ranges,ref int count,Vector3 at,float limit)
        {
            float range=(at-game.eyes.transform.position).sqrMagnitude;
            if(range>limit*limit) return -1;
            int slot=count;
            if(count<Others) count++;
            else
            {
                slot=0;
                for(int i=1;i<Others;i++) if(ranges[i]>ranges[slot]) slot=i;
                if(ranges[slot]<=range) return -1;
            }
            ranges[slot]=range;
            return slot;
        }

        static Vector4 Point(Vector3 p,float w) => new(p.x,p.y,p.z,w);

        internal void Walker(int peer,CrewSuit suit,bool crouched)
        {
            if(!suit.Legs(out var feet,out var left,out var lk,out var right,out var rk,out var front)) return;
            Walker(feet,left,lk,right,rk,front,crouched);
        }

        internal void Walker(Vector3 feet,Vector3 left,Vector3 lk,Vector3 right,Vector3 rk,Vector3 front,bool crouched)
        {
            Begin();
            int i=6*Among(peopleRange,ref people,feet,125);
            if(i<0) return;
            walkers[i]=Point(feet,crouched?1.20f:1.76f);
            walkers[i+1]=Point(left,.080f);
            walkers[i+2]=Point(lk,.096f);
            walkers[i+3]=Point(right,.080f);
            walkers[i+4]=Point(rk,.096f);
            walkers[i+5]=front;
        }

        internal void Trike(int peer,Transform root,bool riding,int serial=0)
        {
            Begin();
            if(!root) return;
            int slot=Among(bikeRange,ref bikes,root.position,125);
            if(slot>=0)
            {
                bikeFrames[slot]=root.worldToLocalMatrix;
                trikes[slot]=Point(root.position,riding?1.81f:1.14f);
            }
            // Beyond this range its tracks would only be a tone on the ground.
            if(riding && (root.position-game.eyes.transform.position).sqrMagnitude<90*90 &&
                Pilot(peer) is CrewPilot rider && crew.Get<CrewTrikes>().TryPose(peer,serial,out var pose) && !pose.Loose && !pose.Flying)
                Footprints.Roll(game,1+rider.Peer,new(root.position,root.rotation,pose.Steer,pose.Throttle,Freight(rider,pose.Kind,serial),spec:VehicleSpec.Of(pose.Kind)),Time.deltaTime);
        }

        static float Freight(CrewPilot rider,VehicleKind kind,int serial)
        {
            float sum=0;
            foreach(var job in rider.Freight)
                if(job.Stage==FreightStage.Carried ? job.Carrier==rider.Peer && !VehicleSpec.Of(kind).Straps :
                    job.Stage==FreightStage.Strapped && job.Bed/VehicleBed.Receivers==serial) sum+=job.Kilograms;
            return sum;
        }

        internal void Ship(int peer,Vector3 position,Quaternion rotation,KestrelModel model,in CrewFrame state,CrewShip ship)
        {
            Begin();
            if(!model || state.Orbit) return;
            game.weather.sea.Decks.Peer(peer,position,rotation,model);
            int slot=Among(hullRange,ref hulls,position,145);
            if(slot<0) return;
            if(crew.Deck && model.Type!=crew.Deck.Type && (!alternate || mapped!=model.Type))
            {
                if(alternate) UnityEngine.Object.Destroy(alternate);
                alternate=WeatherShell.Build(model);
                mapped=model.Type;
            }
            var matrix=Matrix4x4.TRS(position,rotation,Vector3.one).inverse;
            var flight=state.Landed ? Vector3.zero : Quaternion.Inverse(game.Rotation)*state.Velocity;
            hullFrames[slot]=matrix;
            ships[slot]=Point(position,model.Type.ShellKind);
            for(int leg=0;leg<4;leg++)
            {
                int index=slot*8+leg*2;
                supports[index]=default;
                var shoe=ship.Shoe(leg);
                if(!shoe || !shoe.TryGetComponent<Renderer>(out var renderer) || !renderer.enabled) continue;
                var box=renderer.bounds;
                supports[index]=Point(box.center,1);
                supports[index+1]=box.extents+Vector3.one*.025f;
                if(Pilot(peer) is CrewPilot captain)
                    game.Waters.Berth(1+captain.Dock,leg,box.center+Vector3.down*box.extents.y,flight,Time.deltaTime);
            }
            int i=2*slot;
            access[i]=access[i+1]=default;
            if(state.Ramp>.999f && ship.StepSlope is var (middle,run,half))
            {
                var center=matrix.MultiplyPoint3x4(middle);
                var axis=matrix.MultiplyVector(run);
                access[i]=Point(center,half+.24f);
                access[i+1]=new(axis.x,axis.y,0,0);
            }
        }

        internal void Apply()
        {
            Begin();
            Shader.SetGlobalVector("_FloraCrew",new Vector4(people,hulls,bikes,0));
            if(people>0) Shader.SetGlobalVectorArray("_CrewWalkers",walkers);
            if(hulls>0)
            {
                Shader.SetGlobalVectorArray("_CrewShips",ships);
                Shader.SetGlobalVectorArray("_CrewAccess",access);
                Shader.SetGlobalVectorArray("_CrewSupports",supports);
                Shader.SetGlobalMatrixArray("_CrewHullFrames",hullFrames);
                if(alternate)
                {
                    Shader.SetGlobalTexture("_CrewShell",alternate);
                    Shader.SetGlobalVector("_CrewScale",new Vector4(WeatherShell.Scale/alternate.width,
                        WeatherShell.Scale/alternate.height,0,0));
                }
            }
            if(bikes>0)
            {
                Shader.SetGlobalVectorArray("_CrewBikes",trikes);
                Shader.SetGlobalMatrixArray("_CrewBikeFrames",bikeFrames);
            }
        }

        internal static void Clear() => Shader.SetGlobalVector("_FloraCrew",Vector4.zero);

        public override void Dispose()
        {
            if(game==null) return;
            Clear();
            Shader.SetGlobalTexture("_CrewShell",null);
            if(alternate) UnityEngine.Object.Destroy(alternate);
        }
    }
}
