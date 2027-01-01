using System;
using System.Collections.Generic;
using System.IO;
using UnityEngine;
using Hit=Heliopause.HullDamage.StrikeRecord;
using Opening=Heliopause.HullDamage.Opening;
using Pane=Heliopause.HullDamage.Pane;

namespace Heliopause
{
    // Replay bounded contacts in deck metres. The owner decides which
    // strikes actually penetrated and which fixtures were knocked out.
    internal sealed class CrewDamage : CrewReplica
    {
        const int OuterDoorFlag=1<<7, TornFlag=1<<6;
        const int FinishSize=sizeof(int)+sizeof(ushort)+sizeof(byte)+sizeof(uint);
        internal sealed class Snapshot
        {
            internal int Revision, LostGear;
            internal ushort Ice;
            internal byte Erosion;
            // Four five-bit sides. The upper twelve bits name the old wind
            // for the deck shelter map, with zero reserved for no turn.
            internal uint Drift;
            const float Step=2*Mathf.PI/4095;
            internal static uint PackDrift(DriftRecord record)
            {
                uint sides=DriftLoad.Pack(record.Load.Sides);
                var old=record.Turned;
                if(sides==0 || old==default) return sides;
                int angle=Mathf.RoundToInt(Mathf.Atan2(old.z,old.x)/Step);
                return sides | (uint)(1+(angle+4095)%4095)<<20;
            }
            internal DriftLoad Snow
            {
                get
                {
                    var load=new DriftLoad();
                    for(int i=0;i<4;i++) load.Sides[i]=((Drift>>(5*i))&31)/31f;
                    return load;
                }
            }
            internal Vector3 Turned
            {
                get
                {
                    int angle=(int)(Drift>>20)-1;
                    return angle<0 ? default : new Vector3(Mathf.Cos(angle*Step),0,Mathf.Sin(angle*Step));
                }
            }

            internal HullDamage.ScourRecord Scour;
            internal HullDamage.FrameRecord[] Frames=Array.Empty<HullDamage.FrameRecord>();
            internal Hit[] Strikes=Array.Empty<Hit>();
            internal Opening[] Holes=Array.Empty<Opening>();
            internal Vector3[] LostLights=Array.Empty<Vector3>();
            // Revision zero carries only the changing finish. Ordered delivery
            // keeps it behind its full snapshot without replaying old dents.
            internal byte[] Finish() => new byte[]{0,0,0,0,(byte)Ice,(byte)(Ice>>8),Erosion,
                (byte)Drift,(byte)(Drift>>8),(byte)(Drift>>16),(byte)(Drift>>24)};
            internal bool ApplyFinish(BinaryReader reader)
            {
                if(reader.BaseStream.Length-reader.BaseStream.Position!=FinishSize || reader.ReadInt32()!=0) return false;
                Ice=reader.ReadUInt16();
                Erosion=reader.ReadByte();
                Drift=reader.ReadUInt32();
                return true;
            }

            internal bool Dark(Bounds bounds)
            {
                var extent=bounds.extents;
                foreach(var point in LostLights)
                {
                    var d=point-bounds.center;
                    if(Math.Abs(d.x)<=extent.x+.03f && Math.Abs(d.y)<=extent.y+.03f &&
                        Math.Abs(d.z)<=extent.z+.03f) return true;
                }
                return false;
            }

            internal int CommonPrefix(Snapshot previous)
            {
                if(previous==null || previous.Strikes.Length>Strikes.Length) return 0;
                for(int i=0;i<previous.Strikes.Length;i++)
                {
                    var a=Strikes[i];
                    var b=previous.Strikes[i];
                    if(a.Speed!=b.Speed || !a.Point.Equals(b.Point) || !a.Normal.Equals(b.Normal) ||
                        a.Direct!=b.Direct || a.Patched!=b.Patched || a.Slap!=b.Slap || a.Ground!=b.Ground ||
                        a.OuterDoor!=b.OuterDoor || a.Torn!=b.Torn || !a.Slide.Equals(b.Slide)) return 0;
                }
                if(previous.Frames.Length>Frames.Length) return 0;
                for(int i=0;i<previous.Frames.Length;i++) if(!previous.Frames[i].Equals(Frames[i])) return 0;
                return previous.Strikes.Length;
            }
        }

