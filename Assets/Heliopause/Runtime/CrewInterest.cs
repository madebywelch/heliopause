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
        // Sampling moving hulls every eight sends keeps even the last ship
        // in a crowd inside the one second of full-speed playback.
        const float Flight=8f/15;

        struct Person
        {
            internal int Peer,Aboard,World,NextDeck,NextFeet,NextHull;
            internal bool Placed,Outside,Down;
            internal double3 Feet,Hull;
            internal float Speed,DeckSpeed;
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

        // Build once on the first request after a survey. Other surveys (for
        // example for wildlife authority) never need the spatial index.
        readonly Dictionary<int4,int> cells=new();
        readonly Dictionary<int,int> decks=new();
        bool ready;
        float[] look=new float[16];
        int[] who=new int[16];

        static int3 Cell(double3 position) => (int3)math.floor(position/(2*Sight));

        void Build()
        {
            cells.Clear();
            decks.Clear();
            // Zero ends a chain. Positive entries point to feet, negative to hulls.
            for(int i=count-1;i>=0;i--)
            {
                ref var p=ref people[i];
                decks.TryGetValue(p.Aboard,out p.NextDeck);
                decks[p.Aboard]=i+1;
                if(!p.Placed) continue;
                var feet=new int4(Cell(p.Feet),p.World);
                cells.TryGetValue(feet,out p.NextFeet);
                cells[feet]=i+1;
                var hull=new int4(Cell(p.Hull),p.World);
                if(hull.Equals(feet)) continue;
                cells.TryGetValue(hull,out p.NextHull);
                cells[hull]=-i-1;
            }
            ready=true;
        }

        internal void Clear() { count=0; index.Clear(); ready=false; }

        // Once per round, everybody. A deck gives the place of whoever is on it.
        internal void Add(CrewPilot pilot,CrewPilot deck)
        {
            ready=false;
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
            p.Speed=pilot.Frame.Velocity.magnitude*pilot.Frame.Warp;
            p.DeckSpeed=pilot.Frame.Grounded ? 0 : deck.Frame.Velocity.magnitude*deck.Frame.Warp;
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
            internal readonly HashSet<int> Local=new();
            internal CrewInterest Survey;
            internal double3 Eye;
            internal float Speed;

            // Only for rebuilding a link's delivery records. Distant pilots
            // share roster order and never enter the listener's proximity sort.
            internal void Gather(System.Collections.Generic.List<CrewSnapshots.Interest> all,bool motion=false)
            {
                all.Clear();
                all.AddRange(Pilots);
                if(Survey==null) return;
                for(int i=0;i<Survey.count;i++)
                {
                    ref var p=ref Survey.people[i];
                    if(Local.Contains(p.Peer)) continue;
                    var ring=p.Placed && World==p.World ? Ring.Far : Ring.Away;
                    float every=Every[(int)ring];
                    if(motion && ring==Ring.Far)
                    {
                        // Allow a list rebuild, one sample and transit before
                        // either ship crosses the draw limit. Leave room for
                        // camera offset and acceleration. Bound warp traffic.
                        double reach=Sight+Math.Min(Sight,50+1.5*(Speed+p.Speed));
                        if(math.distancesq(Eye,p.Hull)<=reach*reach) every=Flight;
                    }
                    all.Add(new() { Pilot=p.Peer,Every=every,Metres=float.PositiveInfinity });
                }
            }
        }

        // At once after boarding or a new planet, otherwise twice a second.
        internal bool Stale(List list,int reader,double now) => now>=list.Due ||
            index.TryGetValue(reader,out int i) && (people[i].Aboard!=list.Aboard || people[i].World!=list.World);

        internal void Make(List list,int reader,double now)
        {
            list.Pilots.Clear();
            list.Local.Clear();
            list.Survey=null;
            list.Version++;
            if(!index.TryGetValue(reader,out int me)) return;
            ref var eye=ref people[me];
            // Not everybody in the same round.
            list.Due=now+Rebuild*(.8+(reader&7)*.05);
            list.Aboard=eye.Aboard;
            list.World=eye.World;
            list.Eye=eye.Feet;
            list.Speed=eye.DeckSpeed;
            if(!ready) Build();
            list.Survey=this;
            list.Local.Add(reader);
            int n=0;
            void Include(int i,float size)
            {
                if(!list.Local.Add(people[i].Peer)) return;
                if(n==look.Length) { Array.Resize(ref look,2*n); Array.Resize(ref who,2*n); }
                look[n]=size;
                who[n++]=i;
            }
            if(index.TryGetValue(eye.Aboard,out int captain)) Include(captain,-1);
            decks.TryGetValue(eye.Aboard,out int mate);
            while(mate!=0)
            {
                Include(mate-1,-1);
                mate=people[mate-1].NextDeck;
            }
            if(eye.Placed)
            {
                var low=Cell(eye.Feet-Sight);
                var high=Cell(eye.Feet+Sight);
                for(int x=low.x;x<=high.x;x++)
                for(int y=low.y;y<=high.y;y++)
                for(int z=low.z;z<=high.z;z++)
                {
                    cells.TryGetValue(new int4(x,y,z,eye.World),out int node);
                    while(node!=0)
                    {
                        int i=Math.Abs(node)-1;
                        ref var p=ref people[i];
                        node=node>0?p.NextFeet:p.NextHull;
                        double hull=math.distancesq(eye.Feet,p.Hull),feet=math.distancesq(eye.Feet,p.Feet);
                        if(Math.Min(hull,feet)>Sight*Sight) continue;
                        float size=(float)Math.Sqrt(hull)/Ship;
                        if(p.Outside) size=Math.Min(size,(float)Math.Sqrt(feet));
                        Include(i,size);
                    }
                }
            }
            Array.Sort(look,who,0,n);
            for(int k=0;k<n;k++)
            {
                ref var p=ref people[who[k]];
                float size=look[k];
                bool aboard=size<0;
                double metres=aboard ? 0 : Math.Min(math.distance(eye.Feet,p.Hull),math.distance(eye.Feet,p.Feet));
                var ring=aboard || k<Closest && size<=CloseRange ? Ring.Close :
                    k<Closest+Nearby && size<=NearRange && metres<=Sight ? Ring.Near :
                    k<Drawn && metres<=Sight ? Ring.Middle :
                    Ring.Far;
                float every=aboard || ring==Ring.Close && k<Nearest ? 0 : Every[(int)ring];
                if(ring==Ring.Middle && p.Speed>0)
                    every=size<=CloseRange ? Every[(int)Ring.Near] : Flight;
                list.Pilots.Add(new() { Pilot=p.Peer,Every=every,Metres=(float)metres,Aboard=aboard });
            }
        }
    }
}
