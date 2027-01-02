"""Exclusive main-thread phase times in serverload's disposable player."""
import math
from pathlib import Path
import re
import statistics


# Scopes nest. In particular, a ground request can advance earlier jobs
# during Process, before the server's regular end-of-tick poll.
SCOPES = [
    ('CrewSession', 'void Process(CrewEvent e)', 'input'),
    ('CrewSession', 'bool ReadFrames(int peer,byte[] bytes)', 'readFrames'),
    ('CrewTerrain', 'override Verdict Receive', 'stroke'),
    ('GroundJudge', 'void Tick()', 'judge'),
    ('GroundJudge', 'void Begin(LinkedListNode<Case> node)', 'begin'),
    ('GroundJudge', 'void Dug(LinkedListNode<Case> node)', 'dug'),
    ('GroundJudge', 'void Sifted(LinkedListNode<Case> node)', 'sifted'),
    ('CrewSession', 'void Present(float dt)', 'present'),
    ('CrewHost', 'void Survey()', 'survey'),
    ('CrewHost', 'void PublishFrames(double now)', 'prepareFrames'),
    ('CrewReplica', 'void PresentReplicas(float dt,bool publish,bool sendFacts=false)', 'channels'),
    ('CrewContacts', 'void Tick(float dt,bool publish)', 'contacts'),
    ('CrewTerrain', 'void Tick(float dt,bool publish)', 'terrain'),
    ('CrewHost', 'void PublishFacts(CrewFacts facts,double now)', 'facts'),
]
# One more phase for each channel, in the order of the contract.
REPLICA = Path(__file__).resolve().parents[3] / 'Assets/Heliopause/Runtime/CrewReplica.cs'
CHANNELS = re.findall(r'^ +new\("(\w+)",Flow\.', REPLICA.read_text(), re.M)
# Time the parallel dispatch once on the main thread, including its join.
# Serve runs concurrently and Dispatch also serves facts, so wrap only these
# two statements in PublishFrames. Its remaining time is preparation.
FRAME_STEPS = [
    ('dispatchFrames', 'Dispatch(now,null);'),
    ('sendFrames', 'foreach(var (_,member) in listeners)\n                if(member.Written!=0) Transmit(member,member.Page.AsSpan(0,member.Written));'),
]
NAMES = (['other'] + [name for _, _, name in SCOPES] + ['channel' + name for name in CHANNELS]
         + [name for name, _ in FRAME_STEPS])


def instrument(runtime):
    for index, (file, signature, _) in enumerate(SCOPES, 1):
        path = runtime / (file + '.cs')
        source = path.read_text()
        if source.count(signature) != 1:
            raise RuntimeError(f'Check {file} {signature}')
        at = source.index('{', source.index(signature)) + 1
        path.write_text(source[:at] + f'\n            using var phaseTimer=new TickPhase({index});' + source[at:])

    path = runtime / 'CrewHost.cs'
    source = path.read_text()
    for name, statement in FRAME_STEPS:
        if source.count(statement) != 1:
            raise RuntimeError(f'Check CrewHost {name}')
        source = source.replace(statement, f'using(new TickPhase({NAMES.index(name)}))\n            ' + statement)
    path.write_text(source)

    path = runtime / 'CrewReplica.cs'
    source = path.read_text()
    call = 'channel.Tick(dt,publish);'
    if source.count(call) != 1:
        raise RuntimeError('Check CrewReplica ' + call)
    path.write_text(source.replace(call, f'using(new TickPhase({len(SCOPES)+1}+channel.Channel)) ' + call))

    path = runtime / 'CrewServer.cs'
    source = path.read_text().replace('double began=CrewTransport.Now;', '''double began=CrewTransport.Now;
            TickPhase.Start(began);''').replace('double ms=1000*(CrewTransport.Now-began);', '''double end=CrewTransport.Now;
            double ms=1000*(end-began);
            TickPhase.Stop(end);''').replace('Milliseconds()}"));', 'Milliseconds()}")+TickPhase.Report());')
    if source.count('TickPhase.') != 3:
        raise RuntimeError('Check serverload instrumentation')
    path.write_text(source + '''
namespace Heliopause
{
    internal readonly struct TickPhase : System.IDisposable
    {
        static readonly double[] times=new double[SIZE];
        static double last;
        static int current;
        readonly int parent;

        internal static void Start(double now)
        {
            System.Array.Clear(times,0,times.Length);
            current=0;
            last=now;
        }

        internal static void Stop(double now)
        {
            times[current]+=now-last;
            last=now;
        }

        internal TickPhase(int next)
        {
            Stop(CrewTransport.Now);
            parent=current;
            current=next;
        }

        public void Dispose()
        {
            Stop(CrewTransport.Now);
            current=parent;
        }

        internal static string Report()
        {
            var line=new System.Text.StringBuilder();
            foreach(double value in times)
                line.Append(' ').Append((value*1000).ToString("F6",System.Globalization.CultureInfo.InvariantCulture));
            return line.ToString();
        }
    }
}
'''.replace('SIZE', str(len(NAMES))))


