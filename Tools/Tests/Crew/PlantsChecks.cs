using System;
using System.Collections;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using UnityEngine;

namespace Heliopause
{
    public sealed partial class TwoPilots
    {
        static void CheckPlantPackets()
        {
            var cuts=new CrewPlants.Change[2];
            var wood=new CrewPlants.Change {planet=2,seed=OceanWorld.Seed(2),x=-78,z=56,time=5,
                log=new TreeFall(Vector3.right,Quaternion.identity,1.21f,new Vector3(0,-.2f,3),.7f,2,1){Scale=1.18f}};
            // Neither side has a field. The address travels with each record.
            var host=new FloraHistory();
            var guest=new FloraHistory();
            if(!host.Remember(wood,out _) || host.Remember(wood,out _))
                throw new InvalidOperationException("Duplicate timber accepted");
            var snapshot=host.Snapshot();
            using(var bytes=new MemoryStream())
            {
                using var writer=new BinaryWriter(bytes);
                writer.Write((byte)snapshot.Count);
                foreach(var change in snapshot) change.Write(writer);
                bytes.Position=0;
                using var reader=new BinaryReader(bytes);
                if(CrewPlants.Decode(reader,cuts)!=1 || !guest.Remember(cuts[0],out _) ||
                    !guest.confirmed.ContainsKey(wood.Key))
                    throw new InvalidOperationException("Lost timber in late join");
            }
            var mark=new FloraPassage();
            mark.Begin(FloraPassage.Kind.Marks,wood.planet,wood.seed,32,-32,20);
            mark.steps[mark.count++]=new FloraPassage.Step {radius=8,press=FloraTread.Full};
            mark.Lay(host.tread);
            // A newer trail elsewhere fills a whole page on its own.
            for(int i=0;i<FloraTread.Bundle;i++)
                host.tread.Disc(wood.planet,wood.seed,402+4*i,2,.5f,80,0,false,23);
            var cursor=host.tread.NearFirst(new Place(wood.planet,1,-1,0),24);
            var shared=new List<FloraTread.Page>();
            var first=host.tread.Next(cursor,24,shared);
            var beside=host.tread.NearFirst(new Place(wood.planet,1,-1,0),24);
            var distant=host.tread.NearFirst(new Place(wood.planet,402,2,0),24);
            if(host.tread.Next(beside,24,shared)!=first || !beside.More ||
                host.tread.Next(distant,24,shared)==first)
                throw new InvalidOperationException("Tread page sharing ignored arrival position");
            if(!guest.tread.Read(first,24) || !cursor.More ||
                !guest.tread.Look(wood.planet,wood.seed,1,-1,0).Live)
                throw new InvalidOperationException("Nearby ground missing from first page");
            while(host.tread.Next(cursor,24) is byte[] record)
                if(!guest.tread.Read(record,24)) throw new InvalidOperationException("Invalid ground replay");
            if(host.tread.Count!=guest.tread.Count || !guest.tread.Look(wood.planet,wood.seed,1,-1,0).Live ||
                guest.tread.Look(0,OceanWorld.Seed(0),1,-1,0).Live)
                throw new InvalidOperationException("Ground mark missing or on the wrong planet");

            CheckPlantRecords();

            bool Read(CrewPlants.Change grass,bool trailing=false)
            {
                using var stream=new MemoryStream();
                using var writer=new BinaryWriter(stream);
                writer.Write((byte)2);
                wood.Write(writer);
                grass.Write(writer);
                if(trailing) writer.Write((byte)0);
                stream.Position=0;
                using var reader=new BinaryReader(stream);
                return CrewPlants.Decode(reader,cuts)==2;
            }
            var plant=new CrewPlants.Change {planet=0,seed=OceanWorld.Seed(0),kind=3,site=483,x=-2,z=43,
                time=5,clipped=.28f,renewal=1.43f};
            if(!Read(plant) || cuts[0].Key!=wood.Key || cuts[0].log.Scale!=1.18f ||
                cuts[0].log.displacement!=wood.log.displacement || cuts[0].log.limit!=1.21f ||
                cuts[1].site!=483 || cuts[1].clipped!=.28f || Read(plant,true))
                throw new InvalidOperationException("Tree motion and grazing packet round trip");
            // The frame is on Lumen, whatever world is underfoot.
            double spacing=CrewPlants.Change.SpacingFor(0),lumen=OceanWorld.RadiusOf(2);
            var frame=new CrewFrame{World=2,Latitude=wood.x*spacing/lumen,Longitude=wood.z*spacing/lumen,Rotation=Quaternion.identity};
            if(!wood.Near(frame,frame)) throw new InvalidOperationException("Timber beside the ship counts as far away");
            if(plant.Near(frame,frame)) throw new InvalidOperationException("Forage on Vesper counts as near a ship on Lumen");
            float turf=FloraField.Regrow(3,.28f,.8f,30),bed=FloraField.Regrow(2,.28f,.8f,200);
            if(turf is not (>.28f and <1)) throw new InvalidOperationException($"Turf is {turf} grown after 30 s");
            if(bed!=1) throw new InvalidOperationException($"A bed is {bed} grown after 200 s");
            var fruit=new CrewPlants.Change{planet=2,seed=wood.seed,kind=CrewPlants.Change.Cushion,site=63,
                x=-2,z=43,time=5,clipped=.28f,renewal=.6f};
            if(!Read(fruit) || cuts[1].kind!=CrewPlants.Change.Cushion || cuts[1].site!=63 || cuts[1].clipped!=.28f)
                throw new InvalidOperationException("Lost Stovecushion browse");
            fruit.site=64;
            if(Read(fruit)) throw new InvalidOperationException("Cushion outside its patch");
            fruit.site=0;
            fruit.planet=0;
            if(Read(fruit)) throw new InvalidOperationException("Cushion on Vesper");
            var mask=new CrewPlants.Change {kind=1,planet=2,seed=wood.seed,x=wood.x,z=wood.z,time=5,mask=0x81};
            if(!Read(mask) || cuts[1].mask!=0x81 || cuts[1].kind!=1 ||
                !mask.Near(frame,frame) || Read(mask,true))
                throw new InvalidOperationException("Lumen plume packet round trip");
            mask.planet=1;
            if(Read(mask)) throw new InvalidOperationException("Plumes outside Lumen");
            mask.planet=2;
            mask.mask=0;
            if(Read(mask)) throw new InvalidOperationException("Empty plume mask");
            plant.site=484;
            if(Read(plant)) throw new InvalidOperationException("Invalid lattice address");
            plant.site=1;
            plant.time=double.NaN;
            if(Read(plant)) throw new InvalidOperationException("Non-finite bite time");
            plant.time=1;
            wood.log.Scale=float.PositiveInfinity;
            if(Read(plant)) throw new InvalidOperationException("Non-finite log size");
        }

