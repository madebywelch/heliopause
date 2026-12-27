using System;
using System.Collections;
using System.Reflection;
using UnityEngine;

namespace Heliopause
{
    public sealed partial class TwoPilots
    {
        [Serializable] sealed class PilotList { public CrewPilot[] Pilots; }

        // A pilot in a ship this build cannot draw or walk through must be
        // turned away at the door, not shown as a Kestrel.
        static void CheckShipNumbers(CrewSession crew)
        {
            const BindingFlags inside=BindingFlags.Instance|BindingFlags.NonPublic;
            var type=typeof(CrewSession);
            if(!crew.IsHost)
            {
                bool Follow(Action<CrewPilot> change)
                {
                    var copy=JsonUtility.FromJson<PilotList>(JsonUtility.ToJson(new PilotList { Pilots=crew.Pilots })).Pilots;
                    change(Array.Find(copy,p=>p.Peer!=crew.LocalPeer));
                    return (bool)type.GetMethod("Roster",inside).Invoke(crew,new object[]{copy});
                }
                Verify(Follow(p=>{}) && !Follow(p=>p.Ship=99) &&
                    !Follow(p=>p.Ship=p.Sounder?ShipType.Kestrel.Id:ShipType.Sounder.Id),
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
        }
    }
}
