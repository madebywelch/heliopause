using System;
using System.IO;
using UnityEngine;

namespace Heliopause
{
    public sealed partial class TwoPilots
    {
        static void TracksChecks()
        {
            var sample=new CrewTracks.StrikeData{seed=OceanWorld.DefaultSeed(2),
                sole=new Place(2,1234567.125,-2987654.3125,16.8),axis=new Vector3(.6f,0,.8f),left=true,running=true};
            static bool Read(byte[] bytes,out CrewTracks.StrikeData mark)
            {
                using var reader=new BinaryReader(new MemoryStream(bytes,false));
                return CrewTracks.StrikeData.Read(reader,out mark);
            }
            var bytes=sample.Encode();
            Verify(Read(bytes,out var copy) && copy.Live && copy.left && copy.running &&
                copy.seed==sample.seed && copy.sole.Equals(sample.sole) && copy.axis==sample.axis,
                "remote tread preserves planet, address, seed, handedness, pace, toe and contact");
            var malformed=sample;
            var lost=(byte[])bytes.Clone();
            BitConverter.GetBytes(double.NaN).CopyTo(lost,5);
            Verify(!Read(lost,out _) && !Read(new byte[CrewTracks.StrikeData.Size-1],out _) &&
                !Read(new byte[CrewTracks.StrikeData.Size+1],out _),"reject nonfinite, truncated and padded treads");
            malformed=sample;
            malformed.axis=Vector3.zero;
            bytes[^1]=4;
            Verify(!Read(malformed.Encode(),out _) && !Read(bytes,out _),"reject invalid tread direction and gait");
        }
    }
}
