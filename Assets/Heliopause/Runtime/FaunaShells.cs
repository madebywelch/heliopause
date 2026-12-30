using System;
using System.Collections.Generic;
using System.IO;
using Unity.Mathematics;
using UnityEngine;
using Tool=Heliopause.Inventory.Tool;
using DriftKey=System.ValueTuple<int,int>;

namespace Heliopause
{
    public sealed partial class FaunaField
    {
        internal bool AtDrift(Vector3 hit,out double3 bed)
        {
            bed=default;
            if(world!=0 || leafturners==null || !flora ||
                !leafturners.On(flora.Litter(out bed,out float radius))) return false;
            var d=game.Rotation*hit-Relative(bed.x,bed.z,(float)bed.y);
            return Mathf.Abs(d.y)<.45f && d.x*d.x+d.z*d.z<=radius*radius;
        }
    }

    public sealed partial class Expedition
    {
        RaycastHit shellHit;
        double3 shellBed;

        bool AimShells(RaycastHit hit)
        {
            if(!Outside || Pack.Held!=Tool.None || Pack.Open || Home?.Carried!=null || Build.Active || CraneInHand ||
                !Fauna.AtDrift(hit.point,out shellBed) || !GroundBed.Terrain(hit.collider) ||
                weather.GetComponent<FloraField>().InHand(out _)) return false;
            shellHit=hit;
            Prompt=!LifeLedger.HasShells(LifeLedger.Drift(shellBed.x,shellBed.z),LifeClock.Now) ?
                "Wet leaves     No shed shells left" : Pack.Store.Fits(Tool.LeafturnerShell)==0 ?
                "Pack full" : "E   Sift Leafturner shells";
            return true;
        }

        void SiftShells()
        {
            var bed=shellBed;
            var key=LifeLedger.Drift(bed.x,bed.z);
            if(!LifeLedger.HasShells(key,LifeClock.Now) || Pack.Store.Fits(Tool.LeafturnerShell)==0) return;
            var hit=shellHit;
            Tools.Touch.Begin(hit);
            Tools.Touch.Then(()=>
            {
                if(!Outside || Pack.Store.Fits(Tool.LeafturnerShell)==0 || !LifeLedger.HasShells(key,LifeClock.Now) ||
                    !Fauna.AtDrift(hit.point,out var current) || !current.Equals(bed)) return;
                if(Crew?.Get<CrewMortality>() is {} net) net.SiftDrift(bed);
                else if(LifeLedger.Sift(key,LifeClock.Now)) BagShells();
            });
        }

        internal bool BagShells()
        {
            bool taken=Pack.Store.Put(Tool.LeafturnerShell,1,-1,Inventory.BeltSize)==1;
            CrewNotice(taken?"Sifted a pinch of Leafturner shells":"Pack full");
            return taken;
        }
    }

    internal static partial class LifeLedger
    {
        // One tube per LavaSeek square. A rebuilt mesh or a shift to the
        // shadier side of the same opening cannot grant a second handful.
        internal static DriftKey Drift(double x,double z) =>
            ((int)Math.Floor(x/LavaSeek.Side),(int)Math.Floor(z/LavaSeek.Side));

        const int MaxDrifts=512;
        static readonly Dictionary<DriftKey,double> sifted=new();
        internal static bool HasShells(DriftKey key,double now) =>
            !sifted.TryGetValue(key,out double when) || now-when>=LifeClock.RoundSeconds;

        internal static void PruneDrifts()
        {
            if(sifted.Count==0) return;
            foreach(var key in new List<DriftKey>(sifted.Keys))
                if(HasShells(key,LifeClock.Now)) sifted.Remove(key);
        }

        internal static bool Sift(DriftKey key,double now)
        {
            if(!HasShells(key,now)) return false;
            if(sifted.Count>=MaxDrifts) PruneDrifts();
            if(sifted.Count>=MaxDrifts) return false;
            sifted[key]=now;
            return true;
        }

        internal static bool RestoreShells(DriftKey key,double when) =>
            sifted.TryGetValue(key,out var stamp) && stamp==when && sifted.Remove(key);

        internal static void WriteDrifts(BinaryWriter w)
        {
            w.Write((ushort)sifted.Count);
            foreach(var ((x,z),when) in sifted) { w.Write(x); w.Write(z); w.Write(when); }
        }