        readonly Dictionary<int,Snapshot> ships=new();
        Snapshot home, shown;
        int serial, lastChange, boarding=-1;
        internal CrewDamage(CrewSession crew,Expedition game):base(crew,game) {}
        internal Snapshot For(int peer) => ships.TryGetValue(peer,out var state)?state:null;

        internal static byte[] Encode(Snapshot state)
        {
            using var bytes=new MemoryStream();
            using var wire=new BinaryWriter(bytes);
            void Point(Vector3 p) { wire.Write(p.x); wire.Write(p.y); wire.Write(p.z); }
            wire.Write(state.Revision);
            wire.Write((byte)state.LostGear);
            wire.Write((byte)state.Strikes.Length);
            foreach(var hit in state.Strikes)
            {
                Point(hit.Point);
                Point(hit.Normal);
                wire.Write(hit.Speed);
                wire.Write((byte)((hit.Direct?1:0)|(hit.Patched?2:0)|(hit.Slap?4:0)|
                    hit.Ground<<3|(hit.Torn?TornFlag:0)|(hit.OuterDoor?OuterDoorFlag:0)));
                for(int i=0;i<3;i++) wire.Write((short)Mathf.RoundToInt(hit.Slide[i]*100));
            }
            wire.Write((byte)state.Holes.Length);
            foreach(var hole in state.Holes)
            {
                Point(hole.Point);
                Point(hole.Normal);
                wire.Write((byte)(hole.Hatch?5:(int)hole.Pane));
                wire.Write((byte)Mathf.RoundToInt(255*hole.Size));
                Point(hole.Gash.Along);
                wire.Write(hole.Gash.Wide);
            }
            wire.Write((byte)state.LostLights.Length);
            foreach(var point in state.LostLights) Point(point);
            wire.Write(state.Ice);
            wire.Write(state.Erosion);
            wire.Write(state.Drift);
            wire.Write((byte)state.Frames.Length);
            foreach(var frame in state.Frames)
            {
                Point(frame.Point);
                wire.Write((byte)((frame.Eroded?1:0)|(frame.Braced?2:0)));
            }
            Point(state.Scour.Up);
            wire.Write(state.Scour.Height);
            wire.Write((byte)state.Scour.Ground);
            return bytes.ToArray();
        }

        internal static Snapshot Decode(BinaryReader wire)
        {
            var state=ReadSnapshot(wire);
            return wire.BaseStream.Position==wire.BaseStream.Length?state:null;
        }

