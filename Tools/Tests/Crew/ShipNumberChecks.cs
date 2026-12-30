using System;
using System.Reflection;
using UnityEngine;

namespace Heliopause
{
    public sealed partial class CrewSession
    {
        internal bool RefusedGreeting(byte[] greeting)
        {
            const int socket=7077;
            int membersBefore=core.members.Count;
            Process(new CrewEvent(CrewEventKind.Connected,socket));
            if(!core.AwaitingHello(socket)) return false;
            Process(new CrewEvent(CrewEventKind.Data,socket,greeting));
            return core.ReadyForFrames(socket,out var joining) && joining==null &&
                !core.pilots.ContainsKey(socket) && core.members.Count==membersBefore;
        }
    }

    public sealed partial class TwoPilots
    {
        // A pilot in a ship this build cannot draw or walk through must be
        // turned away at the door, not shown as a Kestrel.
        static void CheckShipNumbers(CrewSession crew)
        {
            const BindingFlags inside=BindingFlags.Instance|BindingFlags.NonPublic;
            var type=typeof(CrewSession);
            if(!crew.IsHost)
            {
                // The record of one other pilot, as the host writes it.
                bool Follow(int peer,Func<int,int> ship)
                {
                    var p=Array.Find(crew.Pilots,other=>other.Peer==peer) ?? Array.Find(crew.Pilots,other=>other.Peer!=crew.LocalPeer);
                    var seat=new CrewSession.CrewSeat { Dock=p.Dock,Ship=ship(p.Ship),Leader=p.Leader,Aboard=p.Aboard,InvitedBy=p.InvitedBy,Name=p.Name };
                    var w=CrewWire.Writer(512).Write();
                    bool yes=true,no=false;
                    w.Bits(5,8);
                    w.Flag(ref no); w.Flag(ref no); w.Flag(ref no); w.Bits(0,16);
                    w.Flag(ref yes); w.Bits((ulong)peer,16); w.Flag(ref yes); w.Flag(ref no);
                    w.Align();
                    CrewSession.CrewSeat.Walk(w,ref seat);
                    w.Align();
                    w.Flag(ref no); w.Flag(ref yes);
                    bool read=(bool)type.GetMethod("ReadRoster",inside).Invoke(crew,new object[]{w.Written.ToArray()});
                    type.GetField("rosterOpen",inside).SetValue(crew,false);
                    return read;
                }
                int host=0;
                Verify(Follow(host,s=>s) && !Follow(host,s=>99) &&
                    !Follow(host,s=>s==ShipType.Dray.Id?ShipType.Kestrel.Id:ShipType.Dray.Id) && !Follow(4711,s=>s),
                    "a roster cannot name an unknown ship or change a pilot's ship");
                return;
            }
            bool Refused(int ship)
            {
                var hello=new CrewHello { Build=Instruments.BuildNumber,Protocol=CrewSession.Protocol,Name="Probe",Secret=Guid.NewGuid(),Ship=ship };
                var w=CrewWire.Writer(512).Write();
                w.Bits((byte)CrewHost.Kind.Hello,8);
                CrewHello.Head(w,ref hello);
                CrewHello.Rest(w,ref hello);
                var greeting=w.Written.ToArray();
                // Everything but the ship is in order, so only the ship can refuse it.
                var back=new CrewHello();
                var r=new CrewWire().Read(greeting,1);
                CrewHello.Head(r,ref back);
                CrewHello.Rest(r,ref back);
                if(!r.Finished || back.Ship!=ship || back.Name!="Probe") throw new InvalidOperationException("Test greeting is malformed");
                return crew.RefusedGreeting(greeting);
            }
            Verify(Refused(99),"a pilot in an unknown ship is turned away");
            // The retired freighter's number is never given to another ship.
            const int retired=2;
            Verify(ShipType.Dray.Id==3 && ShipType.Kestrel.Id==1 && ShipType.Find(retired)==null && Refused(retired),
                "without its ship, number 2 is refused like any unknown one");
        }
    }
}
