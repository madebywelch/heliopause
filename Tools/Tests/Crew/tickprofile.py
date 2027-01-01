"""Exclusive main-thread phase times in serverload's disposable player."""
import math
import statistics


# Scopes nest. In particular, a ground request can advance earlier jobs
# during Process, before the server's regular end-of-tick poll.
SCOPES = [
    ('CrewSession', 'void Process(CrewEvent e)', 'input'),
    ('CrewSession', 'bool ReadFrames(int peer,byte[] bytes)', 'readFrames'),
    ('CrewTerrain', 'override Verdict Receive', 'stroke'),
    ('GroundJudge', 'void Tick()', 'judge'),
    ('GroundJudge', 'void Begin()', 'begin'),
    ('GroundJudge', 'void Dug()', 'dug'),
    ('GroundJudge', 'void Sifted()', 'sifted'),
    ('CrewSession', 'void Present(float dt)', 'present'),
    ('CrewHost', 'void Survey()', 'survey'),
    ('CrewHost', 'void PublishFrames(double now)', 'writeFrames'),
    ('CrewInterest', 'void Make(List list,int reader,double now)', 'interest'),
    ('CrewReplica', 'void PresentReplicas(float dt,bool publish)', 'channels'),
    ('CrewTerrain', 'void Tick(float dt,bool publish)', 'terrain'),
    ('CrewHost', 'void PublishFacts(CrewFacts facts,double now)', 'facts'),
]
NAMES = ['other'] + [name for _, _, name in SCOPES]


def instrument(runtime):
    for index, (file, signature, _) in enumerate(SCOPES, 1):
        path = runtime / (file + '.cs')
        source = path.read_text()
        if source.count(signature) != 1:
            raise RuntimeError(f'Check {file} {signature}')
        at = source.index('{', source.index(signature)) + 1
        path.write_text(source[:at] + f'\n            using var phaseTimer=new TickPhase({index});' + source[at:])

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