        internal static Snapshot ReadSnapshot(BinaryReader wire)
        {
            Vector3 Point() => new(wire.ReadSingle(),wire.ReadSingle(),wire.ReadSingle());
            int revision=wire.ReadInt32(),gear=wire.ReadByte(),count=wire.ReadByte();
            if(revision<=0 || gear>15 || count>HullDamage.Limit) return null;
            var state=new Snapshot {Revision=revision,LostGear=gear,Strikes=new Hit[count]};
            for(int i=0;i<count;i++)
            {
                var hit=new Hit {Point=Point(),Normal=Point(),Speed=wire.ReadSingle()};
                byte flags=wire.ReadByte();
                hit.Direct=(flags&1)!=0;
                hit.Patched=(flags&2)!=0;
                hit.Slap=(flags&4)!=0;
                hit.OuterDoor=(flags&OuterDoorFlag)!=0;
                hit.Torn=(flags&TornFlag)!=0;
                hit.Ground=(flags&~(OuterDoorFlag|TornFlag))>>3;
                hit.Slide=new Vector3(wire.ReadInt16(),wire.ReadInt16(),wire.ReadInt16())/100;
                if(!hit.Valid || hit.Speed>1e7f) return null;
                state.Strikes[i]=hit;
            }
            count=wire.ReadByte();
            if(count>HullDamage.Limit) return null;
            state.Holes=new Opening[count];
            for(int i=0;i<count;i++)
            {
                var p=Point();
                var n=Point();
                int kind=wire.ReadByte();
                float size=wire.ReadByte()/255f;
                var gash=new HullGash(Point(),wire.ReadSingle());
                if(!(gash.Along.sqrMagnitude<1 && gash.Wide is >=0 and <1)) return null;
                if(!(p.sqrMagnitude<10000 && n.sqrMagnitude is >.99f and <1.01f) || kind>5) return null;
                state.Holes[i]=HullDamage.Hole(p,n,kind==5?Pane.None:(Pane)kind,kind==5,size,default,gash);
            }
            state.LostLights=new Vector3[wire.ReadByte()];
            for(int i=0;i<state.LostLights.Length;i++)
            {
                var p=Point();
                if(!(p.sqrMagnitude<10000)) return null;
                state.LostLights[i]=p;
            }
            state.Ice=wire.ReadUInt16();
            state.Erosion=wire.ReadByte();
            state.Drift=wire.ReadUInt32();
            count=wire.ReadByte();
            if(count>HullDamage.FrameLimit) return null;
            state.Frames=new HullDamage.FrameRecord[count];
            for(int i=0;i<count;i++)
            {
                var p=Point();
                byte flags=wire.ReadByte();
                if(!(p.sqrMagnitude<10000) || flags>3) return null;
                state.Frames[i]=new HullDamage.FrameRecord { Point=p,Eroded=(flags&1)!=0,Braced=(flags&2)!=0 };
            }
            state.Scour=new HullDamage.ScourRecord { Up=Point(),Height=wire.ReadSingle(),Ground=wire.ReadByte() };
            if(!state.Scour.Valid) return null;
            return state;
        }

        internal override Verdict Receive(int source,BinaryReader reader)
        {
            bool remote=source!=crew.LocalPeer && Pilot(source)!=null;
            if(reader.BaseStream.Length-reader.BaseStream.Position==FinishSize)
            {
                var hull=remote?For(source):null;
                if(!(hull??new Snapshot()).ApplyFinish(reader)) return Verdict.Malformed;
                return hull==null ? Verdict.Ignored : Verdict.Applied;
            }
            var state=Decode(reader);
            if(state==null) return Verdict.Malformed;
            if(!remote || (For(source)?.Revision??0)>=state.Revision) return Verdict.Ignored;
            ships[source]=state;
            return Verdict.Applied;
        }

        internal override int Slot(ReadOnlySpan<byte> payload) => payload.Length==FinishSize ? ~0 : 0;

        internal override void Left(int peer) => ships.Remove(peer);

        internal override void Tick(float dt,bool publish)
        {
            var hull=game.damage;
            if(!crew.Visiting && boarding>=0) Restore();
            if(boarding<0 && (publish || crew.Visiting))
            {
                bool full=home==null || lastChange!=hull.Revision;
                uint drift=Snapshot.PackDrift(hull.Drift);
                if(full)
                {
                    lastChange=hull.Revision;
                    ships[crew.LocalPeer]=home=hull.CaptureDamage(++serial);
                }
                if(full || home.Ice!=hull.Ice.Packed || home.Erosion!=hull.Worn || home.Drift!=drift)
                {
                    home.Ice=hull.Ice.Packed;
                    home.Erosion=hull.Worn;
                    home.Drift=drift;
                    Send(full ? Encode(home) : home.Finish());
                }
            }
            if(!crew.Visiting) return;
            int captain=crew.Me.Aboard;
            var snapshot=For(captain);
            if(boarding==captain && snapshot==shown)
            {
                hull.skin.Weather((snapshot?.Erosion??0)/255f,snapshot?.Scour??default);
                return;
            }
            int start=boarding==captain ? snapshot?.CommonPrefix(shown)??0 : 0;
            int bent=start>0 ? shown.Frames.Length : 0;
            boarding=captain;
            shown=snapshot;
            hull.ShowDamage(snapshot,crew.Deck,true,start,bent);
        }

