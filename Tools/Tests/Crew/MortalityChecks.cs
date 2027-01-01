using System;
using System.IO;
using System.Collections.Generic;
using UnityEngine;

namespace Heliopause
{
    public sealed partial class TwoPilots
    {
        static void BusyPastures()
        {
            var bodies=new List<CrewMortality.Record>();
            var pats=new List<DungPat>();
            void Leave(int group,int id)
            {
                double east=group*1000;
                var body=new CrewMortality.Record();
                body.body.pose.East=east;
                if(bodies.Count==FaunaHistory.Capacity)
                    bodies.RemoveAt(FaunaHistory.Replace(bodies,CrewMortality.Area,CrewMortality.Area(body),renew:true));
                bodies.Add(body);
                if(!new DungPat{id=id,east=east,units=1}.Drop(pats))
                    throw new InvalidOperationException("no dung space for group "+group);
            }

            // A single crowded pasture already filled both histories.
            for(int i=1;i<=FaunaHistory.Capacity;i++) Leave(0,i);
            for(int i=1;i<=301;i++) Leave(i,FaunaHistory.Capacity+i);
            if(bodies.Count!=FaunaHistory.Capacity || pats.Count!=DungPat.Capacity ||
               pats[0].id!=302 || new DungPat{id=-1,units=1}.Drop(pats))
                throw new InvalidOperationException("busy pasture displaced another group");
            for(int i=1;i<=301;i++)
            {
                int index=pats.Count-301+i-1;
                if(bodies[index].body.pose.East!=i*1000 || pats[index].east!=i*1000)
                    throw new InvalidOperationException("lost remains or dung for group "+i);
            }
        }

        static void MortalityChecks()
        {
            BusyPastures();
            for(int world=0;world<OceanWorld.WorldCount;world++)
            {
                double half=Math.PI*OceanWorld.RadiusOf(world);
                if(FaunaHistory.Area(world,0,half-8)!=FaunaHistory.Area(world,0,-half+4) ||
                   Math.Abs(CrewMortality.LongitudeDelta(world,(half-8)-(-half+4))+12)>1e-6 ||
                   Math.Abs(CrewMortality.LongitudeDelta(world,(-half+4)-(half-8))-12)>1e-6)
                    throw new InvalidOperationException("death claim crossed the wrong longitude seam");
            }
            static bool Decode(CrewMortality.Record r,out CrewMortality.Record decoded)
            {
                using var stream=new MemoryStream();
                using var writer=new BinaryWriter(stream);
                CrewMortality.Write(writer,r);
                stream.Position=0;
                using var reader=new BinaryReader(stream);
                return CrewMortality.Read(reader,out decoded) && stream.Position==stream.Length;
            }

            var p=new FaunaContact{Herd=57,Species=0};
            while(!FaunaPopulation.Profile(ref p,17)) if(++p.Seat==FaunaPopulation.Seats(0)) throw new InvalidOperationException("mortality fixture");
            int born=FaunaPopulation.Occupant(57,0,p.Seat,LifeClock.Year(57,17)).Year;
            p.East=1932587.003;
            p.North=-2348584.273;
            p.Direction=Vector2.up;
            p.Clearance=float.PositiveInfinity;
            p.Impact=new(.35f,-.6f);
            var hit=new CrewMortality.Record{world=0,seed=OceanWorld.Seed(0),stamp=17,born=born,wait=3,cause=LifeCause.Hunter,
                body=new(){pose=p,normal=Vector3.up,ground=12.5f,slide=new(.12f,.05f),meat=.7f,hunter=33}};
            if(!Decode(hit,out var copy) || copy.Id!=hit.Id || copy.body.hunter!=33 ||
                !copy.body.pose.Dead || copy.body.pose.North!=p.North || copy.body.pose.East!=p.East ||
                copy.body.pose.Impact!=p.Impact || !float.IsPositiveInfinity(copy.body.pose.Clearance))
                throw new InvalidOperationException("predation replay lost contact data");
            hit.update=true;
            hit.body.meat=0;
            hit.body.pose.DeathTime=10;
            hit.body.pose.Clearance=.25f;
            if(!Decode(hit,out copy) || !copy.update || copy.body.pose.Clearance!=.25f)
                throw new InvalidOperationException("settled carcass correction lost");
            hit.seed^=1;
            if(Decode(hit,out _)) throw new InvalidOperationException("another world's generation accepted");
            hit.seed^=1;
            hit.body.hunter=p.Id;
            if(Decode(hit,out _)) throw new InvalidOperationException("animal listed as its own predator");
            hit.body.hunter=0;
            if(!Decode(hit,out copy) || copy.body.hunter!=0)
                throw new InvalidOperationException("ship strike became a predation");
            hit.body.normal=Vector3.zero;
            if(Decode(hit,out _)) throw new InvalidOperationException("zero carcass normal accepted");
            hit.body.normal=Vector3.up;
            hit.body.pose.East=double.NaN;
            if(Decode(hit,out _)) throw new InvalidOperationException("invalid wound position accepted");
            hit.body.pose.East=p.East;
            if(!Decode(hit,out copy) || copy.Line.next!=born+3 || copy.Line.seat!=p.Seat || copy.cause!=LifeCause.Hunter)
                throw new InvalidOperationException("the ledger lost its line");
            hit.body.pose.Generation++;
            if(Decode(hit,out _)) throw new InvalidOperationException("a death of another generation accepted");
            hit.body.pose.Generation--;
            hit.body.pose.Seat=FaunaPopulation.MaxFamily;
            if(Decode(hit,out _)) throw new InvalidOperationException("a death in a seat that no herd has accepted");
            hit.body.pose.Seat=p.Seat;
            hit.cause=LifeCause.Age;
            if(Decode(hit,out _)) throw new InvalidOperationException("a natural end sent as a killing");
            hit.cause=LifeCause.Hunter;
            hit.wait=0;
            if(Decode(hit,out _)) throw new InvalidOperationException("a calf before the death it follows");
            // A packet cut anywhere or filled with noise is refused. It may run out
            // of bytes, and nothing worse.
            hit.wait=3;
            using(var stream=new MemoryStream())
            {
                using var writer=new BinaryWriter(stream);
                CrewMortality.Write(writer,hit);
                var bytes=stream.ToArray();
                var random=new System.Random(3);
                for(int i=0;i<4000;i++)
                {
                    var bad=(byte[])bytes.Clone();
                    for(int k=0;k<4;k++) bad[random.Next(bad.Length)]=(byte)random.Next(256);
                    using var reader=new BinaryReader(new MemoryStream(bad,0,i%3==0?random.Next(bad.Length):bad.Length));
                    try { CrewMortality.Read(reader,out _); }
                    catch(EndOfStreamException) {}
                }
            }
            Debug.Log("CREW PASS animal death, predation and settled carcass records");
        }
    }
}