def report(window, shares_only=False):
    if any(len(row) != 5+len(NAMES) or abs(sum(row[5:])-row[1]) > .001 for row in window):
        raise RuntimeError('Incomplete tick profile')
    tail = sorted(window, key=lambda row: row[1])[-math.ceil(len(window)*.01):]
    if shares_only:
        print('PROFILE shared, percent of total main thread time, no budget verdict:', *NAMES)
        for name, rows in [('all', window), ('worst_1pct', tail)]:
            total = sum(row[1] for row in rows)
            print('PROFILE', name, len(rows), *(f'{100*sum(column)/total:.2f}' for column in
                  zip(*(row[5:] for row in rows))), flush=True)
        return
    slow = [row for row in window if row[1] >= 16.7]
    print('PROFILE exclusive ms, mean per group, columns after timestamp ms pilots records UTC:', *NAMES)
    for name, rows in [('all', window), ('over_budget', slow), ('worst_1pct', tail)]:
        if rows:
            means = [statistics.mean(column) for column in zip(*(row[5:] for row in rows))]
            print('PROFILE', name, len(rows), *(f'{v:.3f}' for v in means), flush=True)


# What the work is, where it is counted, and by what it is told: a round of
# sends (15 a second), a second, or what stands there at the end of an update.
# Counts hold on a busy machine, times do not. The text goes in front of its
# anchor, so a change in the game that moves one stops the build here.
COUNTERS = [
    ('rounds of sends', 'second', 'CrewHost', 'foreach(var pilot in Pilots) if(pilot.Heard) frames.Observe(', '1'),
    ('ship pairs looked at', 'round', 'CrewContacts', 'if(!b.Ready || b.World!=a.World || b.Low>a.High) break;', '1'),
    ('ship pairs close', 'round', 'CrewContacts', 'bool struck=pair.Step(', '1'),
    ('ship pairs swept', 'round', 'CrewContacts', 'var inv=Inverse(rotation);', '1'),
    ('box tests', 'round', 'CrewContacts', 'var reach=movers[j].Reach;', 'nearby'),
    ('box tests on all axes', 'round', 'CrewContacts', 'var offset=origin-a.center;', '1'),
    ('listeners x people sorted', 'second', 'CrewInterest', 'if(!list.Local.Add(people[i].Peer)) return;', '1'),
    ('listeners x people surveyed', 'second', 'CrewInterest', 'int i=Math.Abs(node)-1;', '1'),
    ('lists renewed', 'second', 'CrewSnapshot', 'bool same=near?.Current==true', '1'),
    ('lists renewed in full', 'second', 'CrewSnapshot', 'link.Others=near?.Others ?? 0;', '1'),
    ('near tracks renewed', 'second', 'CrewSnapshot', 'bool same=near?.Current==true', 'listed.Count'),
    ('distant tracks looked at', 'second', 'CrewSnapshot', 'ref var row=ref link.Rows[i];', '1'),
    ('distant tracks changed', 'second', 'CrewSnapshot', 'if(row.Every<0) link.Listed--;', '1'),
    ('listeners x poses looked at', 'round', 'CrewSnapshot', 'Interest who=default;', '1'),
    ('listeners x facts looked at', 'round', 'CrewFacts', 'var (given,who)=beside[n];', '1'),
    ('poses observed', 'round', 'CrewSnapshot', 'var copy=frame;', '1'),
    ('poses encoded', 'round', 'CrewSnapshot', 's.Made++;', '1'),
    ('poses copied', 'round', 'CrewSnapshot', 'w.Block(s.Records[found].bytes,s.Records[found].size);', '1'),
    ('pose bytes copied', 'round', 'CrewSnapshot', 'w.Block(s.Records[found].bytes,s.Records[found].size);', 's.Records[found].size'),
    ('poses left out, line full', 'round', 'CrewSnapshot', 'if(flight!=null && w.Bytes+d.Size>room) continue;',
     'flight!=null && w.Bytes+d.Size>room ? 1 : 0'),
    ('ground records packed', 'second', 'CrewTerrain', 'batches.Add(range,packet);', 'n'),
    ('ground bytes packed', 'second', 'CrewTerrain', 'batches.Add(range,packet);', 'packet.Length'),
    ('ground records sent', 'second', 'CrewTerrain', 'cursor.sent+=n;', 'n'),
    ('messages sent', 'round', 'CrewHost', 'member.Budget.Spend(bytes.Length+4);', '1'),
    ('bytes sent', 'round', 'CrewHost', 'member.Budget.Spend(bytes.Length+4);', 'bytes.Length+4'),
    ('digs asked', 'second', 'GroundJudge', 'waiting.AddLast(new Case { world=world, wish=wish, done=done, available', '1'),
    ('digs and crumbs judged', 'second', 'GroundJudge', 'waiting.Remove(node);', '1'),
    ('dig surveys on a worker', 'second', 'GroundJudge', 'c.handle=c.count.Schedule();', '1'),
    ('digs waiting', 'standing', None, 'GroundJudge.Queue', None),
    ('digs before dispatch', 'standing', None, 'GroundJudge.Queue-GroundJudge.Working', None),
    ('digs in sift', 'standing', None, 'GroundJudge.Sifting', None),
    ('digs in count or pour', 'standing', None, 'GroundJudge.Working-GroundJudge.Sifting', None),
    ('messages unread', 'standing', None, 'unread', None),
    ('bytes allocated', 'round', None, 'Allocated()-heap', None),
]


