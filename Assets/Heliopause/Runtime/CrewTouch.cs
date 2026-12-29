using System.Collections.Generic;
using System.IO;
using UnityEngine;

namespace Heliopause
{
    // A hand that goes to a plate, a switch or a door. Said once, when it sets out,
    // because the touch is over in half a second. A stream, since a late one is
    // worth nothing. What the touch sets going travels by its own way.
    internal sealed class CrewTouch : CrewReplica
    {
        internal struct Reach
        {
            // On the glass, and straight out of it. In metres of the ship that
            // carries the hand while it travels, of the observer once it is drawn.
            internal Vector3 At, Outward;
            internal bool Left;
            // How far the hand has come, from 0 to 1.
            internal float Raised;
        }

        internal struct Record
        {
            internal int Ship;
            internal Reach Hand;

            internal static void Walk(CrewWire w,ref Record r)
            {
                w.Int(ref r.Ship,0,65535);
                w.Flag(ref r.Hand.Left);
                w.Vector(ref r.Hand.At,64,1d/1024);
                w.Vector(ref r.Hand.Outward,1,1d/256);
            }

            internal static byte[] Encode(Record r)
            {
                var w=CrewWire.Writer(32).Write();
                Walk(w,ref r);
                return w.Ok ? w.Written.ToArray() : null;
            }

            internal static bool Decode(byte[] bytes,out Record r)
            {
                r=default;
                var w=new CrewWire().Read(bytes);
                Walk(w,ref r);
                return w.Finished && r.Hand.Outward.sqrMagnitude is >.9f and <1.1f;
            }
        }

        readonly Dictionary<int,(Record what,double since)> reaches=new();

        internal CrewTouch(CrewSession crew,Expedition game):base(crew,game) {}

        // The hand of this player sets out.
        internal void Begin(Vector3 at,Vector3 outward,bool left)
        {
            var bytes=Record.Encode(new Record { Ship=crew.Me.Aboard,Hand=new Reach { At=at,Outward=outward.normalized,Left=left } });
            if(bytes!=null) Send(bytes);
        }

        // Where that hand is now, for a ship that is drawn at this place.
        internal bool Seen(int peer,int ship,Vector3 position,Quaternion rotation,out Reach hand)
        {
            hand=default;
            if(!reaches.TryGetValue(peer,out var reach)) return false;
            float time=(float)(Time.unscaledTimeAsDouble-reach.since);
            if(time>=TouchHand.Whole) { reaches.Remove(peer); return false; }
            if(reach.what.Ship!=ship) return false;
            hand=reach.what.Hand;
            hand.At=position+rotation*hand.At;
            hand.Outward=(rotation*hand.Outward).normalized;
            hand.Raised=TouchHand.Raised(time);
            return true;
        }

        internal override Verdict Receive(int source,BinaryReader reader)
        {
            var stream=reader.BaseStream;
            if(!Record.Decode(reader.ReadBytes((int)(stream.Length-stream.Position)),out var what)) return Verdict.Malformed;
            if(Pilot(source)?.Aboard!=what.Ship) return Verdict.Ignored;
            reaches[source]=(what,Time.unscaledTimeAsDouble);
            return Verdict.Applied;
        }

        internal override void Left(int peer) => reaches.Remove(peer);
    }
}