        // The lookups must give what a walk over all records gives.
        static void CheckPlantRecords()
        {
            const int parked=CrewPlants.Change.Parked;
            static void Check(bool good,string what)
            {
                if(!good) throw new InvalidOperationException("Plant lookup: "+what);
            }
            var random=new System.Random(7);
            var sedges=new SedgeRecords();
            var reeds=new ReedRecords();
            var found=new List<CrewPlants.Change>();
            for(int step=0;step<4000;step++)
            {
                int slot=random.Next(40),peer=random.Next(12);
                var donor=(slot,0,1);
                if(!sedges.TryGetValue(donor,out var plug))
                    plug=new CrewPlants.Change {kind=CrewPlants.Change.Sedge,x=slot,site=1,bedX=slot,bedSite=1,carrier=-2,caseId=sedges.FreeCase()};
                int act=random.Next(5);
                if(act==0) sedges.Remove(donor);
                else
                {
                    if(act==1 && !sedges.Carrying(peer)) (plug.carrier,plug.keeper)=(peer,random.Next(12));
                    else if(act==2) (plug.carrier,plug.spot.deck)=(parked,random.Next(12));
                    else if(act==3) (plug.carrier,plug.bedZ)=(-2,random.Next(3));
                    plug.revision++;
                    sedges[donor]=plug;
                }
                int lowest=1;
                while(sedges.Values.Any(p=>p.caseId==lowest)) lowest++;
                Check(sedges.FreeCase()==lowest,"free case");
                Check(sedges.Carrying(peer)==sedges.Values.Any(p=>p.carrier==peer),"carrier");
                found.Clear();
                sedges.CollectWards(peer,found);
                Check(found.Select(p=>p.Donor).ToHashSet().SetEquals(sedges.Values.Where(p=>p.OffGround &&
                    (p.keeper==peer || p.carrier==peer || p.carrier==parked && p.spot.deck==peer)).Select(p=>p.Donor)),"wards");
                foreach(var p in sedges.Values)
                    Check(sedges.InBed(p.Bed,out var inBed) && inBed.Donor==p.Donor &&
                        sedges.InCase(p.caseId,out var inCase) && inCase.Donor==p.Donor,"bed and case");

                var reed=new CrewPlants.Change {kind=CrewPlants.Change.Reed,x=random.Next(-1,2),site=FloraField.ReedSlots+random.Next(9),
                    bedX=random.Next(-20,180),bedZ=random.Next(40),carrier=random.Next(3)==0?-1:-2};
                reeds[reed.Donor]=reed;
                double e=random.NextDouble()*48-16,n=random.NextDouble()*4;
                found.Clear();
                reeds.CollectRunners(e,n,found);
                foreach(var p in reeds.Values)
                {
                    double dx=p.ReedOriginX+p.bedX*.1-e,dz=p.ReedOriginZ+p.bedZ*.1-n;
                    if(p.carrier==-2 && dx*dx+dz*dz<.64) Check(found.Any(q=>q.Donor==p.Donor),"near runner");
                }
                Check(found.All(q=>q.carrier==-2),"runner not planted");
            }
        }

