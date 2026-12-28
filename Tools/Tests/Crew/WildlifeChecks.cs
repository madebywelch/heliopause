using System;
using System.Collections;
using System.IO;
using UnityEngine;

namespace Heliopause
{
    public sealed partial class TwoPilots
    {
        static void WildlifeChecks()
        {
            KeeperAlarms();
            var samples=new CrewWildlife.Sample[FaunaField.Capacity];
            var verdict=Verdict.Applied;
            var frame=new CrewWildlife.Frame{East=123450,North=-2987650,Ground=30,Herds=new uint[]{501},Count=1};
            long bytes=0;
            bool Decode(in CrewWildlife.Sample sample,int duplicates=1,bool trailing=false)
            {
                using var stream=new MemoryStream();
                using var w=new BinaryWriter(stream);
                CrewWildlife.Head(w,0,OceanWorld.Seed(0),27,true,in frame,duplicates);
                long head=stream.Position;
                for(int i=0;i<duplicates;i++) sample.Write(w,0,in frame);
                bytes=(stream.Position-head)/duplicates;
                if(trailing) w.Write((byte)1);
                stream.Position=0;
                using var r=new BinaryReader(stream);
                verdict=CrewWildlife.Decode(r,samples,out _,out _,out _,out _,out _);
                return verdict==Verdict.Applied;
            }
            var p=new FaunaContact { Herd=501, Species=0, Direction=Vector2.right,Travel=Vector2.up,
                East=123456.12,North=-2987654.331,Feeding=true,FeedingOn="Ribbon Sedge", Graze=.96f,Plant=new Vector2(.4f,1.1f) };
            while(!FaunaPopulation.Profile(ref p,27)) if(++p.Seat==FaunaPopulation.Seats(0)) throw new InvalidOperationException("wildlife fixture");
            const byte none=255;
            var sample=new CrewWildlife.Sample { pose=p,ground=34,slope=Vector3.up,guardian=0,quarry=none,partner=none };
            if(!Decode(sample) || samples[0].pose.Id!=p.Id || Math.Abs(samples[0].pose.East-p.East)>.011 || Math.Abs(samples[0].pose.North-p.North)>.011 ||
                samples[0].pose.FeedingOn!=p.FeedingOn || samples[0].pose.Age!=p.Age || samples[0].guardian!=0 || Vector2.Distance(samples[0].pose.Plant,p.Plant)>.01f)
                throw new InvalidOperationException("lost calf, feeding or guardian data");
            if(bytes>CrewWildlife.Bytes) throw new InvalidOperationException($"an animal takes {bytes} bytes");
            // Every act and phase survives, with its age and what it attends to.
            var stray=sample;
            stray.pose.Species=FaunaKinds.Lowmane;
            if(Decode(stray) || verdict!=Verdict.Malformed) throw new InvalidOperationException("accepted a Lowmane on Vesper");
            var doing=sample;
            (doing.pose.Feeding,doing.pose.FeedingOn)=(false,null);
            foreach(FaunaAct act in Enum.GetValues(typeof(FaunaAct)))
            {
                (doing.pose.Act,doing.pose.ActAge,doing.pose.Focus,doing.pose.Waiting)=(act,37.4f,new Vector2(-12.34f,3.3f),true);
                if(!Decode(doing) || samples[0].pose.Act!=act || Mathf.Abs(samples[0].pose.ActAge-37.4f)>.03f || !samples[0].pose.Waiting ||
                    Vector2.Distance(samples[0].pose.Focus,doing.pose.Focus)>.01f) throw new InvalidOperationException($"lost {act}");
            }
            doing.pose.Act=(FaunaAct)99;
            if(Decode(doing)) throw new InvalidOperationException("accepted an unknown act");
            if(Decode(sample,2) || Decode(sample,1,true) || Decode(sample,FaunaField.Capacity+1))
                throw new InvalidOperationException("accepted duplicate or malformed herd");
            sample.partner=9;
            if(Decode(sample) || verdict!=Verdict.Malformed) throw new InvalidOperationException("accepted a companion outside the packet");
            sample.partner=none;
            frame.East=double.NaN;
            if(Decode(sample) || verdict!=Verdict.Malformed) throw new InvalidOperationException("accepted nonfinite wildlife position");
            frame.East=123450;
            sample.pose.Generation++;
            // One animal that lives by another clock costs a sample, not the session.
            if(Decode(sample) || verdict!=Verdict.Ignored) throw new InvalidOperationException("mismatched wildlife generation was not ignored");
            Debug.Log($"CREW PASS wildlife identity, age, grazing, acts and invalid records at {bytes} bytes an animal");
        }

        static void KeeperAlarms()
        {
            using var stream=new MemoryStream();
            using var w=new BinaryWriter(stream);
            w.Write(HearthField.AlarmTag);
            w.Write(OceanWorld.Seed(2));
            w.Write(21d);
            w.Write(17u);
            w.Write((byte)1);
            w.Write((byte)0x21);
            w.Write(11f);
            w.Write(3f);
            w.Write(15f);
            w.Write(2f);
            byte[] one=stream.ToArray();
            static Verdict Read(byte[] packet)
            {
                using var r=new BinaryReader(new MemoryStream(packet));
                r.ReadByte();
                try { return HearthField.ReadAlarms(r,null,21); }
                catch(EndOfStreamException) { return Verdict.Malformed; }
            }
            if(one.Length!=35 || Read(one)!=Verdict.Ignored)
                throw new InvalidOperationException("invalid single retreat for a distant observer");
            for(int n=1;n<one.Length;n++)
                if(Read(one[..n])!=Verdict.Malformed) throw new InvalidOperationException("truncated retreat");
            foreach(byte flag in new byte[]{0,0x2e,0xa1})
            {
                one[18]=flag;
                if(Read(one)!=Verdict.Malformed) throw new InvalidOperationException("unknown member, mode or flag");
            }
            one[18]=0x21;
            BitConverter.GetBytes(float.NaN).CopyTo(one,19);
            if(Read(one)!=Verdict.Malformed) throw new InvalidOperationException("non-finite trail position");
            w.Write(17u);
            w.Write((byte)0);
            if(Read(stream.ToArray())!=Verdict.Malformed) throw new InvalidOperationException("duplicate hearth");
            Debug.Log("CREW PASS one retreat 35 bytes, rejected truncation, invalid state and duplicate site");
        }

        IEnumerator WildlifePair()
        {
            var wildlife=crew.Get<CrewWildlife>();
            yield return Wait("live shared pasture",()=>game.Fauna.Count>0 &&
                (IsHost?!wildlife.Following:wildlife.Following && wildlife.Received>1));
            yield return Sync("shared-pasture");
            for(int i=0;i<game.Fauna.Count;i++)
            {
                var p=game.Fauna[i];
                if(!float.IsFinite(p.Position.sqrMagnitude) || p.FamilySize<1 ||
                   p.FamilySize>FaunaPopulation.MaxFamily || p.Id==0)
                    throw new InvalidOperationException("invalid streamed animal");
                for(int j=0;j<i;j++) if(game.Fauna[j].Id==p.Id)
                    throw new InvalidOperationException("duplicate streamed animal");
            }
            int received=wildlife.Received;
            if(!IsHost) yield return Wait("herd snapshots advance",()=>wildlife.Received>=received+2);
            yield return Sync("pasture-advanced");
        }
    }
}
