using System;
using System.Collections.Generic;
using UnityEngine;
using static UnityEngine.Mathf;

namespace Heliopause
{
    // How much of a sound in the open air reaches each room of a home. It takes
    // the loudest way in, through panels and shut doors or round open ones.
    // Losses are in decibels, kept apart by what caused them, because a panel
    // takes the treble and an opening hardly does.
    internal sealed class HomeHearing
    {
        // A ship or a surf stands beside a home, not above it. What comes over
        // the roof or under the deck has to bend first.
        const float Bend=12;

        // A door leaks round its leaves and a pane is thin. Bare panels are the
        // best there is, so the first room with a door is the loud one.
        static float Stops(HomeKind kind) => kind switch
        {
            HomeKind.Wall or HomeKind.Deck or HomeKind.Roof=>33, HomeKind.Window=>22, HomeKind.Door=>21,
            HomeKind.FieldWall or HomeKind.FieldFloor or HomeKind.FieldRoof=>15, HomeKind.FieldDoor=>14, _=>0
        };

        struct Opening { internal ushort Key; internal int A, B; internal float Aperture; }
        struct Edge { internal int From, To, Door; internal float Solid, Open; }

        // Node 0 is the open air and then come the rooms. Each door adds two, for
        // what has just come through it into the room on either side.
        readonly Dictionary<ushort,int> rooms=new(), doors=new();
        Opening[] openings=Array.Empty<Opening>();
        Edge[] edges=Array.Empty<Edge>();
        int[] first=Array.Empty<int>(), queue=Array.Empty<int>();
        float[] solid=Array.Empty<float>(), open=Array.Empty<float>();
        bool[] waiting=Array.Empty<bool>();
        bool stale;
        internal int Solved { get; private set; }

        int Through(int door,int side) => rooms.Count+1+2*door+side;

        // Only a change of plan comes here.
        internal void Follow(HomeSite site)
        {
            rooms.Clear();
            foreach(var room in site.Rooms) rooms[room.Id]=rooms.Count+1;
            int At(ushort cell) => site.Cells.TryGetValue(cell,out var room)?rooms[room.Id]:0;

            var found=new List<Opening>();
            foreach(var part in site.Parts.Values)
            {
                if(!HomeShape.Doorway(part.Kind)) continue;
                int a=HomeShape.Beside(part.Key,0,out var cell)?At(cell):0, b=HomeShape.Beside(part.Key,1,out cell)?At(cell):0;
                if(a==b) continue;
                float ajar=doors.TryGetValue(part.Key,out int old)?openings[old].Aperture:0;
                found.Add(new Opening { Key=part.Key, A=a, B=b, Aperture=ajar });
            }
            openings=found.ToArray();
            doors.Clear();
            for(int i=0;i<openings.Length;i++) doors[openings[i].Key]=i;

            // The thinnest panel between two rooms, or a room and the open air.
            var panels=new Dictionary<(int from,int to),(float loss,ushort key)>();
            foreach(var pair in site.Cells)
            {
                int room=rooms[pair.Value.Id];
                void Panel(ushort key,int other,float bend)
                {
                    if(other==room || !site.Parts.TryGetValue(key,out var part)) return;
                    float loss=Stops(part.Kind)+(other==0?bend:0);
                    if(!panels.TryGetValue((other,room),out var best) || loss<best.loss) panels[(other,room)]=(loss,key);
                }
                for(int side=0;side<4;side++)
                    Panel(HomeShape.Edge(pair.Key,side,HomeShape.Storey(pair.Key)),HomeShape.Next(pair.Key,side,out var next)?At(next):0,0);
                int storey=HomeShape.Storey(pair.Key);
                Panel(pair.Key,storey>0?At((ushort)(pair.Key-(1<<10))):0,Bend);
                if(storey+1<HomeShape.Storeys) { var above=(ushort)(pair.Key+(1<<10)); Panel(above,At(above),Bend); }
            }

            var ways=new List<Edge>();
            // Into a room that sound leaves again, from its air and from each of its doors.
            void From(int room,Vector3 to,int target,int door,float loss)
            {
                ways.Add(new Edge { From=room, To=target, Door=door, Solid=loss });
                if(room==0) return;
                for(int i=0;i<openings.Length;i++)
                    if(i!=door && (openings[i].A==room || openings[i].B==room))
                        ways.Add(new Edge { From=Through(i,openings[i].A==room?0:1), To=target, Door=door, Solid=loss, Open=Spread(openings[i].Key,to) });
            }
            foreach(var panel in panels) From(panel.Key.from,Middle(panel.Value.key),panel.Key.to,-1,panel.Value.loss);
            for(int i=0;i<openings.Length;i++)
            {
                var door=openings[i];
                if(door.A!=0) From(door.B,Middle(door.Key),Through(i,0),i,0);
                if(door.B!=0) From(door.A,Middle(door.Key),Through(i,1),i,0);
            }
            ways.Sort((x,y)=>x.From.CompareTo(y.From));
            edges=ways.ToArray();
            int nodes=rooms.Count+1+2*openings.Length;
            first=new int[nodes+1];
            foreach(var way in edges) first[way.From+1]++;
            for(int i=0;i<nodes;i++) first[i+1]+=first[i];
            queue=new int[nodes];
            waiting=new bool[nodes];
            solid=new float[nodes];
            open=new float[nodes];
            stale=true;
        }

