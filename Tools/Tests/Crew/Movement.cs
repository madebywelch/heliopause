using System;
using System.IO;
using UnityEngine;

namespace Heliopause
{
    internal static class Movement
    {
        internal static void Run(string traces)
        {
            var runs=traces.Split('|');
            int tcp=Replay("TCP",runs[0],false);
            int quic=Replay("QUIC",runs[1],true);
            if(quic>=tcp) throw new InvalidOperationException("No reduction in frozen frames");
        }

        static byte[] Decode(string hex)
        {
            var bytes=new byte[hex.Length/2];
            for(int i=0;i<bytes.Length;i++) bytes[i]=Convert.ToByte(hex.Substring(i*2,2),16);
            return bytes;
        }

        static int Replay(string name,string trace,bool independent)
        {
            var fields=trace.Split(',');
            int repair=int.Parse(fields[1]);
            using var ground=new BinaryReader(new MemoryStream(Decode(fields[2])));
            var marks=new int[OceanWorld.WorldCount];
            int slot=0;
            foreach(int x in new[]{10,15,16,22})
                if(!GroundRecord.Read(ground,marks,out var record) || record.Slot!=slot++ || record.Stroke.east!=x)
                    throw new InvalidDataException("Ground log out of order");

            var playback=new CrewPlayback();
            int next=3, newest=-1, frozen=0, age=0, stale=0;
            double previous=0;
            bool passed=false;
            CrewPlayback.Pose target=new() { Turn=Quaternion.identity, Speed=Vector3.right };
            // One metre per second. Cabin playback does not extrapolate.
            for(int tick=0;tick<9000;tick+=50)
            {
                while(next<fields.Length)
                {
                    var pair=fields[next].Split(':');
                    if(int.Parse(pair[0])>tick) break;
                    next++;
                    using var pose=new BinaryReader(new MemoryStream(Decode(pair[1])));
                    int sequence=pose.ReadInt32();
                    if(sequence<=newest) { stale++; continue; }
                    newest=sequence;
                    target.At=new(pose.ReadSingle(),pose.ReadSingle(),pose.ReadSingle());
                }
                if(newest<0) continue;
                double x=playback.Sample(newest/15d,target,tick/3000d,false).At.x;
                if(tick>=1500)
                {
                    age=Math.Max(age,tick-newest*200);
                    if(x<previous-1e-6) throw new InvalidDataException("Movement reversed");
                    // Gathering.See counts less than 10% of the reported speed as still.
                    if(x-previous<.1/60) frozen++;
                    if(tick<repair && x>1) passed=true;
                }
                previous=x;
            }
            Debug.Log($"CREW {name} bytes={fields[0]} peakAgeMs={age/3d:F1} frozenMs={frozen*1000d/60:F1} beforeRepair={passed} stale={stale} ground={slot}");
            if(passed!=independent || stale!=(independent?1:0) || newest!=44)
                throw new InvalidDataException("Unexpected delivery order");
            return frozen;
        }
    }
}
