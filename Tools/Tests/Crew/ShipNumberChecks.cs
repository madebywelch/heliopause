using System;
using System.Collections;
using System.Reflection;
using UnityEngine;

namespace Heliopause
{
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
            const int socket=7077;
            var waiting=(IDictionary)type.GetField("waiting",inside).GetValue(crew);
            // A refused greeting never becomes a member, so the session is left alone.
            bool Refused(int ship)
            {
                var pending=Activator.CreateInstance(type.GetNestedType("Admission",BindingFlags.NonPublic),true);
                waiting[socket]=pending;
                var hello=new CrewHello { Build=Instruments.BuildNumber,Protocol=CrewSession.Protocol,Name="Probe",Secret=Guid.NewGuid(),Ship=ship };
                var w=CrewWire.Writer(512).Write();
                w.Bits(1,8);
                CrewHello.Head(w,ref hello);
                CrewHello.Rest(w,ref hello);
                var greeting=w.Written.ToArray();
                // Everything but the ship is in order, so only the ship can refuse it.
                var back=new CrewHello();
                var r=new CrewWire().Read(greeting,1);
                CrewHello.Head(r,ref back);
                CrewHello.Rest(r,ref back);
                if(!r.Finished || back.Ship!=ship || back.Name!="Probe") throw new InvalidOperationException("Test greeting is malformed");
                type.GetMethod("Greet",inside).Invoke(crew,new object[]{socket,pending,greeting});
                bool gone=!waiting.Contains(socket);
                waiting.Remove(socket);
                return gone && pending.GetType().GetField("Pilot",inside).GetValue(pending)==null;
            }
            Verify(Refused(99),"a pilot in an unknown ship is turned away");
            // The retired freighter's number is never given to another ship.
            const int retired=2;
            Verify(ShipType.Dray.Id==3 && ShipType.Kestrel.Id==1 && (ShipType.Find(retired)!=null || Refused(retired)),
                "without its ship, number 2 is refused like any unknown one");
        }
    }
}
