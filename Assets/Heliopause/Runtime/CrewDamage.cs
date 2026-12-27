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
        const int FinishSize=sizeof(int)+sizeof(ushort);
        internal sealed class Snapshot
        {
            internal int Revision, LostGear;
            internal ushort Ice;
            internal Hit[] Strikes=Array.Empty<Hit>();
            internal Opening[] Holes=Array.Empty<Opening>();
            internal Vector3[] LostLights=Array.Empty<Vector3>();
            // Revision zero carries only the changing finish. Ordered delivery
            // keeps it behind its full snapshot without replaying old dents.
            internal byte[] Finish() => new byte[]{0,0,0,0,(byte)Ice,(byte)(Ice>>8)};
            internal bool ApplyFinish(BinaryReader reader)
            {
                if(reader.BaseStream.Length-reader.BaseStream.Position!=FinishSize || reader.ReadInt32()!=0) return false;
                Ice=reader.ReadUInt16();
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
                        a.Direct!=b.Direct || a.Patched!=b.Patched) return 0;
                }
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
                wire.Write((byte)((hit.Direct?1:0)|(hit.Patched?2:0)));
            }
            wire.Write((byte)state.Holes.Length);
            foreach(var hole in state.Holes)
            {
                Point(hole.Point);
                Point(hole.Normal);
                wire.Write((byte)(hole.Hatch?5:(int)hole.Pane));
            }
            wire.Write((byte)state.LostLights.Length);
            foreach(var point in state.LostLights) Point(point);
            wire.Write(state.Ice);
            return bytes.ToArray();
        }

        internal static Snapshot Decode(BinaryReader wire)
        {
            Vector3 Point() => new(wire.ReadSingle(),wire.ReadSingle(),wire.ReadSingle());
            int revision=wire.ReadInt32(),gear=wire.ReadByte(),count=wire.ReadByte();
            if(revision<=0 || gear>15 || count>HullDamage.Limit) return null;
            var state=new Snapshot {Revision=revision,LostGear=gear,Strikes=new Hit[count]};
            for(int i=0;i<count;i++)
            {
                var hit=new Hit {Point=Point(),Normal=Point(),Speed=wire.ReadSingle()};
                byte flags=wire.ReadByte();
                if(!hit.Valid || hit.Speed>1e7f || flags>3) return null;
                hit.Direct=(flags&1)!=0;
                hit.Patched=(flags&2)!=0;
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
                if(!(p.sqrMagnitude<10000 && n.sqrMagnitude is >.99f and <1.01f) || kind>5) return null;
                state.Holes[i]=HullDamage.Hole(p,n,kind==5?Pane.None:(Pane)kind,kind==5);
            }
            state.LostLights=new Vector3[wire.ReadByte()];
            for(int i=0;i<state.LostLights.Length;i++)
            {
                var p=Point();
                if(!(p.sqrMagnitude<10000)) return null;
                state.LostLights[i]=p;
            }
            state.Ice=wire.ReadUInt16();
            return wire.BaseStream.Position==wire.BaseStream.Length?state:null;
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

        internal override void Joined(int peer)
        {
            foreach(var pair in ships)
                if(pair.Key!=peer) Replay(pair.Key,Encode(pair.Value),peer);
        }

        internal override void Left(int peer) => ships.Remove(peer);

        internal override void Tick(float dt,bool publish)
        {
            var hull=game.damage;
            if(!crew.Visiting && boarding>=0) Restore();
            if(boarding<0 && (publish || crew.Visiting) && (home==null || lastChange!=hull.Revision))
            {
                lastChange=hull.Revision;
                home=hull.CaptureDamage(++serial);
                home.Ice=hull.Ice.Packed;
                ships[crew.LocalPeer]=home;
                Send(Encode(home));
            }
            else if(boarding<0 && (publish || crew.Visiting) && home.Ice!=hull.Ice.Packed)
            {
                home.Ice=hull.Ice.Packed;
                Send(home.Finish());
            }
            if(!crew.Visiting) return;
            int captain=crew.Me.Aboard;
            var snapshot=For(captain);
            if(boarding==captain && snapshot==shown) return;
            int start=boarding==captain ? snapshot?.CommonPrefix(shown)??0 : 0;
            boarding=captain;
            shown=snapshot;
            hull.ShowDamage(snapshot,crew.Deck,true,start);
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
            state=-1;
            Apply(vessel);
        }
    }

    public sealed partial class HullDamage
    {
        internal int Revision {get;private set;}
        bool guestHull;
        internal CrewDamage.Snapshot CaptureDamage(int revision)
        {
            var copy=new CrewDamage.Snapshot
            {
                Revision=revision, Strikes=strikes.ToArray(), LostLights=game.VesselLights.BrokenLights(),
                Holes=openings.GetRange(0,Math.Min(openings.Count,Limit)).ToArray()
            };
            for(int i=0;i<broken.Length;i++) if(broken[i]) copy.LostGear|=1<<i;
            return copy;
        }

        // Keep the parked owner's contact history and service records intact.
        // Only the displayed geometry and currently active leak list change.
        internal void ShowDamage(CrewDamage.Snapshot state,KestrelModel model,bool visiting,int start=0)
        {
            guestHull=visiting;
            if(start==0)
            {
                skin.RestoreHull();
                if(model) skin.Bind(model);
                forward?.Repair();
                observation?.Repair();
            }
            SealOpenings();
            if(state!=null)
            {
                Paint(state,start,skin,forward,observation,model,model && model.IsSounder);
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

        internal static void Paint(CrewDamage.Snapshot state,int first,DentableHull shell,PressurePane left,
            PressurePane right,bool kestrel,bool sounder)
        {
            for(int i=first;i<state.Strikes.Length;i++)
            {
                var hit=state.Strikes[i];
                var p=hit.Point;
                var n=hit.Normal;
                float force=Mathf.Clamp01((hit.Speed*hit.Speed-4)/96);
                if(hit.Direct)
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
                    if(kestrel && (KestrelLiner.Seal(p,n,hit.Speed,out _) ||
                        sounder && KestrelLiner.SternSeal(p,n,hit.Speed,out _))) continue;
                }
                bool rupture=hit.Direct && !hit.Patched && hit.Speed>=30 &&
                    (kestrel?KestrelLiner.Loads(p,n,sounder):LoadsLiner(p,n));
                shell.Dent(p,n,force,rupture);
            }
        }
    }

    public sealed partial class CrewShip
    {
        readonly Dictionary<KestrelModel.Part,MeshRenderer> damageParts=new();
        DentableHull remoteHull;
        PressurePane leftGlass,rightGlass;
        CrewDamage.Snapshot applied;
        PressureVent peerMist;
        readonly HullFrost peerFrost=new();

        void BindDamage(KestrelModel.Part part,MeshRenderer renderer)
        {
            peerFrost.Bind(part,renderer);
            if(KestrelLiner.Plating(part) || part.Material=="K / silica laminate")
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
                    float pressure=ShipAir.At(hole.Point,true,model.IsSounder) switch
                    {
                        ShipAir.Room.Cargo=>frame.Air.CargoPressure,
                        ShipAir.Room.Engineering=>frame.Air.EngineeringPressure,
                        ShipAir.Room.WetRoom=>frame.Air.WetPressure,
                        _=>frame.Air.CabinPressure
                    };
                    peerMist.DrawOutside(root,hole,pressure-ambient);
                }
            }
            if(state==applied) return;
            int start=state?.CommonPrefix(applied)??0;
            if(start==0 && applied!=null) ClearDamage();
            applied=state;
            if(state==null || state.Strikes.Length==start) return;
            if(!remoteHull)
            {
                // This component only deforms the peer's copied renderers.
                // It never starts a local vent renderer or simulation.
                remoteHull=root.gameObject.AddComponent<DentableHull>();
                remoteHull.enabled=false;
                remoteHull.Bind(model,damageParts);
                foreach(var pair in damageParts)
                {
                    var part=pair.Key;
                    if(part.Material!="K / silica laminate" || part.Path!="Kestrel/Observation glazing") continue;
                    var pane=new PressurePane(pair.Value.GetComponent<MeshFilter>(),false,model,true);
                    if(part.Bounds.center.x<0) leftGlass=pane;
                    else rightGlass=pane;
                }
            }
            HullDamage.Paint(state,start,remoteHull,leftGlass,rightGlass,true,model.IsSounder);
        }

        void ClearDamage()
        {
            applied=null;
            peerMist?.Dispose();
            peerMist=null;
            leftGlass?.Repair();
            rightGlass?.Repair();
            if(remoteHull) remoteHull.RestoreHull();
        }
    }
}