        void CheckPlantHistory(FloraField field)
        {
            const int limit=FloraField.MaxLogs;
            uint seed=OceanWorld.Seed(2);
            Verify(field.CaptureDamage()==null,"a fresh world contains no old impacts");
            for(int i=0;i<=limit;i++)
            {
                var cut=new CrewPlants.Change {planet=2,seed=seed,x=i,z=-47,time=20,
                    log=new TreeFall(Vector3.right,Quaternion.identity,1.21f,new Vector3(0,-.2f,3),.7f,2,1){Scale=1.18f}};
                field.ApplyFall(cut,20);
                var mask=new CrewPlants.Change {kind=1,planet=2,seed=seed,x=i,z=-47,mask=1};
                field.ApplyStrip(ref mask);
                mask.mask=4;
                if(!field.ApplyStrip(ref mask) || mask.mask!=5 || field.ApplyStrip(ref mask))
                    throw new InvalidOperationException("Non-idempotent plume union");
            }
            string full=field.CaptureDamage();
            Verify(field.FullDamageForTest(seed) && full.Length==143368,"oldest roots evicted, archive bounded");
            crew.Keep(true);
            var flight=Journey.Shelf(Role+".Host")?.Latest;
            Verify(flight?.PlantDamage==full,"maximum archive fits a full host flight on disk");
            field.RestoreDamage(null);
            byte[] bytes=Convert.FromBase64String(full);
            string Alter(int index,byte value)
            {
                var copy=(byte[])bytes.Clone();
                copy[index]=value;
                return Convert.ToBase64String(copy);
            }
            // Invalid final masks and duplicate locations must not leave a parsed prefix.
            var duplicate=(byte[])bytes.Clone();
            Array.Copy(bytes,5,duplicate,5+82,82);
            foreach(string bad in new[]{full+"AAAA",full[..^4],Alter(0,99),Alter(2,5),Alter(5,1),
                Alter(bytes.Length-1,0),Convert.ToBase64String(duplicate),"bad!"})
                Verify(field.RejectDamageForTest(bad),"invalid plant section discarded atomically");
            field.RestoreDamage(Alter(7,(byte)(bytes[7]^1)));
            Verify(field.Felled==limit-1,"terrain seed mismatch omitted without losing matching records");
            field.RestoreDamage(full);
            Verify(field.FullDamageForTest(seed) && field.CaptureDamage()==full,"maximum damage round trips in order");
            field.RestoreDamage(null);
        }

        IEnumerator CheckPlants()
        {
            var flora=game.weather.GetComponent<FloraField>();
            yield return Sync("plants-ready");
            if(IsHost) Verify(flora.ClipForCrewTest(),"host crops one loaded living root");
            else
            {
                // A sparse berth may stream just one tree. Restore it after the
                // local replay check before sending the real cut to the host.
                yield return Wait("a standing root in the streamed forest",()=>flora.HasStandingRootForCrewTest());
                Verify(flora.LogBeforeRootForCrewTest(out var late),"a log arrives for a root its grown patch left out");
                yield return Wait("the patch grows again with that log",()=>flora.HasLogForCrewTest(late));
                flora.Forget(late);
                Verify(flora.CutTreeForCrewTest(),"guest fells a root in the streamed forest");
            }
            yield return Wait("shared guest timber and cropped host forage",()=>
                flora.Felled>0 && flora.HasClippedRootForCrewTest());
            yield return Sync("plants-applied");
        }

        IEnumerator ReplayedPlants()
        {
            var flora=game.weather.GetComponent<FloraField>();
            yield return Wait("guest tree cut survived reconnection",()=>flora.Felled>0);
        }
    }

    public sealed partial class FloraField
    {
        internal bool FullDamageForTest(uint terrain) =>
            Timber.Count==MaxLogs && Felled==MaxLogs && Timber.Peek().x==1 && !fallen.ContainsKey((2,terrain,0,-47)) &&
            shedRoots.Count==MaxLogs && stripped.Count==MaxLogs && !stripped.ContainsKey((terrain,0,-47)) &&
            stripped.TryGetValue((terrain,MaxLogs,-47),out var mask) && mask==5;

