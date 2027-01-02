using System;
using System.Collections.Generic;
using System.IO;
using Unity.Mathematics;

namespace Heliopause
{
    // Belts and great rocks have no mark until a scan near them finds them.
    // Needs no engine. Tools/Tests/Logic runs it.
    public static class RockFindChecks
    {
        const int Moon=OceanWorld.PlanetCount;

        // On the plane of the belt, or metres beside it, over one bearing.
        static double3 Over(DebrisField.Belt belt,double bearing,double altitude,double aside=0) =>
            (belt.Apex*Math.Cos(bearing)+belt.Along*Math.Sin(bearing))*(OceanWorld.RadiusOf(belt.World)+altitude)+belt.Pole*aside;

        static List<int> Scan(RockFinds finds,int world,double3 ship,double epoch)
        {
            var hits=new List<int>();
            RockFinds.Scan(world,ship,epoch,hits);
            foreach(int id in hits) finds.Add(id);
            return hits;
        }

        internal static void Marks(Action<bool,string> check)
        {
            var belt=DebrisField.Belts[1];
            const double now=324.2;
            var finds=new RockFinds();
            var near=Over(belt,1,52000);
            check(finds.Mark(Moon,near,now)==null,"no scan, no mark 8 km below the belt");
            check(finds.Mark(Moon,Over(belt,1,60000),now)==null,"no scan, no mark among the rocks");

            // Shot 0212: 37.6 km up and 22.4 km below the belt.
            foreach(var (ship,where) in new[]{
                (Over(belt,1,37630),"from the height of shot 0212"),
                (Over(belt,1,45000),"from the orbit of arrival"),
                (Over(belt,1,60000,20000),"at its height but 20 km beside it") })
            {
                check(Scan(finds,Moon,ship,now).Count==0,"a scan finds nothing "+where);
                check(finds.Mark(Moon,ship,now)==null && finds.Mark(Moon,near,now)==null,"and marks nothing "+where);
            }
            check(Scan(finds,0,near,now).Count==0,"the belt of Cinder is not found over Vesper");

            check(Scan(finds,Moon,near,now).Contains(RockFinds.Belt(1)),"a scan 8 km below finds the belt");
            var mark=finds.Mark(Moon,near,now);
            check(mark is { great:false } m && Math.Abs(math.distance(m.at,near)-8000)<1,"the belt is marked 8 km away");
            check(finds.Mark(Moon,Over(belt,1,37630),now)==null,"its mark goes out of reach");
            check(finds.Mark(Moon,Over(belt,2,50000),now) is { great:false },"and is back within reach, anywhere along the belt");
            check(finds.Mark(1,near,now)==null,"no mark on another world");

            // From inside, each great rock has to be found itself.
            var fresh=new RockFinds();
            fresh.Add(RockFinds.Belt(1));
            for(int i=0;i<200;i++)
            {
                double bearing=i*Math.PI/100,epoch=now+i*977;
                var inside=Over(belt,bearing,60000);
                var one=new RockFinds();
                one.Add(RockFinds.Belt(1));
                check(one.Mark(Moon,inside,epoch)==null,"a great rock nobody scanned has no mark");
                check(Scan(one,Moon,inside,epoch).Exists(id=>id>RockFinds.Belt(1)),"a scan inside the belt always finds a great rock");
                check(one.Mark(Moon,inside,epoch) is { great:true } rock && math.distance(rock.at,inside)<=RockFinds.Reach,"and marks it within reach");
            }

            // Ochre's belt has no great rocks but the same rule.
            var ochre=DebrisField.Belts[0];
            var far=Over(ochre,2,145000);
            var close=Over(ochre,2,101000);
            check(Scan(fresh,1,far,now).Count==0 && fresh.Mark(1,far,now)==null,"Ochre's belt is not found from the orbit of arrival");
            check(Scan(fresh,1,close,now).Count==1 && fresh.Mark(1,close,now) is { great:false },"Ochre's belt is found 11 km below");
        }

        internal static void Kept(Action<bool,string> check)
        {
            var belt=DebrisField.Belts[1];
            var near=Over(belt,1,57000);
            var finds=new RockFinds();
            finds.Load(null);
            check(finds.Save().Length==0,"a journey from before has no finds");
            finds.Load(new[]{-1,1,999,1211,5000,int.MaxValue});
            check(finds.Save().Length==0,"numbers that name nothing are left out");
            Scan(finds,Moon,near,0);
            var saved=finds.Save();
            check(saved.Length>=2,"belt and rock are written down");
            var later=new RockFinds();
            later.Load(saved);
            check(later.Mark(Moon,near,0).Equals(finds.Mark(Moon,near,0)) && later.Mark(Moon,near,0)!=null,"the mark is the same after loading");

            static BinaryReader Packet(byte[] bytes) => new(new MemoryStream(bytes));
            check(!CrewRocks.Read(Packet(CrewRocks.Encode(Array.Empty<int>())),out _),"an empty message is refused");
            check(!CrewRocks.Read(Packet(CrewRocks.Encode(new[]{RockFinds.Belt(1),1500})),out _),"a rock that does not exist is refused");
            var longer=CrewRocks.Encode(saved);
            Array.Resize(ref longer,longer.Length+1);
            check(!CrewRocks.Read(Packet(longer),out _),"a message with a tail is refused");
            check(!CrewRocks.Plausible(RockFinds.Belt(1),Moon,37630) && !CrewRocks.Plausible(RockFinds.Belt(1),1,60000),
                "the host refuses finds from too low or from another world");
            check(Array.TrueForAll(saved,id=>CrewRocks.Plausible(id,Moon,57000)),"the host accepts a scan from nearby");
            check(CrewRocks.Read(Packet(CrewRocks.Encode(saved)),out var heard),"a guest reads what the host sends");
            var guest=new RockFinds();
            guest.Load(heard);
            check(guest.Mark(Moon,near,0).Equals(finds.Mark(Moon,near,0)),"a guest has the same mark");
        }
    }
}
