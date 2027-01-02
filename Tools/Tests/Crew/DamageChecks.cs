using System;
using System.IO;
using UnityEngine;
using Room=Heliopause.ShipAir.Room;

namespace Heliopause
{
    public sealed partial class TwoPilots
    {
        static void CheckPeerDamage(Expedition game,CrewShip ship,Transform deck,CrewFrame frame)
        {
            // Find an unobstructed triangle on the actual pressure pane.
            // The peer ship has a different world pose from the owner.
            foreach(var part in game.Model.Parts)
            {
                if(part.Material!="K / silica laminate" || part.Path!="Kestrel/Observation glazing") continue;
                var original=part.Transform.GetComponent<MeshFilter>().sharedMesh;
                var vertices=part.Mesh.vertices;
                var triangles=part.Mesh.triangles;
                for(int i=0;i<triangles.Length;i+=3)
                {
                    var p=(vertices[triangles[i]]+vertices[triangles[i+1]]+vertices[triangles[i+2]])/3;
                    var inward=-new Vector3(p.x,0,Mathf.Max(0,p.z-9)).normalized;
                    if(!game.damage.ProjectPane(p,inward,out var point)) continue;
                    var hit=new HullDamage.StrikeRecord {Point=point, Normal=inward, Direct=true, Speed=15};
                    var fault=new CrewDamage.Snapshot {Strikes=new[]{hit}, Ice=0x6080};
                    var filters=deck.GetComponentsInChildren<MeshFilter>(true);
                    Mesh Cracked() => Array.Find(filters,f=>f && f.sharedMesh &&
                        f.sharedMesh.name=="Damaged glazing")?.sharedMesh;
                    ship.Aft(-1,frame,game.Manifest,.05f,fault);
                    var damaged=Cracked();
                    Verify(damaged && original==part.Transform.GetComponent<MeshFilter>().sharedMesh,
                        "rotated peer pane breaks without modifying the owner");
                    ship.Aft(-1,frame,game.Manifest,.05f,fault);
                    Verify(Cracked()==damaged,"an unchanged damage revision reuses the deformed pane");
                    ship.Aft(-1,frame,game.Manifest,.05f,null);
                    Verify(!Cracked(),"remote service restores original glazing");
                    return;
                }
            }
            throw new InvalidOperationException("No unobstructed pane on the test ship");
        }

