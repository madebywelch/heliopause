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
        // Keep a square of 200 in the fast rings. A pilot on foot can have a
        // stationary ship, which otherwise leaves their pose a second old.
        internal const int Nearest=8, Closest=32, Nearby=200-Closest, Drawn=512;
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
            // Add can extend a survey after a lookup. Clear starts over with
            // fresh Person records, so the roster size stamps both answers.
            internal int OwnerAt,Owner,AudienceAt;
            internal int NextAnimal,FirstFollower,NextFollower;
        }

        Person[] people=new Person[16];
        readonly Dictionary<int,int> index=new();
        int count,firstDown=-1;

        // Metres from the middle of the planet, so that no pole is special and
        // a distance is one subtraction.
        internal static double3 Centred(in Place p)
        {
            double r=OceanWorld.RadiusOf(p.World)+p.Level,cos=Math.Cos(p.Latitude);
            return new(r*Math.Sin(p.Latitude),r*cos*Math.Cos(p.Longitude),r*cos*Math.Sin(p.Longitude));
        }

        // Build once on the first request after a survey. Other surveys (for
        // example for wildlife authority) never need the spatial index. From
        // then on lists can be made on several threads: they only read it.
        readonly Dictionary<int4,int> cells=new();
        readonly Dictionary<int,int> decks=new();
        bool ready;

        // Room to sort in. Every thread that makes lists has its own.
        internal sealed class Sorter
        {
            internal float[] Look=new float[16];
            internal int[] Who=new int[16];
        }
        readonly Sorter own=new();

        // While the layout stays the same, a place in the survey means the same
        // pilot. Who changed planets is noted under the number of the survey
        // that saw it, and everybody else can only have moved about on theirs.
        internal int Layout { get; private set; }
        internal int Number { get; private set; }
        const int Noted=256;
        readonly System.Collections.Generic.List<(int peer,int world)> seats=new();
        readonly System.Collections.Generic.List<(int number,int place)> moves=new();

        void Seat()
        {
            Number++;
            bool same=seats.Count==count;
            for(int i=0;same && i<count;i++) same=seats[i].peer==people[i].Peer;
            if(!same)
            {
                seats.Clear();
                for(int i=0;i<count;i++) seats.Add((people[i].Peer,people[i].World));
            }
            else for(int i=0;i<count;i++)
            {
                if(seats[i].world==people[i].World) continue;
                seats[i]=(people[i].Peer,people[i].World);
                moves.Add((Number,i));
            }
            // Whoever has not read a full page of notes starts over as well.
            if(same && moves.Count<=Noted) return;
            moves.Clear();
            Layout++;
        }

        static int3 Cell(double3 position) => (int3)math.floor(position/(2*Sight));

        internal void Ready()
        {
            if(ready) return;
            Seat();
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

        internal void Clear() { count=0; firstDown=-1; animalsAt=0; index.Clear(); ready=false; }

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
            if(p.Down && (firstDown<0 || p.Peer<people[firstDown].Peer)) firstDown=count-1;
        }

        // The same deck and sight tests as Make, from the listener's feet.
        internal bool InSight(int reader,int peer)
        {
            if(!index.TryGetValue(reader,out int i) || !index.TryGetValue(peer,out int j)) return false;
            ref var eye=ref people[i];
            ref var p=ref people[j];
            return eye.Aboard==p.Peer || eye.Aboard==p.Aboard ||
                eye.Placed && p.Placed && eye.World==p.World &&
                Math.Min(math.distancesq(eye.Feet,p.Hull),math.distancesq(eye.Feet,p.Feet))<=Sight*Sight;
        }

        // Metres between two people, or infinity on different planets.
        internal double Apart(int a,int b) =>
            index.TryGetValue(a,out int i) && index.TryGetValue(b,out int j) && people[i].Placed && people[j].Placed && people[i].World==people[j].World ?
                math.distance(people[i].Feet,people[j].Feet) : double.PositiveInfinity;

        // On or low over a planet, where there are animals to share, and there
        // to share them.
        internal bool Down(int peer) => index.TryGetValue(peer,out int i) && people[i].Placed && people[i].Down;

        const double Herd=CrewWildlife.AuthorityRadius;

        // Animal reports use feet only. A box two radii wide touches at
        // most eight cells, including across the longitude seam.
        readonly Dictionary<int4,int> animals=new();
        int animalsAt;
        static int3 AnimalCell(double3 feet) => (int3)math.floor(feet/(2*Herd));

        AnimalNeighbours Neighbours(in Person me)
        {
            if(animalsAt!=count)
            {
                animals.Clear();
                for(int i=count-1;i>=0;i--)
                {
                    ref var p=ref people[i];
                    if(!p.Down) continue;
                    var key=new int4(AnimalCell(p.Feet),p.World);
                    animals.TryGetValue(key,out p.NextAnimal);
                    animals[key]=i+1;
                }
                animalsAt=count;
            }
            return new AnimalNeighbours(this,me);
        }

        struct AnimalNeighbours
        {
            readonly CrewInterest survey;
            readonly int3 low,high;
            readonly int world;
            int3 cell;
            int node;

            internal AnimalNeighbours(CrewInterest survey,in Person me)
            {
                this.survey=survey;
                world=me.World;
                low=AnimalCell(me.Feet-Herd);
                high=AnimalCell(me.Feet+Herd);
                cell=low;
                node=0;
            }

            internal int Next()
            {
                while(node==0)
                {
                    if(cell.z>high.z) return -1;
                    survey.animals.TryGetValue(new int4(cell,world),out node);
                    if(++cell.x<=high.x) continue;
                    cell.x=low.x;
                    if(++cell.y<=high.y) continue;
                    cell.y=low.y;
                    cell.z++;
                }
                int i=node-1;
                node=survey.people[i].NextAnimal;
                return i;
            }
        }

        // Try the lowest eligible ID first. On one square it wins
        // immediately, regardless of the order people joined in.
        void AnimalOwner(ref Person me)
        {
            if(me.OwnerAt==count) return;
            me.OwnerAt=count;
            me.Owner=me.Peer;
            ref var first=ref people[firstDown];
            if(first.Peer==me.Peer) return;
            if(first.World==me.World && math.distancesq(first.Feet,me.Feet)<Herd*Herd)
            {
                me.Owner=first.Peer;
                return;
            }
            var near=Neighbours(me);
            for(int i=near.Next();i>=0;i=near.Next())
            {
                ref var p=ref people[i];
                if(p.Peer<me.Owner && math.distancesq(p.Feet,me.Feet)<Herd*Herd) me.Owner=p.Peer;
            }
        }

        // Each listener has one direct owner, so one link suffices even
        // when a follower has listeners of its own. Zero ends the list.
        internal int AnimalFollowers(int peer)
        {
            if(!index.TryGetValue(peer,out int source) || !people[source].Down) return 0;
            ref var me=ref people[source];
            if(me.AudienceAt==count) return me.FirstFollower;
            me.AudienceAt=count;
            me.FirstFollower=0;
            var near=Neighbours(me);
            for(int i=near.Next();i>=0;i=near.Next())
            {
                ref var p=ref people[i];
                if(p.Peer<=peer || math.distancesq(p.Feet,me.Feet)>=Herd*Herd) continue;
                AnimalOwner(ref p);
                if(p.Owner!=peer) continue;
                p.NextFollower=me.FirstFollower;
                me.FirstFollower=i+1;
            }
            return me.FirstFollower;
        }

        internal int TakeFollower(ref int node)
        {
            ref var p=ref people[node-1];
            node=p.NextFollower;
            return p.Peer;
        }

        internal bool AnimalAudience(int peer) => AnimalFollowers(peer)!=0;

        // The lowest number within reach of someone, their own if alone.
        internal int Lowest(int peer,double radius)
        {
            if(!Down(peer)) return -1;
            ref var me=ref people[index[peer]];
            if(radius==Herd)
            {
                AnimalOwner(ref me);
                return me.Owner;
            }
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
            // Places in the survey, as its layout was: who is on this list, and
            // whose hull may soon be seen. The second can repeat the first.
            // Everybody else keeps their interval from one list to the next.
            internal int Layout=-1,Number;
            // Made from the survey as it is now. A link that could take nothing
            // for a while comes back to an older one.
            internal bool Current => Survey!=null && Number==Survey.Number;
            internal readonly System.Collections.Generic.List<int> Here=new(),Coming=new();
            internal int Others => Survey?.count ?? 0;
            // And who has changed planets since that survey.
            internal void Moved(int since,System.Collections.Generic.List<int> places)
            {
                var moves=Survey.moves;
                for(int i=moves.Count-1;i>=0 && moves[i].number>since;i--) places.Add(moves[i].place);
            }
            internal int Peer(int i) => Survey.people[i].Peer;

            static Ring DistantRing(int world,in Person p) => p.Placed && world==p.World ? Ring.Far : Ring.Away;

            // A distant arrival may have left again before the roster drained.
            internal bool Distant(int peer,out CrewSnapshots.Interest who)
            {
                who=default;
                if(Survey==null || !Survey.index.TryGetValue(peer,out int i)) return false;
                var ring=DistantRing(World,Survey.people[i]);
                who=new() { Pilot=peer,Every=Every[(int)ring],Metres=float.PositiveInfinity };
                return true;
            }

            // Only for rebuilding a link's delivery records. Distant pilots
            // Seconds between two poses of somebody who is not on this list,
            // or less than zero for those who are.
            internal float Distant(int i)
            {
                ref var p=ref Survey.people[i];
                if(Local.Contains(p.Peer)) return -1;
                if(!p.Placed || World!=p.World) return Every[(int)Ring.Away];
                // Allow a list rebuild, one sample and transit before
                // either ship crosses the draw limit. Leave room for
                // camera offset and acceleration. Bound warp traffic.
                double reach=Sight+Math.Min(Sight,50+1.5*(Speed+p.Speed));
                return math.distancesq(Eye,p.Hull)<=reach*reach ? Flight : Every[(int)Ring.Far];
            }

            // Only for rebuilding a link's fact records. Distant pilots
            // share roster order and never enter the listener's proximity sort.
            internal void Gather(System.Collections.Generic.List<CrewSnapshots.Interest> all)
            {
                all.Clear();
                all.AddRange(Pilots);
                if(Survey==null) return;
                for(int i=0;i<Survey.count;i++)
                {
                    ref var p=ref Survey.people[i];
                    if(Local.Contains(p.Peer)) continue;
                    var ring=p.Placed && World==p.World ? Ring.Far : Ring.Away;
                    all.Add(new() { Pilot=p.Peer,Every=Every[(int)ring],Metres=float.PositiveInfinity });
                }
            }
        }

        // At once after boarding or a new planet, otherwise twice a second.
        internal bool Stale(List list,int reader,double now) => now>=list.Due ||
            index.TryGetValue(reader,out int i) && (people[i].Aboard!=list.Aboard || people[i].World!=list.World);

        internal void Make(List list,int reader,double now)
        {
            Ready();
            Make(list,reader,now,own);
        }

        // Writes the list and the sorter, nothing else. Call Ready before.
        internal void Make(List list,int reader,double now,Sorter sorter)
        {
            list.Pilots.Clear();
            list.Local.Clear();
            list.Here.Clear();
            list.Coming.Clear();
            list.Survey=null;
            list.Layout=-1;
            list.Version++;
            if(!index.TryGetValue(reader,out int me)) return;
            ref var eye=ref people[me];
            // Everybody has a moment of their own in the half second. The
            // golden ratio spreads any set of numbers evenly, also right after
            // an arrival, when all lists are made at once.
            double moment=reader*.6180339887498949%1;
            list.Due=Rebuild*(Math.Floor(now/Rebuild-moment)+1+moment);
            list.Aboard=eye.Aboard;
            list.World=eye.World;
            list.Eye=eye.Feet;
            list.Speed=eye.DeckSpeed;
            list.Survey=this;
            list.Layout=Layout;
            list.Number=Number;
            list.Local.Add(reader);
            list.Here.Add(me);
            int n=0;
            void Include(int i,float size)
            {
                if(!list.Local.Add(people[i].Peer)) return;
                list.Here.Add(i);
                if(n==sorter.Look.Length) { Array.Resize(ref sorter.Look,2*n); Array.Resize(ref sorter.Who,2*n); }
                sorter.Look[n]=size;
                sorter.Who[n++]=i;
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
                // Twice as far as one can see, for hulls on their way here. Only
                // the cells in sight add to the list, in the same order as ever,
                // which decides between two at the same distance.
                var first=Cell(eye.Feet-Sight);
                var last=Cell(eye.Feet+Sight);
                var low=Cell(eye.Feet-2*Sight);
                var high=Cell(eye.Feet+2*Sight);
                for(int x=low.x;x<=high.x;x++)
                for(int y=low.y;y<=high.y;y++)
                for(int z=low.z;z<=high.z;z++)
                {
                    bool sight=x>=first.x && x<=last.x && y>=first.y && y<=last.y && z>=first.z && z<=last.z;
                    cells.TryGetValue(new int4(x,y,z,eye.World),out int node);
                    while(node!=0)
                    {
                        int i=Math.Abs(node)-1;
                        ref var p=ref people[i];
                        node=node>0?p.NextFeet:p.NextHull;
                        double hull=math.distancesq(eye.Feet,p.Hull),feet=math.distancesq(eye.Feet,p.Feet);
                        if(!sight || Math.Min(hull,feet)>Sight*Sight)
                        {
                            if(hull<=4d*Sight*Sight) list.Coming.Add(i);
                            continue;
                        }
                        float size=(float)Math.Sqrt(hull)/Ship;
                        if(p.Outside) size=Math.Min(size,(float)Math.Sqrt(feet));
                        Include(i,size);
                    }
                }
            }
            float[] look=sorter.Look;
            int[] who=sorter.Who;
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
