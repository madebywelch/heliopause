using System.Text;

namespace Heliopause
{
    // What one link carries, by message. Plain integers on the game thread.
    // Nothing here may hold a name, an address or a secret.
    internal sealed class CrewMeter
    {
        // Message kinds first, then the replica channels in wire order.
        internal const int Channels=16,Slots=48;
        internal readonly long[] In=new long[Slots],Out=new long[Slots];
        internal readonly int[] CountIn=new int[Slots],CountOut=new int[Slots];
        // Well formed records that were late, elsewhere or in disagreement.
        internal int Ignored;
        // Requests answered with anything but done.
        internal int Refused;
        // Stream samples withheld from a peer that had stopped reading.
        internal int Withheld;
        internal float KilobytesPerSecond { get; private set; }
        long total;
        double since;

        const int Prefix=4;
        internal void Sent(int slot,int bytes) { Out[slot]+=bytes+Prefix; CountOut[slot]++; total+=bytes+Prefix; }
        internal void Received(int slot,int bytes) { In[slot]+=bytes+Prefix; CountIn[slot]++; total+=bytes+Prefix; }

        internal void Tick(double now)
        {
            if(now-since<1) return;
            KilobytesPerSecond=since>0?(float)(total/(1000*(now-since))):0;
            since=now;
            total=0;
        }

        internal string Report(System.Func<int,string> name)
        {
            var text=new StringBuilder();
            for(int i=0;i<Slots;i++)
                if(CountIn[i]+CountOut[i]!=0)
                    text.Append($" {name(i)}={In[i]}/{CountIn[i]}/{Out[i]}/{CountOut[i]}");
            return text.ToString();
        }
    }
}
