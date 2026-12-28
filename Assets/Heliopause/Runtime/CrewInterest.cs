using System;
using System.Collections.Generic;
using Unity.Mathematics;

namespace Heliopause
{
    // Who hears about whom, and how often. A person's cost must follow from who
    // is near them, never from how many are in the session. Closeness is how
    // large something looks: a ship counts from twelve times as far as a suit.
    // It knows only the poses it is given, so a process without a screen can
    // run it for people it never draws.
    internal sealed class CrewInterest
    {
        internal enum Ring : byte { Close, Near, Middle, Far, Away }
        // Seconds between two samples of a pilot in each ring. The nearest few
        // of the first ring get every send.
        static readonly float[] Every={ .13f,.2f,1,5,15 };
        const float Ship=12;
        internal const float Rebuild=.5f;
        internal const int Nearest=8, Closest=32, Nearby=128, Drawn=512;
        const double CloseRange=60, NearRange=250;
        // Ships are drawn this far from the eye.
        internal const float Sight=2200;

        struct Person
        {
            internal int Peer,Aboard,World;
            internal bool Placed,Outside,Down;
            internal double3 Feet,Hull;
        }

        Person[] people=new Person[16];
        readonly Dictionary<int,int> index=new();
        int count;

        // Metres from the middle of the planet, so that no pole is special and
        // a distance is one subtraction.
        static double3 Centred(in Place p)
        {
            double r=OceanWorld.RadiusOf(p.World)+p.Level,cos=Math.Cos(p.Latitude);
            return new(r*Math.Sin(p.Latitude),r*cos*Math.Cos(p.Longitude),r*cos*Math.Sin(p.Longitude));
        }

        internal void Clear() { count=0; index.Clear(); }

        // Once per round, everybody. A deck gives the place of whoever is on it.
        internal void Add(CrewPilot pilot,CrewPilot deck)
        {
            if(count==people.Length) Array.Resize(ref people,2*count);
            index[pilot.Peer]=count;
            ref var p=ref people[count++];
            p=new Person { Peer=pilot.Peer,Aboard=pilot.Aboard,World=-1 };
            if(deck==null || !pilot.Heard || !pilot.Frame.Stands(deck.Frame,out var feet)) return;
            p.World=feet.World;
            p.Feet=Centred(feet);
            p.Outside=pilot.Frame.Outside;
            p.Down=!deck.Frame.Orbit && !deck.Frame.Lost && !pilot.Away;
            // Their own ship may have been left on another planet.
            p.Hull=CrewCoordinates.Valid(pilot.Frame) && pilot.Frame.World==feet.World ? Centred(Place.Of(pilot.Frame)) : p.Feet;
            p.Placed=true;
        }

        // Metres between two people, or infinity on different planets.
        internal double Apart(int a,int b) =>
            index.TryGetValue(a,out int i) && index.TryGetValue(b,out int j) && people[i].Placed && people[j].Placed && people[i].World==people[j].World ?
                math.distance(people[i].Feet,people[j].Feet) : double.PositiveInfinity;

        // On or low over a planet, where there are animals to share, and there
        // to share them.
        internal bool Down(int peer) => index.TryGetValue(peer,out int i) && people[i].Placed && people[i].Down;

        // The lowest number within reach of someone, their own if alone.
        internal int Lowest(int peer,double radius)
        {
            if(!Down(peer)) return -1;
            ref var me=ref people[index[peer]];
            int lowest=peer;
            for(int i=0;i<count;i++)
            {
                ref var p=ref people[i];
                if(p.Peer<lowest && p.Down && p.World==me.World && math.distancesq(p.Feet,me.Feet)<radius*radius) lowest=p.Peer;
            }
            return lowest;
        }

        // One listener's list, nearest first.
        internal sealed class List
        {
            internal readonly System.Collections.Generic.List<CrewSnapshots.Interest> Pilots=new();
            // Changes with every new list, for whoever keeps notes beside it.
            internal int Version;
            internal double Due=double.NegativeInfinity;
            internal int Aboard=-1,World=-2;
            internal float[] Look=new float[16];
            internal int[] Who=new int[16];
        }

        // At once after boarding or a new planet, otherwise twice a second.
        internal bool Stale(List list,int reader,double now) => now>=list.Due ||
            index.TryGetValue(reader,out int i) && (people[i].Aboard!=list.Aboard || people[i].World!=list.World);

        internal void Make(List list,int reader,double now)
        {
            list.Pilots.Clear();
            list.Version++;
            if(!index.TryGetValue(reader,out int me)) return;
            ref var eye=ref people[me];
            // Not everybody in the same round.
            list.Due=now+Rebuild*(.8+(reader&7)*.05);
            list.Aboard=eye.Aboard;
            list.World=eye.World;
            if(list.Look.Length<count) { list.Look=new float[2*count]; list.Who=new int[2*count]; }
            bool Aboard(in Person p,in Person e) => p.Aboard==e.Aboard || p.Peer==e.Aboard;
            int n=0;
            for(int i=0;i<count;i++)
            {
                if(i==me) continue;
                ref var p=ref people[i];
                float look=float.PositiveInfinity;
                if(Aboard(p,eye)) look=-1;
                else if(p.Placed && eye.Placed && p.World==eye.World)
                {
                    look=(float)math.distance(eye.Feet,p.Hull)/Ship;
                    // Whoever sits inside is hidden by the ship.
                    if(p.Outside) look=Math.Min(look,(float)math.distance(eye.Feet,p.Feet));
                }
                list.Look[n]=look;
                list.Who[n++]=i;
            }
            Array.Sort(list.Look,list.Who,0,n);
            for(int k=0;k<n;k++)
            {
                ref var p=ref people[list.Who[k]];
                float look=list.Look[k];
                bool aboard=look<0;
                double metres=float.IsPositiveInfinity(look) ? look : aboard ? 0 : Math.Min(math.distance(eye.Feet,p.Hull),math.distance(eye.Feet,p.Feet));
                var ring=aboard || k<Closest && look<=CloseRange ? Ring.Close :
                    k<Closest+Nearby && look<=NearRange && metres<Sight ? Ring.Near :
                    k<Drawn && metres<Sight ? Ring.Middle :
                    double.IsPositiveInfinity(metres) ? Ring.Away : Ring.Far;
                float every=aboard || ring==Ring.Close && k<Nearest ? 0 : Every[(int)ring];
                list.Pilots.Add(new() { Pilot=p.Peer,Every=every,Metres=(float)metres,Aboard=aboard });
            }
        }
    }
}