        void Restore()
        {
            if(game && game.damage && game.damage.skin) game.damage.ShowDamage(home,game.Model,false);
            boarding=-1;
            shown=null;
        }

        public override void Dispose()
        {
            if(boarding>=0) Restore();
            ships.Clear();
        }
    }

    sealed partial class VesselLighting
    {
        internal Vector3[] BrokenLights()
        {
            if(!NeedsService) return Array.Empty<Vector3>();
            var lost=new List<Vector3>();
            foreach(var f in fixtures)
                if(f.broken && lost.Count<byte.MaxValue) lost.Add(f.bounds.center);
            return lost.ToArray();
        }

        internal void ShowLights(CrewDamage.Snapshot snapshot)
        {
            NeedsService=false;
            foreach(var f in fixtures)
            {
                f.broken=snapshot!=null && Array.IndexOf(snapshot.LostLights,f.bounds.center)>=0;
                NeedsService|=f.broken;
            }
            Array.Fill(drawn,-1);
            Apply(vessel);
        }
    }

    public sealed partial class HullDamage
    {
        internal int Revision {get;private set;}
        internal byte Worn => (byte)Mathf.RoundToInt(255*Erosion);
        bool guestHull;
        internal CrewDamage.Snapshot CaptureDamage(int revision)
        {
            var copy=new CrewDamage.Snapshot
            {
                Revision=revision, Strikes=strikes.ToArray(), LostLights=game.VesselLights.BrokenLights(),
                Holes=openings.GetRange(0,Math.Min(openings.Count,Limit)).ToArray(), Frames=frames.ToArray(), Scour=Scour
            };
            for(int i=0;i<broken.Length;i++) if(broken[i]) copy.LostGear|=1<<i;
            return copy;
        }

        // Keep the parked owner's contact history and service records intact.
        // Only the displayed geometry and currently active leak list change.
        internal void ShowDamage(CrewDamage.Snapshot state,KestrelModel model,bool visiting,int start=0,int bent=0)
        {
            guestHull=visiting;
            later.Clear();
            if(start==0)
            {
                skin.RestoreHull();
                if(model) skin.Bind(model,KestrelDrives.Ports(game,model),null,game.Model);
                forward?.Repair();
                observation?.Repair();
            }
            SealOpenings();
            skin.Weather((state?.Erosion??0)/255f,state?.Scour??default);
            if(state!=null)
            {
                Paint(state,start,bent,skin,forward,observation,model ? model.Type.Walls : null);
                foreach(var hole in state.Holes) Breach(hole);
            }
            LegsIntact=4;
            for(int i=0;i<broken.Length;i++)
            {
                broken[i]=((state?.LostGear??0)&(1<<i))!=0;
                if(broken[i]) LegsIntact--;
            }
            gear.Refresh();
            game.VesselLights?.ShowLights(state);
        }

        internal static void Paint(CrewDamage.Snapshot state,int first,int bent,DentableHull shell,PressurePane left,
            PressurePane right,HullWalls walls)
        {
            for(int i=first;i<state.Strikes.Length;i++)
            {
                var hit=state.Strikes[i];
                var p=hit.Point;
                var n=hit.Normal;
                float force=HullWound.Dent(hit.Speed);
                bool hullHit=hit.Direct && !hit.OuterDoor;
                if(hullHit)
                {
                    bool Glass(PressurePane pane)
                    {
                        if(pane==null) return false;
                        var zone=pane.Trace(p,n,.025f,out var point);
                        if(zone==Pane.None) return false;
                        if(hit.Speed>=5) pane.Fracture(zone,point,force,!hit.Patched && hit.Speed>=13,out _);
                        return true;
                    }
                    if(Glass(left) || Glass(right)) continue;
                    if(walls!=null && walls.Seal(p,n,hit.Speed,true,out _)) continue;
                }
                // Only a side door that can tear is ever torn.
                bool rupture=(hullHit || hit.Direct && hit.Torn) && hit.Rends &&
                    (walls!=null?walls.Loads(p,n):LoadsLiner(p,n));
                shell.Dent(hit,rupture,out _);
                if(hit.Direct) Jar(hit,left,right);
            }
            for(int i=bent;i<state.Frames.Length;i++)
            {
                shell.Fail(state.Frames[i]);
                Craze(state.Frames[i],left,right);
            }
        }
    }

