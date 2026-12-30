using System;
using System.Collections.Generic;
using System.Diagnostics;
using UnityEngine;

namespace Heliopause
{
    // What a room hears of the open air, on plans without a scene.
    public static partial class HomeChecks
    {
        static HomeSite Plan(Dictionary<ushort,HomePart> parts)
        {
            var site=new HomeSite();
            foreach(var p in parts) site.Parts[p.Key]=p.Value;
            HomeShape.Rooms(site.Parts,site.Rooms,site.Cells);
            return site;
        }

        // Rooms of two by two cells in a row to the north. Every wall between
        // them has a door, and so has the first towards the open air.
        static Dictionary<ushort,HomePart> Row(int rooms,HomeKind door=HomeKind.Door)
        {
            var parts=Box(2,2*rooms);
            for(int r=0;r<rooms;r++) for(int x=0;x<2;x++)
            {
                var key=K(x,2*r,2,HomeShape.South);
                parts[key]=new HomePart(key,x==0?door:HomeKind.Wall);
            }
            return parts;
        }
        static ushort Gate(int room) => K(0,2*room,2,HomeShape.South);
        static readonly Vector3 Ear=Vector3.up*1.65f;
        static Vector3 In(int room,float deep=3) => new Vector3(0,0,6*room-1.5f+deep)+Ear;