        internal void Swing(ushort door,float aperture)
        {
            if(!doors.TryGetValue(door,out int i) || openings[i].Aperture==aperture) return;
            openings[i].Aperture=aperture;
            stale=true;
        }

        static Vector3 Middle(ushort key) => HomeShape.Centre(key)+(HomeShape.Slot(key)==HomeShape.Floor?default:Vector3.up*1.05f);

        // An open door is a new source in the wall. It fades into the room from
        // the nearest edge of the opening, so nothing jumps on the sill.
        static float Spread(ushort door,Vector3 to)
        {
            var gap=to-Middle(door);
            bool west=HomeShape.Slot(door)==HomeShape.West;
            float wide=Max(0,Abs(west?gap.z:gap.x)-.5f), high=Max(0,Abs(gap.y)-1.05f), deep=west?gap.x:gap.z;
            return -Decibel(.20f+.80f/(1+.32f*(wide*wide+high*high+deep*deep)));
        }
        static float Decibel(float gain) => 20*Log10(gain);

        void Solve()
        {
            stale=false;
            Solved++;
            Array.Fill(solid,float.PositiveInfinity);
            Array.Fill(open,0);
            solid[0]=0;
            int head=0, count=1;
            queue[0]=0;
            waiting[0]=true;
            while(count>0)
            {
                int node=queue[head];
                head=(head+1)%queue.Length;
                count--;
                waiting[node]=false;
                for(int i=first[node];i<first[node+1];i++)
                {
                    ref readonly var way=ref edges[i];
                    float walls=solid[node]+way.Solid, air=open[node]+way.Open;
                    if(way.Door>=0)
                    {
                        // The first crack passes little and still sounds shut.
                        float ajar=openings[way.Door].Aperture;
                        if(ajar<=0) continue;
                        float loss=-Decibel(Min(1,ajar));
                        walls+=loss*(1-ajar);
                        air+=loss*ajar;
                    }
                    if(walls+air>=solid[way.To]+open[way.To]-1e-3f) continue;
                    (solid[way.To],open[way.To])=(walls,air);
                    if(waiting[way.To]) continue;
                    waiting[way.To]=true;
                    queue[(head+count++)%queue.Length]=way.To;
                }
            }
        }

        // What an ear at this place in a room has lost, in the axes of the site.
        internal void At(ushort room,Vector3 ear,out float walls,out float air)
        {
            walls=air=0;
            if(!rooms.TryGetValue(room,out int here)) return;
            if(stale) Solve();
            (walls,air)=(solid[here],open[here]);
            for(int i=0;i<openings.Length;i++)
            {
                int side=openings[i].A==here?0:openings[i].B==here?1:-1;
                if(side<0) continue;
                int node=Through(i,side);
                if(!(solid[node]+open[node]<walls+air)) continue;
                float far=open[node]+Spread(openings[i].Key,ear);
                if(solid[node]+far<walls+air) (walls,air)=(solid[node],far);
            }
        }
    }
}
