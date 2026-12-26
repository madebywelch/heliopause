using System;
using System.IO;
using UnityEngine;

namespace Heliopause
{
    public sealed partial class TwoPilots
    {
        static void TracksChecks()
        {
            var sample=new CrewTracks.StrikeData{vessel=7,world=2,seed=OceanWorld.DefaultSeed(2),
                sole=new Vector3(-9.125f,-2.25f,16.8f),axis=new Vector3(.6f,0,.8f),left=true};
            static bool Read(byte[] bytes,out CrewTracks.StrikeData mark)
            {
                using var reader=new BinaryReader(new MemoryStream(bytes,false));
                return CrewTracks.StrikeData.Read(reader,out mark);
            }
            var bytes=sample.Encode();
            Verify(Read(bytes,out var copy) && copy.Live && copy.left && copy.vessel==sample.vessel &&
                copy.world==sample.world && copy.seed==sample.seed && copy.sole==sample.sole && copy.axis==sample.axis,
                "remote tread preserves deck, world, seed, handedness, toe and contact");
            var malformed=sample;
            malformed.sole.y=float.NaN;
            Verify(!Read(malformed.Encode(),out _) && !Read(new byte[33],out _) && !Read(new byte[35],out _),
                "reject nonfinite, truncated and padded treads");
            malformed=sample;
            malformed.axis=Vector3.zero;
            bytes[33]=2;
            Verify(!Read(malformed.Encode(),out _) && !Read(bytes,out _),"reject invalid tread direction and side");
        }
    }
}