    public sealed partial class CrewShip
    {
        readonly Dictionary<KestrelModel.Part,MeshRenderer> damageParts=new();
        MeshRenderer damagePorts;
        DentableHull remoteHull;
        PressurePane leftGlass,rightGlass;
        CrewDamage.Snapshot applied;
        PressureVent peerMist;

        void BindDamage(KestrelModel.Part part,MeshRenderer renderer,HullSkin skin)
        {
            if(skin.Fixed(part) || HullSkin.Clear(part) || skin.Leaf(part))
                damageParts.Add(part,renderer);
        }

        void ReplayDamage(CrewDamage.Snapshot state,KestrelModel model,in CrewFrame frame)
        {
            if(!model) return;
            if(state!=null && state.Holes.Length>0 && root.position.sqrMagnitude<150*150)
            {
                peerMist??=new PressureVent(null);
                float ambient=WorldAtmosphere.Pressure(frame.World,(float)frame.Altitude,game.weather.Airflow.PressureSeverity);
                foreach(var hole in state.Holes)
                {
                    float pressure=model.Type.Air.At(hole.Point) switch
                    {
                        ShipAir.Room.Cargo=>frame.Air.CargoPressure,
                        ShipAir.Room.Engineering=>frame.Air.EngineeringPressure,
                        ShipAir.Room.WetRoom=>frame.Air.WetPressure,
                        _=>frame.Air.CabinPressure
                    };
                    peerMist.DrawOutside(root,hole,pressure-ambient,ambient);
                }
            }
            if(remoteHull)
            {
                remoteHull.Pump();
                remoteHull.Weather((state?.Erosion??0)/255f,state?.Scour??default);
            }
            if(state==applied) return;
            int start=state?.CommonPrefix(applied)??0;
            int bent=start>0 ? applied.Frames.Length : 0;
            if(start==0 && applied!=null) ClearDamage();
            applied=state;
            if(state==null || state.Strikes.Length==start && state.Frames.Length==bent && state.Erosion==0 && !state.Scour.Any) return;
            kestrel?.Complete();
            if(!remoteHull)
            {
                // This component only deforms the peer's copied renderers.
                // It never starts a local vent renderer or simulation.
                remoteHull=root.gameObject.AddComponent<DentableHull>();
                remoteHull.enabled=false;
                remoteHull.Bind(model,damagePorts,damageParts);
                foreach(var pair in damageParts)
                {
                    var part=pair.Key;
                    if(part.Material!="K / silica laminate" || part.Path!="Kestrel/Observation glazing") continue;
                    var pane=new PressurePane(pair.Value.GetComponent<MeshFilter>(),false,model,true);
                    if(part.Bounds.center.x<0) leftGlass=pane;
                    else rightGlass=pane;
                }
            }
            HullDamage.Paint(state,start,bent,remoteHull,leftGlass,rightGlass,model.Type.Walls);
            remoteHull.Gaskets(state.Holes);
        }

        void ClearDamage()
        {
            applied=null;
            peerMist?.Dispose();
            peerMist=null;
            leftGlass?.Repair();
            rightGlass?.Repair();
            if(!remoteHull) return;
            remoteHull.RestoreHull();
            remoteHull.Gaskets(Array.Empty<HullDamage.Opening>());
        }
    }
}
