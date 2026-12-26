using System.IO;
using UnityEngine;

namespace Heliopause
{
    public sealed partial class TwoPilots
    {
        static void CheckMarinePackets()
        {
            var school=new MarineField.Swimmer[MarineField.Capacity];
            for(int i=0;i<school.Length;i++)
            {
                school[i]=new MarineField.Swimmer
                {
                    contact=new MarineContact
                    {
                        Id=(uint)i,Group=(uint)(i/5),Species=(MarineSpecies)(i%3),
                        East=500000.005+i,North=-89123.17,Phase=5,Alarm=.45f,Juvenile=true
                    },
                    homeX=500000,homeZ=-89126,heading=Vector2.right,y=-8,turn=-1
                };
            }
            using var bytes=new MemoryStream();
            using var writer=new BinaryWriter(bytes);
            CrewMarine.Write(writer,school,school.Length);
            byte[] frame=bytes.ToArray();
            var received=new MarineField.Swimmer[school.Length];
            bool Decode(byte[] packet)
            {
                using var reader=new BinaryReader(new MemoryStream(packet));
                return CrewMarine.Read(reader,received,out var count) && count==school.Length;
            }
            Verify(Decode(frame) && received[47].contact.East==school[47].contact.East &&
                received[47].contact.Juvenile && received[47].turn==-1 && received[47].y==-8 &&
                received[47].heading.x>.99f,"full school retains position, juvenile and turn state");
            var broken=(byte[])frame.Clone();
            broken[9]=255;
            Verify(!Decode(broken),"invalid marine species rejected");
            broken=(byte[])frame.Clone();
            System.BitConverter.GetBytes(double.NaN).CopyTo(broken,11);
            Verify(!Decode(broken),"invalid marine coordinate rejected");
            broken=(byte[])frame.Clone();
            System.Array.Copy(frame,1,broken,78,8);
            Verify(!Decode(broken),"duplicate marine identity rejected");
            System.Array.Resize(ref frame,frame.Length-1);
            Verify(!Decode(frame),"short marine frame rejected");
        }
    }
}