        static void Sounds()
        {
            float Lost(HomeHearing home,HomeSite site,Vector3 ear,out Hearing.Passage way)
            {
                float walls=0, air=0;
                if(site.RoomAt(ear) is HomeShape.Room room) home.At(room.Id,ear,out walls,out air);
                way=new Hearing.Passage(site.RoomAt(ear)!=null,walls,air);
                return walls+air;
            }
            HomeHearing Heard(HomeSite site) { var h=new HomeHearing(); h.Follow(site); return h; }

            var open=Hearing.Passage.Open;
            Check(open.Gain==1 && open.Rumble==1 && open.Cutoff>=22000 && !open.Indoors,"nobody loses anything in the open air");

            float Drive(float metres,bool chase=false) => EngineFeedback.Drive(metres,1,1,1,true,out _,chase);
            Check(Drive(4)>.85f && Drive(10)/Drive(30)>2 && Drive(30)/Drive(300)>9 && Drive(32,true)>.55f,
                $"an idling drive has {Drive(4):F2} beside it, {Drive(30):F2} at 30 m and {Drive(300):F3} at 300 m");

            var site=Plan(Row(3));
            Quiet(site.Rooms.Count==3,"three rooms in a row");
            var home=Heard(site);
            float shut=Lost(home,site,In(0),out var outer);
            Check(shut>=18 && outer.Cutoff<700,$"a shut door keeps {shut:F0} dB out and leaves what is below {outer.Cutoff:F0} Hz");
            float second=Lost(home,site,In(1),out var inner), third=Lost(home,site,In(2),out _);
            Check(second>=shut+10 && inner.Cutoff<260 && third>=shut,$"a room further in loses {second:F0} dB, its gain is {inner.Gain:F3}");
            Check(outer.Rumble>2.5f*outer.Gain && inner.Rumble<outer.Rumble,$"a jet close by still shakes the first room at {outer.Rumble:F2} and the second at {inner.Rumble:F2}");

            home.Swing(Gate(0),1);
            float beside=Lost(home,site,In(0,1),out var near), across=Lost(home,site,In(0,5),out _);
            Check(beside<=6 && near.Cutoff>15000,$"beside the open door only {beside:F1} dB are missing");
            Check(across>beside+4 && across<shut,$"across the room it is {across:F1} dB");
            float behind=Lost(home,site,In(1),out _);
            Check(behind>across+10,$"and behind the next door still {behind:F0} dB");
            home.Swing(Gate(1),1);
            Check(Lost(home,site,In(1,1),out _)<behind-12,"two open doors in a row let it through");
            home.Swing(Gate(1),0);

            float last=-1, most=0;
            for(int i=0;i<=42;i++)
            {
                home.Swing(Gate(0),1-i/42f);
                float now=Lost(home,site,In(0,1),out _);
                Quiet(now>=last-.001f,"a closing door never gets louder");
                if(i>0) most=Mathf.Max(most,now-last);
                last=now;
            }
            home.Swing(Gate(0),.5f);
            float half=Lost(home,site,In(0,1),out var ajar);
            Check(half>beside+4 && half<shut-6 && ajar.Cutoff<near.Cutoff && ajar.Cutoff>outer.Cutoff && last==shut && most<6,
                $"half open is {half:F1} dB, between {beside:F1} and {shut:F0}, and no sixtieth of a second takes more than {most:F1}");

            // Through both doors in steps of 10 cm, with every door open.
            for(int i=0;i<3;i++) home.Swing(Gate(i),1);
            float jump=0;
            last=0;
            for(float z=-2.5f;z<16;z+=.1f)
            {
                float now=Lost(home,site,new Vector3(0,0,z)+Ear,out _);
                jump=Mathf.Max(jump,Mathf.Abs(now-last));
                last=now;
            }
            Check(jump<1.5f,$"walking in through three doorways never jumps by more than {jump:F2} dB in 10 cm");

            // The same single room in cloth, in panels, and with a window.
            var hard=Row(1);
            var cloth=new Dictionary<ushort,HomePart>();
            foreach(var p in hard.Values) cloth[p.Key]=new HomePart(p.Key,p.Kind switch {
                HomeKind.Deck=>HomeKind.FieldFloor, HomeKind.Roof=>HomeKind.FieldRoof, HomeKind.Door=>HomeKind.FieldDoor, _=>HomeKind.FieldWall });
            var tent=Plan(cloth);
            float canvas=Lost(Heard(tent),tent,In(0),out var thin);
            Check(canvas<shut-4 && canvas>=12 && thin.Cutoff>2*outer.Cutoff,$"cloth keeps {canvas:F0} dB out where panels keep {shut:F0}");
            var pane=K(1,0,2,HomeShape.South);
            hard[Gate(0)]=new HomePart(Gate(0),HomeKind.Wall);
            var blind=Plan(hard);
            float solid=Lost(Heard(blind),blind,In(0),out _);
            hard[pane]=new HomePart(pane,HomeKind.Window);
            var lit=Plan(hard);
            float glass=Lost(Heard(lit),lit,In(0),out _);
            Check(solid>glass && glass>canvas,$"a window sits between, {glass:F0} dB against {solid:F0} for bare walls");

            // Nine rooms in a square. Only the one in the middle has no outer wall.
            var grid=Box(3,3);
            for(int x=0;x<3;x++) for(int z=0;z<3;z++)
            {
                if(x>0) grid[K(x,z,2,HomeShape.West)]=new HomePart(K(x,z,2,HomeShape.West),HomeKind.Wall);
                if(z>0) grid[K(x,z,2,HomeShape.South)]=new HomePart(K(x,z,2,HomeShape.South),HomeKind.Wall);
            }
            var block=Plan(grid);
            var cells=Heard(block);
            float corner=Lost(cells,block,Ear,out _), middle=Lost(cells,block,new Vector3(3,0,3)+Ear,out _);
            Check(block.Rooms.Count==9 && middle>=corner+10,$"the room in the middle of a house loses {middle:F0} dB, the one at the corner {corner:F0}");

            // Sixty rooms with a door in every wall between them.
            var wide=Box(6,10);
            for(int x=0;x<6;x++) for(int z=0;z<10;z++)
            {
                if(x>0) wide[K(x,z,2,HomeShape.West)]=new HomePart(K(x,z,2,HomeShape.West),HomeKind.Door);
                wide[K(x,z,2,HomeShape.South)]=new HomePart(K(x,z,2,HomeShape.South),HomeKind.Door);
            }
            var town=Plan(wide);
            var hall=new HomeHearing();
            var watch=Stopwatch.StartNew();
            hall.Follow(town);
            double built=watch.Elapsed.TotalMilliseconds;
            var doors=new List<ushort>();
            foreach(var p in town.Parts.Values) if(p.Kind==HomeKind.Door) doors.Add(p.Key);
            Quiet(town.Rooms.Count==60 && doors.Count==110,"sixty rooms and their doors");
            float sum=0;
            double Time(int frames,Func<int,float> aperture,out long bytes)
            {
                for(int i=0;i<200;i++) Frame(i);
                bytes=GC.GetAllocatedBytesForCurrentThread();
                watch.Restart();
                for(int i=0;i<frames;i++) Frame(i);
                double ms=watch.Elapsed.TotalMilliseconds/frames;
                bytes=GC.GetAllocatedBytesForCurrentThread()-bytes;
                return ms;
                void Frame(int i)
                {
                    float a=aperture(i);
                    for(int d=0;d<4;d++) hall.Swing(doors[d],a);
                    hall.At(town.Rooms[i%60].Id,In(0),out float walls,out float air);
                    sum+=walls+air;
                }
            }
            int before=hall.Solved;
            double still=Time(20000,_=>0,out long idle);
            Check(hall.Solved==before+1 && idle==0 && still<.02,$"sixty rooms cost {still*1000:F1} us a frame while nothing moves, and no memory");
            // A shared Studio can stall a round. Only timing gets a second chance.
            double moving=double.PositiveInfinity;
            long busy=0;
            for(int round=0;round<3;round++)
            {
                double elapsed=Time(5000,i=>.1f+.8f*(i%2),out long allocated);
                moving=Math.Min(moving,elapsed);
                busy+=allocated;
            }
            UnityEngine.Debug.Log($"HOME hearing: {still*1000:F1} us idle, {moving*1000:F1} us moving (best of three), {built:F1} ms to build the plan");
            Check(busy==0 && moving<.02,$"{moving*1000:F1} us while four doors swing (limit 20 us), {busy} bytes allocated across three rounds");
            Quiet(sum>0,"heard");
        }
    }
}
