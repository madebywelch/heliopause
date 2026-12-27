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
            var samples=new CrewWildlife.Sample[FaunaField.Capacity];
            var verdict=Verdict.Applied;
            bool Decode(in CrewWildlife.Sample sample,int duplicates=1,bool trailing=false)
            {
                using var stream=new MemoryStream();
                using var w=new BinaryWriter(stream);
                w.Write((byte)0); w.Write(OceanWorld.Seed(0)); w.Write(27d); w.Write((byte)duplicates);
                for(int i=0;i<duplicates;i++) sample.Write(w,0);
                if(trailing) w.Write((byte)1);
                stream.Position=0;
                using var r=new BinaryReader(stream);
                verdict=CrewWildlife.Decode(r,samples,out _,out _,out _);
                return verdict==Verdict.Applied;
            }
            var p=new FaunaContact { Herd=501, Rank=2, Species=0, Direction=Vector2.right,
                East=123456.12,North=-2987654.331,Feeding=true,FeedingOn="Ribbon Sedge", Graze=.96f };
            if(!FaunaPopulation.Profile(ref p,27)) throw new InvalidOperationException("wildlife fixture");
            var sample=new CrewWildlife.Sample { pose=p,ground=34,slope=Vector3.up,guardian=43 };
            if(!Decode(sample) || samples[0].pose.Id!=p.Id || samples[0].pose.East!=p.East ||
                samples[0].pose.FeedingOn!=p.FeedingOn || samples[0].pose.Age!=p.Age || samples[0].guardian!=43)
                throw new InvalidOperationException("lost calf, feeding or guardian data");
            if(Decode(sample,2) || Decode(sample,1,true) || Decode(sample,FaunaField.Capacity+1))
                throw new InvalidOperationException("accepted duplicate or malformed herd");
            sample.pose.East=double.NaN;
            if(Decode(sample) || verdict!=Verdict.Malformed) throw new InvalidOperationException("accepted nonfinite wildlife position");
            sample.pose=p;
            sample.pose.Id++;
            // One animal that rounds differently costs a sample, not the session.
            if(Decode(sample) || verdict!=Verdict.Ignored) throw new InvalidOperationException("mismatched wildlife generation was not ignored");
            Debug.Log("CREW PASS wildlife identity, age, grazing and invalid records");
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