        internal bool RejectDamageForTest(string data) => !LoadDamage(data) && Felled==0 && stripped.Count==0;

        internal bool CutTreeForCrewTest()
        {
            // Settled logs and stumps can also have enabled colliders.
            foreach(var trunk in trunks)
                if(trunk.gameObject.activeInHierarchy && trunk.shape.enabled &&
                    !fallen.ContainsKey((world,seed,trunk.x,trunk.z)))
                    return trunk.Strike(Vector3.back,20);

            // A rocky dock may have no colliders in the 52 m physics ring.
            var patch=StandingRootForCrewTest(out int index);
            if(patch==null) return false;
            var cut=TreeCutForCrewTest(patch,index);
            game.Crew.Get<CrewPlants>().Fell(world,seed,cut.x,cut.z,cut.log);
            return fallen.ContainsKey(cut.Key);
        }

        internal bool HasStandingRootForCrewTest() => StandingRootForCrewTest(out _)!=null;

        Patch StandingRootForCrewTest(out int index)
        {
            var layer=layers[0];
            var frame=game.Crew.Me.Frame;
            Patch near=null;
            index=-1;
            double closest=double.PositiveInfinity;
            foreach(var patch in layer.patches)
            {
                if(patch.x==int.MinValue || patch.count==0) continue;
                double x=(patch.x+.5)*layer.side-game.Latitude*OceanWorld.Radius;
                double z=Math.IEEERemainder((patch.z+.5)*layer.side-game.SurfaceAngle*OceanWorld.Radius,2*Math.PI*OceanWorld.Radius);
                if(x*x+z*z>=closest) continue;
                for(int i=patch.count-1;i>=0;i--)
                {
                    int site=patch.plants[i].site;
                    if(Fallen(patch,layer,site)) continue;
                    var address=TreeAddressForCrewTest(patch,site);
                    if(!address.Near(frame,frame)) continue;
                    closest=x*x+z*z;
                    near=patch;
                    index=i;
                    break;
                }
            }
            return near;
        }

        CrewPlants.Change TreeAddressForCrewTest(Patch patch,int site)
        {
            int rows=layers[0].rows;
            return new CrewPlants.Change {planet=world,seed=seed,x=patch.x*rows+site%rows,
                z=patch.z*rows+site/rows,time=1};
        }

        CrewPlants.Change TreeCutForCrewTest(Patch patch,int index)
        {
            ref var tree=ref patch.plants[index];
            var cut=TreeAddressForCrewTest(patch,tree.site);
            cut.log=new TreeFall(Vector3.right,tree.rotation,1.5f,Vector3.zero,.3f,1,1){Scale=tree.scale};
            return cut;
        }

        // Joining late: the patch stands without this root when its log arrives.
        internal bool LogBeforeRootForCrewTest(out CrewPlants.Change cut)
        {
            var near=StandingRootForCrewTest(out int index);
            cut=TreeCutForCrewTest(near,index);
            Retire(ref near.plants[index]);
            near.plants[index]=near.plants[--near.count];
            ShowFall(cut,default,game.EcologyTime,settled:true);
            return !HasLogForCrewTest(cut);
        }

        internal bool HasLogForCrewTest(CrewPlants.Change cut)
        {
            var layer=layers[0];
            int i=(int)Math.Floor(cut.x/(double)layer.rows),j=(int)Math.Floor(cut.z/(double)layer.rows);
            var patch=layer.At(i,j);
            if(patch.x!=i || patch.z!=j) return false;
            int site=cut.x-i*layer.rows+(cut.z-j*layer.rows)*layer.rows;
            for(int n=0;n<patch.count;n++) if(patch.plants[n].site==site) return Fallen(patch,layer,site);
            return false;
        }

        internal bool ClipForCrewTest()
        {
            var layer=layers[3];
            foreach(var patch in layer.patches)
            for(int i=0;i<patch.count;i++)
            {
                ref var plant=ref patch.plants[i];
                var root=new Forage.Root {kind=3,x=patch.x,z=patch.z,index=i,site=plant.site,
                    east=patch.x*(double)layer.side+plant.root.x,north=patch.z*(double)layer.side+plant.root.z};
                if(!Claim(in root,uint.MaxValue)) continue;
                Crop(in root,uint.MaxValue,5);
                return plant.remaining==Stubble;
            }
            return false;
        }

        internal bool HasClippedRootForCrewTest()
        {
            for(int i=0;i<occupied;i++)
                if(plots[i].Here(world,seed) && plots[i].clipped==Stubble && plots[i].remaining<1)
                    return true;
            return false;
        }
    }
}
