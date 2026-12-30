using System;
using System.Collections.Generic;
using UnityEngine;
using static Heliopause.OceanWorld;

namespace Heliopause
{
    public sealed partial class FloraField
    {
        internal void CheckFlowers(DuskflakeSwarm guest,in WorldClimate.Day day,bool rain)
        {
            var bed=beds[0];
            int evening=bed.town.PaneDay(day);
            var sites=new HashSet<uint>();
            foreach(var f in guest.Flowers) sites.Add(f.Site);
            foreach(var root in bed.roots)
                if(PanewortPlant.Blooms(root.site,evening,rain)!=sites.Remove(root.site))
                    throw new InvalidOperationException($"Flower mismatch at {root.site}");
            if(sites.Count!=0 || guest.EveningNumber!=evening || guest.Count>DuskflakeSwarm.Most ||
                PanewortPlant.Opening((day.Length-day.Sunrise)/3600)<1)
                throw new InvalidOperationException("Wrong evening, flower count or swarm");
            Debug.Log($"LOOK evening {evening} epoch {day.Epoch:F0} weather {game.weather.Airflow.SeaTime:F0} rain {rain} flowers {guest.Flowers.Count}/{bed.roots.Count} wings {guest.Count}");
        }

        internal void CheckBed()
        {
            if(beds.Count!=1) throw new InvalidOperationException($"Expected one bed, saw {beds.Count} world {world} observer {east} {north} {height} towns {bedTowns.Count}");
            var bed=beds[0];
            var guest=new PaneBed(bed.town);
            guest.Grow(double.PositiveInfinity);
            int count=bed.roots.Count;
            if(count!=guest.roots.Count || count<bed.town.Area || count>4*bed.town.Area)
                throw new InvalidOperationException($"Bed {count}, replay {guest.roots.Count}, area {bed.town.Area}");
            int wheel=0;
            for(int i=0;i<count;i++)
            {
                var a=bed.roots[i];
                var b=guest.roots[i];
                if(a.x!=b.x || a.z!=b.z || a.y!=b.y || a.form!=b.form || !bed.town.Grows(a.x,a.z))
                    throw new InvalidOperationException($"Guest or town mismatch at {i}");
                if(FloraHarm.Cracked(new FloraTread.Mark {press=FloraTread.Tread},a.site+7))
                    throw new InvalidOperationException("Boot cracked a pane");
                if(FloraHarm.Cracked(new FloraTread.Mark {press=FloraTread.Full},a.site+7)) wheel++;
            }
            if(wheel==0 || wheel==count) throw new InvalidOperationException("Wheel damage lacks variation");
            var root=bed.roots[0];
            var marks=new FloraTread();
            marks.Disc(Ochre,seed,root.x,root.z,.5f,FloraTread.Plate,0,false,1);
            marks.Disc(Ochre,seed,root.x,root.z,.5f,100,0,false,60000);
            var records=new List<byte[]>();
            marks.Write(records,200000,SavedBytes);
            marks.Clear();
            foreach(var record in records) if(!marks.Read(record,200000)) throw new InvalidOperationException("Bad tread");
            var hit=marks.Look(Ochre,seed,root.x,root.z,0);
            if(hit.press!=FloraTread.Plate || !FloraHarm.Cracked(hit,root.site+7))
                throw new InvalidOperationException("Crack lost on reload");
            Debug.Log($"LOOK bed {count} roots, area {bed.town.Area:F0}, wheel {wheel}, guest replay and saved plate passed");
        }

        // The plant nearest the heart of the bed.
        internal (double x,double z,float y) ShaftSite()
        {
            var bed=beds[0];
            var best=bed.roots[0];
            double Away(PaneRoot r) => Math.Pow(r.x-bed.town.East,2)+Math.Pow(ImpactField.Wrap(Ochre,r.z-bed.town.North),2);
            foreach(var root in bed.roots) if(Away(root)<Away(best)) best=root;
            return (best.x,best.z,best.y);
        }

        // After the sand has run every part of the plant shows. After a bore through
        // the shaft no pane is left, and its cup is brown an hour later.
        internal void CheckShafts(bool severed)
        {
            var (x,z,_)=ShaftSite();
            int seen=0;
            PaneShaft own=null;
            foreach(var shaft in beds[0].shafts)
            {
                if(shaft.dated!=GroundLedger.Current.changes) throw new InvalidOperationException("Shaft not looked at yet");
                if((shaft.shown&shaft.cut)!=0) throw new InvalidOperationException("A cut part is drawn");
                if(shaft.shown!=0) seen++;
                if(shaft.root.x==x && shaft.root.z==z) own=shaft;
            }
            Debug.Log($"LOOK shafts {beds[0].shafts.Count} near the dig, {seen} seen, own cut {Convert.ToString(own.cut,2)} shown {Convert.ToString(own.shown,2)} stage {own.Stage(game.EcologyTime)}");
            if(seen>60) throw new InvalidOperationException("Buried shafts are drawn");
            if(!severed && (own.cut!=0 || own.shown!=(1u<<Store+1)-1)) throw new InvalidOperationException("The sand did not lay the plant bare");
            if(severed && (own.cut==0 || (own.shown&1)!=0 || own.Stage(game.EcologyTime)!=Wilting-1)) throw new InvalidOperationException("The severed plant did not wilt");
        }

        internal void RoomCut(double x,float y,double z,float radius,float run)
        {
            var dig=new GroundChange(GroundKind.Dig,GroundForm.Round,new Unity.Mathematics.double3(x,y,z),
                new Unity.Mathematics.float3(0,0,run),radius,0,(uint)game.EcologyTime);
            using var bytes=new System.IO.MemoryStream();
            using var writer=new System.IO.BinaryWriter(bytes);
            dig.Write(writer);
            bytes.Position=GroundChange.Bytes-7;
            writer.Write((ushort)Mathf.RoundToInt(radius*100));
            bytes.Position=0;
            using var reader=new System.IO.BinaryReader(bytes);
            if(!GroundChange.Read(reader,out var old) || old.Slides || !GroundLedger.Submit(old))
                throw new InvalidOperationException("Room cut rejected");
        }

        internal void OpenCups()
        {
            foreach(var shaft in beds[0].shafts)
            {
                if(shaft.outlet==0 || (shaft.shown>>Cup&1)==0) continue;
                var root=shaft.root;
                var d=shaft.axis*(shaft.scale*FloraGeometry.ShaftLength+.06f);
                RoomCut(root.x-d.x,root.y-d.y,root.z-d.z,.07f,0);
            }
        }

        internal void RoomLight(string stage)
        {
            int count=0;
            float power=0;
            foreach(var lamp in paneLights)
                if(lamp && lamp.isActiveAndEnabled) { count++; power+=lamp.intensity; }
            Debug.Log($"LOOK room {stage} lights {count}, power {power}, shafts {beds[0].shafts.Count}");
            if((stage=="bare" || stage=="night") && count!=0) throw new InvalidOperationException("Light without sunlight or air");
        }

        internal void SubmitBed() => DrawBeds(game.Rotation*game.eyes.transform.position,Quaternion.Inverse(game.Rotation));

        internal int BedTriangles()
        {
            int total=0;
            for(int i=0;i<panes.Length;i++)
            for(int part=0;part<panes[i].subMeshCount;part++)
                total+=panePoses[i].Count*(int)panes[i].GetIndexCount(part)/3;
            return total;
        }
    }
}
