using System;
using System.IO;

namespace Heliopause
{
    // The calendar supplies the shift, path and member. A new observer
    // cannot reconstruct a scare which started out of sight.
    internal sealed partial class HearthField
    {
        // Herd frames begin with a world number. Keepers share Lumen with grazers.
        internal const byte AlarmTag=byte.MaxValue;

        // A full sample also names quiet sites, so an observer can clear
        // a previous alarm without replaying an arrival, sound or drop.
        internal bool WriteAlarms(BinaryWriter w,bool whole,double now)
        {
            bool wrote=false;
            for(int i=0;i<Active;i++)
            {
                var h=homes[i];
                if(h.distance>=205 || h.heat<=0) continue;
                int mask=0;
                for(int k=0;k<8;k++)
                {
                    ref var t=ref h.outings[k];
                    if(t.mode>0 && now>=t.time && now-t.time<CrewWildlife.Fresh) mask|=1<<k;
                }
                if(!whole && mask==0) continue;
                if(!wrote)
                {
                    w.Write(AlarmTag);
                    w.Write(seed);
                    w.Write(now);
                    wrote=true;
                }
                w.Write(h.site.Seed);
                w.Write((byte)mask);
                for(int k=0;k<8;k++)
                {
                    if((mask&(1<<k))==0) continue;
                    ref var t=ref h.outings[k];
                    w.Write((byte)(t.member | t.mode<<4 | (t.loaded?64:0)));
                    w.Write(t.watched);
                    float age=Math.Max(0,(float)(now-t.still));
                    w.Write(age);
                    if(t.mode!=2) continue;
                    w.Write(t.retreat);
                    w.Write(Math.Clamp((float)(now-t.alarmed),0,age));
                }
            }
            return wrote;
        }

        // A host relays streams for other worlds. Validate the entire sample,
        // including sites outside the local survey, before changing any outing.
        internal static Verdict ReadAlarms(BinaryReader r,HearthField field,double now)
        {
            uint worldSeed=r.ReadUInt32();
            double sent=r.ReadDouble();
            if(!(sent is >=0 and <=1e10)) return Verdict.Malformed;
            Span<uint> sites=stackalloc uint[2];
            Span<Outing> trips=stackalloc Outing[16];
            trips.Clear();
            int count=0;
            while(r.BaseStream.Position<r.BaseStream.Length)
            {
                if(count==sites.Length) return Verdict.Malformed;
                sites[count]=r.ReadUInt32();
                if(count>0 && sites[0]==sites[1]) return Verdict.Malformed;
                int mask=r.ReadByte(),members=0;
                for(int k=0;k<8;k++)
                {
                    if((mask&(1<<k))==0) continue;
                    int flags=r.ReadByte();
                    ref var t=ref trips[count*8+k];
                    t.member=flags&15;
                    t.mode=(flags>>4)&3;
                    t.loaded=(flags&64)!=0;
                    t.watched=r.ReadSingle();
                    float since=r.ReadSingle();
                    if(flags>=128 || t.member>=14 || (members&(1<<t.member))!=0 || t.mode==0 ||
                        !(t.watched is >=-1.1f and <=61) || !(since is >=0 and <=1801)) return Verdict.Malformed;
                    members|=1<<t.member;
                    t.still=Math.Min(now,sent-since);
                    t.time=Math.Min(sent,now);
                    if(t.mode!=2) continue;
                    t.retreat=r.ReadSingle();
                    float elapsed=r.ReadSingle();
                    if(!(t.retreat is >=-1.1f and <=61) || !(elapsed>=0 && elapsed<=since)) return Verdict.Malformed;
                    t.alarmed=Math.Min(now,sent-elapsed);
                }
                count++;
            }
            if(count==0) return Verdict.Malformed;
            if(field==null || worldSeed!=field.seed || Math.Abs(now-sent)>=CrewWildlife.Fresh) return Verdict.Ignored;
            bool applied=false;
            for(int i=0;i<field.Active;i++)
            {
                var h=field.homes[i];
                int index=sites[..count].IndexOf(h.site.Seed);
                if(index<0 || sent<=h.lastSample) continue;
                h.lastSample=sent;
                applied=true;
                for(int k=0;k<8;k++)
                {
                    ref var trip=ref h.outings[k];
                    var next=trips[index*8+k];
                    if(next.mode==0 && trip.mode==0) continue;
                    // Keep local easing within an alarm. A new observer can be
                    // tens of metres from the real worker, so join it now.
                    if(next.mode==trip.mode && next.member==trip.member &&
                        (next.mode!=2 || Math.Abs(next.alarmed-trip.alarmed)<.01))
                    {
                        // The step limiter measures from the last local frame.
                        // A packet stamp here would erase part of every stride.
                        next.time=trip.time;
                        next.last=trip.last;
                        next.heading=trip.heading;
                        next.active=trip.active;
                    }
                    trip=next;
                }
            }
            return applied?Verdict.Applied:Verdict.Ignored;
        }
    }
}
