using System;
using Clock=Heliopause.CrewTransport.ReceiveClock;

namespace Heliopause
{
    public sealed partial class TwoPilots
    {
        static void CheckTransport()
        {
            CheckContacts();
            CheckTrikeService();
            // Exercise the same monotonic timestamps as the socket worker
            // without sleeping, opening ports or depending on frame rate.
            var handshake=new Clock(100);
            if(handshake.TimedOut(5100,false,false) || !handshake.TimedOut(5101,false,false))
                throw new InvalidOperationException("A busy receiver extended admission");
            var idle=new Clock(100);
            if(idle.TimedOut(12100,true,true) || !idle.TimedOut(12101,true,true))
                throw new InvalidOperationException("A silent peer bypassed the heartbeat timeout");

            var stalled=new Clock(0);
            if(stalled.TimedOut(2000,true,false) || stalled.TimedOut(15000,true,true) ||
                stalled.TimedOut(25000,true,true) || !stalled.TimedOut(25001,true,true))
                throw new InvalidOperationException("A 13 s consumer stall changed the live receive budget");
            var repeated=new Clock(0);
            if(repeated.TimedOut(1000,true,false) || repeated.TimedOut(9000,true,true) ||
                repeated.TimedOut(10000,true,false) || repeated.TimedOut(22000,true,true) ||
                repeated.TimedOut(27000,true,false) || !repeated.TimedOut(27001,true,false))
                throw new InvalidOperationException("Repeated queue stalls bypassed the hard deadline");
            var full=new Clock(0);
            if(full.TimedOut(1,true,false) || !full.TimedOut(27001,true,false))
                throw new InvalidOperationException("A blocked queue retained a dead peer indefinitely");

            const int capacity=1024*1024;
            int room=capacity-CrewTransport.MaxPayload;
            if(!CrewTransport.HasRoom(127,room) || CrewTransport.HasRoom(128,0) ||
                CrewTransport.HasRoom(0,room+1) || !CrewTransport.HasRoom(383,room+2*capacity,3) ||
                CrewTransport.HasRoom(384,0,3) || CrewTransport.HasRoom(1,room+2*capacity+1,3))
                throw new InvalidOperationException("Receive queues failed to reserve the next full frame");
            const int wireBytes=29+4;
            if(!CrewTransport.HasRoom(127,capacity-wireBytes,reserve:wireBytes) ||
                CrewTransport.HasRoom(127,capacity-wireBytes+1,reserve:wireBytes) ||
                CrewTransport.HasRoom(128,0,reserve:wireBytes))
                throw new InvalidOperationException("Outgoing frames must fit both caps including the length prefix");
        }
    }
}
