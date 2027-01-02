using static Heliopause.CrewTransport;

// From loss detection at both ends. One leg includes TCP setup on the
// first flight. No bandwidth contention, history, loss or other game traffic.
// Time units divide both a 60 Hz game frame and a 5 ms worker pass exactly.
static partial class Run
{
    const int Second=3000, Frame=50, Pass=15, Leg=150;
    static int Next(int t,int step) => (t+step-1)/step*step;
    enum Mode { Replace, Queue, Busy, SmallQueue, Blackout, Refused }

    sealed class Call(int id,int attempt,int start)
    {
        public readonly int Id=id, AttemptNumber=attempt, Start=start;
        public int Hello;
    }

    static void Replay(int count,Mode mode)
    {
        var dialing=new Queue<Call>();
        var backlog=new Queue<Call>();
        var pending=new List<Call>();
        var game=new Queue<(Call call,string kind)>();
        var poses=new Queue<(Call call,int due)>();
        var seated=new HashSet<int>();
        var moving=new HashSet<int>();
        int lastFailure=0, peak=0, displaced=0, timeouts=0, failed=0, lastWelcome=0, lastPose=0, calls=0;
        // Busy holds all but 64 places throughout the wave. Replace uses
        // the original 64-place pool with the same incoming burst.
        int capacity=mode is Mode.Replace or Mode.Busy ? 64 : MaxStrangers;
        int limit=mode==Mode.SmallQueue ? 64 : ListenBacklog;

        // In the refusal case all callers fail together on every round.
        int firstRefusal=Next((int)(Pause[0]*Second)+2*Leg,Frame);
        void Retry(int id,int attempt,int now)
        {
            if(now>Patience*Second || mode==Mode.Refused && now-firstRefusal>Deserted*Second)
            {
                lastFailure=now;
                failed++;
                return;
            }
            int start=Next(now+(int)(Pause[Math.Min(attempt,Pause.Length-1)]*Second),Frame);
            dialing.Enqueue(new(id,attempt+1,start));
        }

        for(int id=0;id<count;id++) Retry(id,0,0);
        for(int t=0;t<=SeatKept*Second && moving.Count+failed<count;t++)
        {
            if(t%Pass==0)
            {
                while(dialing.TryPeek(out var dial) && dial.Start+Leg<=t)
                {
                    dialing.Dequeue();
                    calls++;
                    if(mode==Mode.Refused) Retry(dial.Id,dial.AttemptNumber,Next(t+Leg,Frame));
                    else if(mode==Mode.Blackout || backlog.Count>=limit)
                    {
                        timeouts++;
                        Retry(dial.Id,dial.AttemptNumber,dial.Start+(int)(Attempt*Second));
                    }
                    else backlog.Enqueue(dial);
                }
                int slots=mode==Mode.Replace ? capacity : capacity-pending.Count;
                while(slots-->0 && backlog.TryDequeue(out var call))
                {
                    if(pending.Count==capacity)
                    {
                        // Old worker closes the oldest before the game sees Hello.
                        var old=pending[0];
                        pending.RemoveAt(0);
                        game.Enqueue((old,"closed"));
                        Retry(old.Id,old.AttemptNumber,Next(t+Leg,Frame));
                        displaced++;
                    }
                    if(Next(t+Leg,Frame)>call.Start+Attempt*Second) throw new Exception("Late framing");
                    pending.Add(call);
                    peak=Math.Max(peak,pending.Count);
                }
                // Pump walks newest first. Connected queues at the host when it
                // sees HLP. The guest knocks upon receipt of the reply.
                for(int i=pending.Count-1;i>=0;i--)
                {
                    var c=pending[i];
                    if(c.Hello==0)
                    {
                        game.Enqueue((c,"connected"));
                        c.Hello=Next(Next(t+Leg,Frame)+Leg,Pass);
                    }
                    if(c.Hello==t) game.Enqueue((c,"hello"));
                }
                while(poses.TryPeek(out var p) && p.due<=t)
                {
                    poses.Dequeue();
                    game.Enqueue((p.call,"probe"));
                    game.Enqueue((p.call,"cargo"));
                    game.Enqueue((p.call,"pose"));
                }
            }
            if(t%Frame!=0) continue;
            // CrewSession.Tick guarantees the first 64 events even if the
            // two millisecond allowance has already been spent.
            for(int i=0;i<64 && game.TryDequeue(out var e);i++)
            {
                var c=e.call;
                if(e.kind=="hello")
                {
                    if(!pending.Remove(c) || !seated.Add(c.Id)) throw new Exception("Bad admission");
                    int welcome=Next(t+Leg,Frame);
                    if(welcome>c.Hello-Leg+8*Second) throw new Exception("Late welcome");
                    lastWelcome=welcome;
                    // Resumed sets urgent. Exchange can send the first pose that frame.
                    poses.Enqueue((c,Next(welcome+Leg,Pass)));
                }
                if(e.kind=="pose")
                {
                    if(!seated.Contains(c.Id) || !moving.Add(c.Id)) throw new Exception("Bad pose");
                    lastPose=t;
                }
            }
        }
        int expected=mode is Mode.Blackout or Mode.Refused ? 0 : count;
        if(moving.Count!=expected || failed!=count-expected || peak>capacity ||
           (mode is Mode.Queue or Mode.Busy) && calls!=count) throw new Exception("Lost seat or extra retry");
        Console.WriteLine($"{count} {mode} calls {calls} displaced {displaced} timeout {timeouts} peak {peak} "+
            $"retained {moving.Count} failed {failed} gaveUp {lastFailure/(double)Second:F3} welcome {lastWelcome/(double)Second:F3} pose {lastPose/(double)Second:F3}");
    }

    static void Main()
    {
        // Isolate one caller whose transport receives framing and heartbeats
        // but whose game never gets a welcome (CrewSession.Process).
        int now=0, tries=0;
        while(now<=Patience*Second)
        {
            int start=Next(now+(int)(Pause[Math.Min(tries++,Pause.Length-1)]*Second),Frame);
            now=Next(start+2*Leg,Frame)+8*Second;
        }
        Console.WriteLine($"No welcome: {tries} attempts, gave up at {now/(double)Second:F3}");
        foreach(int count in new[]{200,300})
            foreach(var mode in Enum.GetValues<Mode>()) Replay(count,mode);
    }
}