        internal static bool ReadDrifts(BinaryReader b)
        {
            int n=b.ReadUInt16();
            if(n>MaxDrifts || b.BaseStream.Length-b.BaseStream.Position!=16*n) return false;
            var fresh=new Dictionary<DriftKey,double>(n);
            for(int i=0;i<n;i++)
            {
                int x=b.ReadInt32(),z=b.ReadInt32();
                double when=b.ReadDouble();
                if(!Place.Valid(0,x*(double)LavaSeek.Side,z*(double)LavaSeek.Side,LavaSeek.Side) ||
                    !(when is >=0 and <=1e10) || !fresh.TryAdd((x,z),when)) return false;
            }
            sifted.Clear();
            foreach(var (key,when) in fresh) sifted.Add(key,when);
            return true;
        }
    }

    internal sealed partial class CrewMortality
    {
        // Death batches begin with 1..16 and herd history with zero.
        const byte ShellMessage=17;
        readonly Dictionary<int,(DriftKey key,double when)> handedShells=new();

        internal override void Left(int peer) => handedShells.Remove(peer);

        internal void SiftDrift(double3 bed)
        {
            if(crew.IsHost) AwardShells(LifeLedger.Drift(bed.x,bed.z),0);
            else
            {
                using var stream=new MemoryStream();
                using var w=new BinaryWriter(stream);
                w.Write(ShellMessage);
                w.Write(bed.x); w.Write(bed.y); w.Write(bed.z);
                Send(stream.ToArray(),0);
            }
        }

        void AwardShells(DriftKey key,int peer)
        {
            double now=LifeClock.Now;
            if(!LifeLedger.Sift(key,now)) return;
            if(peer==0)
            {
                if(!game.BagShells()) { LifeLedger.RestoreShells(key,now); return; }
            }
            else handedShells[peer]=(key,now);
            SendDrifts(-1,peer);
        }

        // Sifts are rare. The same bounded snapshot repairs a reconnect
        // and tells every pilot about a pickup or a returned handful.
        void SendDrifts(int target,int winner=-1)
        {
            LifeLedger.PruneDrifts();
            using var stream=new MemoryStream();
            using var w=new BinaryWriter(stream);
            w.Write(ShellMessage);
            w.Write(winner);
            LifeLedger.WriteDrifts(w);
            Send(stream.ToArray(),target);
        }

        Verdict ReceiveShells(int source,BinaryReader reader)
        {
            if(!crew.IsHost)
            {
                int winner=reader.ReadInt32();
                if(winner< -1 || !LifeLedger.ReadDrifts(reader)) return Verdict.Malformed;
                if(winner==crew.LocalPeer && winner>0 && !game.BagShells()) Send(new[]{ShellMessage},0);
                return Verdict.Applied;
            }
            if(reader.BaseStream.Position==reader.BaseStream.Length)
            {
                if(!handedShells.Remove(source,out var given) ||
                    !LifeLedger.RestoreShells(given.key,given.when)) return Verdict.Ignored;
                SendDrifts(-1);
                return Verdict.Applied;
            }
            var bed=new double3(reader.ReadDouble(),reader.ReadDouble(),reader.ReadDouble());
            if(reader.BaseStream.Position!=reader.BaseStream.Length || !math.all(math.isfinite(bed))) return Verdict.Malformed;
            if(Pilot(source) is not {} pilot || pilot.Frame is not {Outside:true,Grounded:true,Lost:false} ||
                pilot.Frame.Spot.World!=0) return Verdict.Ignored;
            var feet=pilot.Frame.Spot;
            if(math.lengthsq(bed-new double3(feet.East,feet.Level,feet.North))>36) return Verdict.Ignored;
            // The visiting pilot has the settled leaves. Check the opening
            // against the seeded tube without growing trees on the host.
            if(LavaTubes.Of(0,feet.East,feet.North) is not {} cave) return Verdict.Ignored;
            ref var tube=ref cave.tube;
            double dx=bed.x-tube.x-tube.hole.x,dz=bed.z-tube.z-tube.hole.z;
            if(Math.Abs(Math.Sqrt(dx*dx+dz*dz)-tube.heap-.36)>.1 ||
                Math.Abs(bed.y-tube.floor-tube.slabs[0].at.y)>1.1) return Verdict.Ignored;
            AwardShells(LifeLedger.Drift(feet.East,feet.North),source);
            return Verdict.Applied;
        }
    }
}