def count(runtime):
    """Add the counters to a copy that instrument() has already prepared."""
    def put(file, pairs):
        path = runtime / (file + '.cs')
        source = path.read_text()
        for anchor, text in pairs:
            if source.count(anchor) != 1:
                raise RuntimeError(f'Check {file} {anchor}')
            source = source.replace(anchor, text + anchor)
        path.write_text(source)

    for index, (_, _, file, anchor, amount) in enumerate(COUNTERS):
        if file:
            put(file, [(anchor, f'TickCount.Add({index},{amount});\n            ')])
    put('GroundJudge', [
        ('internal static bool Idle =>', '''internal static int Queue => waiting.Count;
        internal static int Sifting;
        '''),
        ('c.stage=Stage.Crumbs;', 'Sifting++; '),
        ('c.sift.Dispose();\n            Leave(node);', 'Sifting--; '),
        ('waiting.Clear();', 'Sifting=0; '),
    ])
    put('CrewTransport', [('public void Push() {', 'internal int Unread { get { lock(gate) return events.Count; } }\n        ')])
    path = runtime / 'CrewServer.cs'
    source = path.read_text()
    for old, new in [('TickPhase.Start(began);', 'TickPhase.Start(began);\n            TickCount.Start();'),
                     ('TickPhase.Stop(end);', 'TickPhase.Stop(end);\n            TickCount.Stop(session.Unread);'),
                     ('TickPhase.Report());', 'TickPhase.Report()+TickCount.Report());')]:
        if source.count(old) != 1:
            raise RuntimeError('Check the counters in CrewServer')
        source = source.replace(old, new)
    standing = '\n'.join(f'            counts[{i}]={text};' for i, (_, _, file, text, _) in enumerate(COUNTERS) if not file)
    path.write_text(source + '''
namespace Heliopause
{
    public sealed partial class CrewSession
    {
        internal int Unread => link==null ? 0 : link.Unread;
    }

    internal static class TickCount
    {
        static readonly long[] counts=new long[SIZE];
        static readonly bool exact=Exact();
        static long heap;

        // Interlocked, so that work which moves to other threads still counts.
        internal static void Add(int index,long amount) => System.Threading.Interlocked.Add(ref counts[index],amount);

        // Some runtimes leave the counter of a thread at zero. Then only the
        // growth of the heap is left, which misses the update that collects.
        static bool Exact()
        {
            long before=System.GC.GetAllocatedBytesForCurrentThread();
            System.GC.KeepAlive(new byte[65536]);
            bool counts=System.GC.GetAllocatedBytesForCurrentThread()-before>=65536;
            UnityEngine.Debug.Log("LOAD allocations counted by "+(counts ? "thread" : "heap growth"));
            return counts;
        }
        static long Allocated() => exact ? System.GC.GetAllocatedBytesForCurrentThread() : System.GC.GetTotalMemory(false);

        internal static void Start()
        {
            System.Array.Clear(counts,0,counts.Length);
            heap=Allocated();
        }

        internal static void Stop(int unread)
        {
STANDING
            for(int i=0;i<counts.Length;i++) counts[i]=System.Math.Max(0,counts[i]);
        }

        internal static string Report() => " "+string.Join(" ",counts);
    }
}
'''.replace('SIZE', str(len(COUNTERS))).replace('STANDING', standing))


def tally(window, elapsed):
    """Per counter: the mean in its own unit, the mean per update, the most in one update."""
    columns = list(zip(*(row[5+len(NAMES):] for row in window)))
    if len(columns) != len(COUNTERS) or not sum(columns[0]):
        raise RuntimeError('Incomplete counters')
    per = {'round': sum(columns[0]), 'second': elapsed, 'standing': len(window)}
    return [(sum(column)/per[counter[1]], statistics.mean(column), max(column))
            for counter, column in zip(COUNTERS, columns)]


def growth(pilots, values):
    """The power of the crowd that a counter follows over the three largest crowds."""
    points = [(math.log(n), math.log(v)) for n, v in sorted(zip(pilots, values))[-3:] if n > 0 and v > 0]
    if not any(values):
        return None, 'never happened'
    if len(points) < 2 or points[0][0] == points[-1][0]:
        return None, 'too few crowds to tell'
    x, y = (statistics.mean(axis) for axis in zip(*points))
    power = sum((a-x)*(b-y) for a, b in points)/sum((a-x)**2 for a, _ in points)
    return power, 'stays flat' if power < .5 else 'grows with the players' if power < 1.5 else 'grows with the pairs'
