using System;
using System.Collections.Generic;
using UnityEngine;
using static Heliopause.OceanWorld;

namespace Heliopause
{
    public sealed partial class FloraField
    {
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