        static void CheckDamageWire()
        {
            static CrewDamage.Snapshot Read(byte[] packet)
            {
                using var stream=new MemoryStream(packet);
                using var reader=new BinaryReader(stream);
                try { return CrewDamage.Decode(reader); }
                catch(EndOfStreamException) { return null; }
            }
            static void Expect(bool ok,string item)
            {
                if(!ok) throw new InvalidOperationException("Damage replication failed for "+item);
            }

            var point=new Vector3(.3f,1,12);
            var impact=new HullDamage.StrikeRecord { Point=point, Normal=Vector3.back, Speed=37, Direct=true,
                Slide=new Vector3(4.25f,-1.5f,0), Ground=3, Torn=true };
            var state=new CrewDamage.Snapshot
            {
                Revision=11, LostGear=9, Strikes=new[]{impact}, Ice=0x60e1, Erosion=70,
                Holes=new[]{HullDamage.Hole(point,Vector3.back,HullDamage.Pane.Windscreen,false)},
                LostLights=new[]{point},
                Scour=new HullDamage.ScourRecord { Up=new Vector3(0,.8f,-.6f),Height=1.75f,Ground=2 }
            };
            // A tear reaches a friend with its length and its place, and leaks as fast there.
            var tear=HullDamage.Hole(point,Vector3.back,HullDamage.Pane.None,false,0,point,HullGash.Of(impact));
            var sent=Read(CrewDamage.Encode(new CrewDamage.Snapshot { Revision=10, Holes=new[]{tear} })).Holes[0];
            Expect(tear.Gash.Any && sent.Gash.Along==tear.Gash.Along && sent.Gash.Wide==tear.Gash.Wide && sent.Rate==tear.Rate &&
                sent.Point==tear.Point,"the length, width and flow of a tear");
            var snow=new DriftRecord { Load=new DriftLoad { Sides=new Vector4(.48f,0,0,.37f) }, Turned=Vector3.back };
            state.Drift=CrewDamage.Snapshot.PackDrift(snow);
            var wire=CrewDamage.Encode(state);
            for(int i=0;i<wire.Length;i++) Expect(Read(wire[..i])==null,"truncated packet");
            var extra=new byte[wire.Length+1];
            wire.CopyTo(extra,0);
            Expect(Read(extra)==null,"trailing data");
            // Older packets included a point and flags before the 17 bytes of scour.
            var legacy=new byte[wire.Length+13];
            Array.Copy(wire,legacy,wire.Length-17);
            legacy[wire.Length-18]=1;
            legacy[wire.Length-5]=2;
            Array.Copy(wire,wire.Length-17,legacy,legacy.Length-17,17);
            var old=Read(legacy);
            Expect(old!=null && old.Scour.Equals(state.Scour) && old.Strikes[0].Equals(impact) &&
                CrewDamage.Encode(old).Length==wire.Length,"legacy damage entries leave the next field aligned");
            var copy=Read(wire);
            Expect(copy is {Revision:11,LostGear:9,Ice:0x60e1} && copy.Strikes.Length==1 && copy.Strikes[0].Direct &&
                copy.Strikes[0].Equals(impact) && copy.Erosion==70 &&
                copy.Scour.Equals(state.Scour) &&
                copy.Holes[0].Pane==HullDamage.Pane.Windscreen && copy.Holes[0].Rate==21 &&
                copy.Dark(new Bounds(point,Vector3.one)) && !copy.Dark(new Bounds(Vector3.zero,Vector3.one)),
                "contacts, scrapes, failed lights, scoured skin and punctures");
            Expect((copy.Snow.Sides-snow.Load.Sides).magnitude<.023f && Vector3.Dot(copy.Turned,snow.Turned)>.999f &&
                copy.Snow.Seen(Quaternion.Euler(0,90,0)).w==copy.Snow.Sides.x,"turned wind and ship-relative snow");
            bool Finish(byte[] packet)
            {
                using var stream=new MemoryStream(packet);
                using var reader=new BinaryReader(stream);
                return copy.ApplyFinish(reader);
            }
            state.Drift=0;
            state.Ice=0x02ac;
            state.Erosion=90;
            var finish=state.Finish();
            var history=copy.Strikes;
            Expect(!Finish(finish[..5]) && !Finish(wire[..6]) && copy.Ice==0x60e1,
                "incomplete or mistagged finish update rejected");
            Expect(Finish(finish) && copy.Strikes==history && copy.Revision==11 && copy.Ice==state.Ice && copy.Erosion==90 && copy.Drift==0 &&
                Read(CrewDamage.Encode(copy)).Ice==state.Ice,"finish-only change retains dents and reaches late joiners");
            wire[4]=16;
            Expect(Read(wire)==null,"unknown gear");
            wire[4]=0;
            wire[5]=HullDamage.Limit+1;
            Expect(Read(wire)==null,"oversized scrape");
            state.Strikes[0].OuterDoor=true;
            var door=Read(CrewDamage.Encode(state));
            Expect(door!=null && door.Strikes[0].Equals(state.Strikes[0]) && door.CommonPrefix(copy)==0 &&
                door.CommonPrefix(state)==1,"door dent retains its rest point and replaces a matching hull strike");
            state.Strikes[0].Speed=float.NaN;
            Expect(Read(CrewDamage.Encode(state))==null,"invalid impact");
            state.Strikes[0]=impact;
            state.Strikes[0].Patched=true;
            state.Holes=Array.Empty<HullDamage.Opening>();
            var patched=Read(CrewDamage.Encode(state));
            Expect(patched.CommonPrefix(copy)==0 && patched.Strikes[0].Patched && patched.Holes.Length==0,
                "patch closes openings and retains dents");
            foreach(var bad in new[]{ new HullDamage.ScourRecord { Up=Vector3.up*2 },new HullDamage.ScourRecord { Up=Vector3.up,Height=float.NaN },
                new HullDamage.ScourRecord { Up=Vector3.up,Ground=9 } })
                Expect(Read(CrewDamage.Encode(new CrewDamage.Snapshot {Revision=12,Scour=bad}))==null,"impossible scouring");
            var clean=Read(CrewDamage.Encode(new CrewDamage.Snapshot {Revision=13}));
            Expect(clean.CommonPrefix(patched)==0 && !clean.Scour.Any && clean.LostGear==0 && clean.LostLights.Length==0,
                "full repair resets retained damage");

            Expect(ShipType.Dray.Walls.Seal(new Vector3(1.95f,1.4f,-8.7f),Vector3.forward,30,true,out var gasket),
                "stern strike intersects cargo seal");
            var aft=Read(CrewDamage.Encode(new CrewDamage.Snapshot { Revision=14, Holes=new[]{
                HullDamage.Hole(gasket,Vector3.forward,HullDamage.Pane.None,true)}}));
            Expect(aft.Holes[0].Fault=="Cargo gate gasket ruptured" &&
                HullDamage.Hole(new Vector3(2.749f,1,-4.1f),Vector3.left,HullDamage.Pane.None,true).Fault=="Door gasket ruptured",
                "stern and side hatch hints name their own pressure boundary");
            var air=new ShipAir();
            air.Step(4,0,true,ShipType.Dray.Air,holes:aft.Holes);
            Expect(air.Leaking(Room.Cargo) && !air.Pumping(Room.Cargo) && air.Pressure(Room.Cargo)<80 &&
                air.Pressure(Room.Engineering)>101 && air.Pumping(Room.Engineering) &&
                air.Pressure(Room.Cabin)>101 && air.Pressure(Room.WetRoom)>101,"isolated hold breach");
            air.Step(1,0,true,ShipType.Dray.Air,cargo:1,holes:aft.Holes);
            Expect(air.Leaking(Room.Engineering) && air.Pressure(Room.Engineering)<95 &&
                !air.Leaking(Room.Cabin) && air.Pressure(Room.Cabin)>101,"breach stops at next sealed door");
            air.Step(12,0,true,ShipType.Dray.Air,holes:clean.Holes);
            Expect(!air.Leaking(Room.Cargo) && air.Pressure(Room.Cargo)>101,"repair allows cargo pressure recovery");

            var ice=new IceLoad();
            ice.Advance(45,1,0,1,0,0);
            ice.Advance(45,0,1,1,0,0);
            ice.Advance(45,1,1,0,0,0);
            Expect(ice.Packed==0,"dry cold, warm rain and vacuum leave bare metal");
            ice.Advance(45,1,1,1,0,0);
            var steady=new IceLoad();
            for(int i=0;i<2700;i++) steady.Advance(1f/60,1,1,1,0,0);
            Expect(ice.Hull is >.8f and <.9f && ice.Engines==ice.Hull &&
                Math.Abs(steady.Hull-ice.Hull)<.0001f,"frame-independent ice growth in freezing rain");
            ice.Advance(6,1,1,1,0,1);
            Expect(ice.Engines<.01f && ice.Hull>.8f && new IceLoad(ice.Packed).Packed==ice.Packed,
                "drive heat clears cowls independently of the hull");
            ice.Advance(3,1,1,1,1,0);
            steady.Advance(90,0,1,1,0,0);
            Expect(ice.Packed==0 && steady.Packed==0,"reentry and warm air clear existing ice");
        }
    }
}
