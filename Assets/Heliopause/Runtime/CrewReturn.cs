using static Heliopause.CrewHost;
using System;
using System.Collections.Generic;
using UnityEngine;

namespace Heliopause
{
    // A line that breaks for a moment should cost a moment. The guest keeps the
    // world and knocks again with the same secret. The host keeps the seat, so
    // nobody sees the pilot leave, and the new line starts empty. Everything
    // the guest missed then comes by the same way as for someone new.
    internal sealed partial class CrewHost
    {
        // Host. Pilots without a line, and until when their seat is kept.
        readonly Dictionary<int,double> absent=new();
        readonly List<int> given=new();
        // Host. In whose party and whose ship a pilot was who has left.
        readonly Dictionary<int,(int leader,int aboard)> slept=new();

        const double SeatKept=60, Missed=3;

        internal bool Absent(int peer) => absent.ContainsKey(peer);

        internal bool Restore(string[] hashes,int[] climbers)
        {
            foreach(string hash in hashes??Array.Empty<string>())
                if(string.IsNullOrEmpty(hash) || !known.TryAdd(hash,++issued)) return false;
            foreach(int peer in climbers??Array.Empty<int>())
                if(peer>0 && peer<=issued) slept[peer]=(0,0);
            return true;
        }

        internal string[] PilotHashes()
        {
            var hashes=new string[issued];
            foreach(var pair in known) hashes[pair.Value-1]=pair.Key;
            return hashes;
        }

        void Vacate(int peer,double now)
        {
            if(Find(peer) is not CrewPilot pilot) return;
            absent[peer]=now+SeatKept;
            output.Interrupted(pilot);
        }

        // Host. The game that kept the world is back on a new socket.
        void Reseat(int socket,int number)
        {
            absent.Remove(number);
            Find(number).Away=false;
            waiting.Remove(socket);
            members[number].Near.Due=double.NegativeInfinity;
            output.Arrived(Find(number),true);
            urgent=rosterDue=true;
        }

        void KeepSeats(double now)
        {
            if(absent.Count==0) return;
            given.Clear();
            foreach(var seat in absent)
            {
                if(now>seat.Value) given.Add(seat.Key);
                else if(now>seat.Value-SeatKept+Missed && Find(seat.Key) is { Away:false } pilot) pilot.Away=urgent=rosterDue=true;
            }
            foreach(int peer in given) Dropped(peer);
        }
    }

    public sealed partial class CrewSession
    {
        const double Patience=30, Attempt=2.5;
        // This long with nobody at the address, and the host's game is gone.
        const double Deserted=5;
        static readonly double[] Pause={ .25,.5,1,2 };

        // Guest. When the line broke, the next try, and the first refusal.
        double lostAt=-1, tryAt, refusedAt;
        int tries,calls;
        internal bool Returning => lostAt>=0;
        internal bool Absent(int peer) => core.Absent(peer);

        // Guest. The world stays. Other ships glide on and come to rest.
        void Interrupted(string reason,double now)
        {
            link.Dispose();
            link=new CrewTransport();
            core.members.Clear();
            core.pilots.Clear();
            if(!Returning)
            {
                Get<CrewWells>()?.Interrupted();
                Get<CrewTerrain>()?.Interrupted();
                lostAt=now;
                tries=0;
                refusedAt=0;
            }
            // Closed at once, by the machine itself or by whatever stands for it.
            if(reason is not ("Connection refused" or CrewTransport.Declined)) refusedAt=0;
            else if(refusedAt==0) refusedAt=now;
            if(now-lostAt>Patience || refusedAt!=0 && now-refusedAt>Deserted) { Fail("Host disconnected."); return; }
            tryAt=now+Pause[Math.Min(tries++,Pause.Length-1)];
            calling=false;
            Waiting();
        }

        // Said again with every try. Otherwise it fades after four seconds, and
        // friends who stand still are all there is to see.
        void Waiting()
        {
            Status="Connection lost. Trying again.";
            game.CrewNotice(Status);
        }
        bool calling;

        void Redial(double now)
        {
            if(!Returning || now<tryAt) return;
            if(calling) { Interrupted("No answer.",now); return; }
            calling=true;
            calls++;
            tryAt=now+Attempt;
            Waiting();
            link.Join(Address,Port);
        }

        // Guest. The host knows us and the world we kept.
        bool Resumed(in CrewWelcome welcome)
        {
            if(!welcome.Resumed || welcome.Number!=LocalPeer || welcome.Seed!=seed) return false;
            Debug.Log(FormattableString.Invariant($"Crew line restored after {Time.unscaledTimeAsDouble-lostAt:F2} s."));
            lostAt=-1;
            calling=false;
            int have=LandingSite.Berths.Length;
            if(welcome.Berths.Length>have) LandingSite.Add(welcome.Berths[have..]);
            rosterOpen=heard=false;
            // A scrub or tear may have happened while away. Clear old copies
            // before any live repair can overtake the paced deck replay.
            game.Foam.ForgetVisitors();
            // Whatever this machine alone can tell was perhaps lost on the way.
            CheckCircuit();
            RetryRelease();
            ResumeSettlement(0);
            facts.All(LocalPeer,packet=>Transmit(0,packet));
            core.urgent=core.rosterDue=true;
            Status="Connected again.";
            game.CrewNotice(Status);
            return true;
        }

        // Both sides. Say that this is meant, so nobody waits for a return.
        void Farewell(Kind reason=Kind.Bye)
        {
            if(link==null || retired) return;
            foreach(var member in core.members.Values)
            {
                link.Send(member.Socket,new[]{(byte)reason});
                Epitaph(member,link.Traffic(member.Socket),"Session ended.");
            }
            core.members.Clear();
            link.Retire();
            retired=true;
        }
        bool retired;

        // Let the worker deliver Bye while the final save waits for disk.
        // Keep the pilots and their ships alive until the save has captured them.
        internal void FarewellAndSave()
        {
            if(!Active) return;
            SettleOre();
            if(!IsHost && !Returning && !retired) Get<CrewTerrain>()?.Acknowledge();
            Farewell();
            Keep(true,final:true);
        }

        // Ore in the air belongs in the last save. The host gives a returning guest the
        // pack it heard of last, so a guest who leaves tells it before the line closes.
        void SettleOre()
        {
            if(Me==null) return;
            game.Goods.Settle();
            if(!IsHost && !Returning && !retired) Get<CrewGear>()?.Tick(0,true);
        }

        // The game is closing or going back to the title.
        internal void Leave()
        {
            if(Active) Farewell();
            Dispose();
        }
    }
}
