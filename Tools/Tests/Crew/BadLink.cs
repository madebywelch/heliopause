using System;
using System.Collections.Generic;

namespace Heliopause
{
    // A bad network in memory, on virtual time and a fixed seed. The same run
    // gives the same losses, so a failure can be stepped through. It carries
    // whole packets. badlink.py does the same to the byte stream of real players.
    internal sealed class BadLink
    {
        internal struct Weather
        {
            internal double Delay,Jitter,Loss,Repeat;
            // TCP hides loss. The packet and everything behind it arrive late.
            internal bool Ordered;
            internal double Retry;
        }

        internal Weather Now;
        internal bool Down;
        internal long Bytes;
        internal int Packets,Lost;
        readonly System.Random random;
        readonly List<(double at,long order,byte[] data)> flying=new();
        double last;
        long order;

        internal BadLink(int seed,Weather weather) { random=new(seed); Now=weather; }

        internal void Send(double now,ReadOnlySpan<byte> packet)
        {
            Bytes+=packet.Length;
            Packets++;
            if(Down) { Lost++; return; }
            double at=now+Now.Delay+Now.Jitter*random.NextDouble();
            bool lost=random.NextDouble()<Now.Loss;
            if(Now.Ordered)
            {
                if(lost) { Lost++; at+=Now.Retry; }
                at=last=Math.Max(last,at);
            }
            else if(lost) { Lost++; return; }
            var copy=packet.ToArray();
            flying.Add((at,order++,copy));
            if(!Now.Ordered && random.NextDouble()<Now.Repeat) flying.Add((at+Now.Jitter*random.NextDouble(),order++,copy));
        }

        internal bool Receive(double now,out byte[] packet)
        {
            int next=-1;
            for(int i=0;i<flying.Count;i++)
                if(flying[i].at<=now && (next<0 || flying[i].at<flying[next].at ||
                    flying[i].at==flying[next].at && flying[i].order<flying[next].order)) next=i;
            packet=next<0?null:flying[next].data;
            if(next>=0) flying.RemoveAt(next);
            return next>=0;
        }

        // The connection died. Whatever was in flight died with it.
        internal void Cut() { flying.Clear(); last=0; }
    }
}
