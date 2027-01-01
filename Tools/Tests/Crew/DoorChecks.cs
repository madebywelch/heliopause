using System;
using System.Collections;
using System.Collections.Generic;
using UnityEngine;

namespace Heliopause
{
    public sealed partial class TwoPilots
    {
        // A visitor with no game behind it, talking to the live host.
        sealed class Stranger : IDisposable
        {
            readonly CrewTransport link=new();
            internal byte[] Answer { get; private set; }
            internal bool Closed { get; private set; }
            internal CrewHello Hello;

            internal Stranger(int port,CrewHello hello)
            {
                Hello=hello;
                link.Join("127.0.0.1",port);
            }

            internal void Tick()
            {
                while(link.TryRead(out var e))
                {
                    if(e.Kind==CrewEventKind.Connected)
                    {
                        var w=CrewWire.Writer(256).Write();
                        w.Bits(1,8);
                        CrewHello.Head(w,ref Hello);
                        CrewHello.Rest(w,ref Hello);
                        link.Send(0,w.Written);
                    }
                    else if(e.Kind==CrewEventKind.Data) Answer=e.Payload;
                    else if(e.Kind is CrewEventKind.Disconnected or CrewEventKind.Error) Closed=true;
                }
            }

            internal int Refusal => Answer?[0]==3 ? Answer[1] : -1;
            internal string HostBuild
            {
                get { string build=""; new CrewWire().Read(Answer,2).Text(ref build,16); return build; }
            }
            internal int Number
            {
                get
                {
                    if(Answer?[0]!=2) return -1;
                    var m=new CrewWelcome();
                    var r=new CrewWire().Read(Answer,1);
                    CrewWelcome.Walk(r,ref m);
                    return r.Finished && m.Terrain==ReliefMap.Revision && m.GravityRevision==BinarySystem.GravityRevision &&
                        CrewGround.Compare(m.Ground,CrewGround.Survey(),out _,out _)<0 ? m.Number : -1;
                }
            }

            public void Dispose() => link.Dispose();
        }

        IEnumerator Strangers()
        {
            if(!IsHost)
            {
                yield return Sync("door");
                Verify(crew.Active && crew.Pilots.Length==2,"a queue at the door never reaches the crew");
                yield break;
            }
            // This check is about the answer, so let the machine have room for
            // four. What a real one admits follows from its line.
            double line=CrewLimits.Upload;
            CrewLimits.Upload=3*CrewBudget.Floor;
            var present=new List<Stranger>();
            CrewHello Good() => new() { Build=Instruments.BuildNumber,Protocol=CrewSession.Protocol,Name="Passerby",Secret=Guid.NewGuid() };
            Stranger Visit(CrewHello hello)
            {
                var visitor=new Stranger(crew.Port,hello);
                present.Add(visitor);
                return visitor;
            }
            IEnumerator Hear(string label,Func<bool> ready) => Wait(label,()=> { foreach(var s in present) s.Tick(); return ready(); },6);
            try
            {
                Verify(CrewSession.UpdateAdvice("0500","0525",true)=="Update your game to let your friend join." &&
                    CrewSession.UpdateAdvice("0500","0525",false)=="The host needs to update the game.","older host updates");
                Verify(CrewSession.UpdateAdvice("0525","0500",true)=="Your friend needs to update the game to join." &&
                    CrewSession.UpdateAdvice("0525","0500",false)=="Update your game to join.","older guest updates");
                var old=Good(); old.Build="0001";
                var a=Visit(old);
                yield return Hear("a different build is refused by name",()=>a.Refusal==(int)CrewRefusal.Build && a.HostBuild==Instruments.BuildNumber && a.Closed);
                var fork=Good(); fork.Protocol++;
                var b=Visit(fork);
                yield return Hear("the same build with other channels is refused by name",()=>b.Refusal==(int)CrewRefusal.Protocol && b.Closed);
                var rude=Good(); rude.Name="<b>";
                var c=Visit(rude);
                yield return Hear("a bad pilot name is refused by name",()=>c.Refusal==(int)CrewRefusal.Name && c.Closed);
                var d=Visit(Good());
                var e=Visit(Good());
                yield return Hear("two more pilots are welcomed onto the same ground",()=>d.Number>1 && e.Number>1 && d.Number!=e.Number);
                var f=Visit(Good());
                yield return Hear("a fifth pilot is told the session is full",()=>f.Refusal==(int)CrewRefusal.Full && f.Closed);
                var g=Visit(d.Hello);
                int number=d.Number;
                yield return Hear("a returning secret takes its number back at once",()=>g.Number==number && d.Refusal==(int)CrewRefusal.Replaced);
                var h=Visit(Good());
                yield return Hear("taking a number back does not take a second place",()=>h.Refusal==(int)CrewRefusal.Full);
                Verify(crew.Pilots.Length==2 && Find(guest)!=null,"nobody at the door has entered the roster");
            }
            finally { CrewLimits.Upload=line; foreach(var s in present) s.Dispose(); }
            yield return Sync("door");
        }
    }
}
