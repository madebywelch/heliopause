using System;
using System.Collections.Generic;
using System.IO;
using Unity.Mathematics;
using UnityEngine;

namespace Heliopause
{
    public static partial class LookViews
    {
        static void CheckStoveRoots(double east,double north)
        {
            if(OceanWorld.World!=2 || GroundLog.Network!=null || GroundLedger.Shown(2)!=0)
                throw new InvalidOperationException("Stovecushion check needs a quiet solo landing on Lumen");
            void Check(bool lost,string step)
            {
                if(Stovecushion.Uprooted(east,north)!=lost)
                    throw new InvalidOperationException($"Stovecushion root mismatch after {step} at {east:F2}, {north:F2}");
            }
            void Stroke(GroundChange change,bool lost,string step)
            {
                if(!GroundLedger.Submit(change)) throw new InvalidOperationException("Rejected Stovecushion stroke at "+step);
                Check(lost,step);
            }

            Check(false,"finding the living plant");
            var saved=GroundLog.Capture();
            try
            {
                GroundLog.Reset();
                float y=GroundLedger.Land(2,east,north);
                var crown=new double3(east,y,north);
                uint time=(uint)game.EcologyTime;
                GroundChange Bore(double aside,float depth) => new(GroundKind.Dig,GroundForm.Round,
                    new double3(east-2,y-depth,north+aside),new float3(4,0,0),.1f,0,time);
                // The nearest point lies halfway along the stroke. Its wall
                // passes 18 cm, then 12 cm from the crown. Neither cuts the centre.
                Stroke(Bore(0,2),false,"a tunnel below");
                Stroke(Bore(.28,0),false,"a near miss");
                var graze=Bore(.22,0);
                GroundLedger.Show(2,new List<GroundChange>{graze});
                Check(false,"a tool preview");
                GroundLedger.Drop(2,graze);
                Check(false,"cancelling the preview");
                Stroke(graze,true,"cutting the outer roots");

                // Start again so a previous hit cannot mask a missed central cut.
                GroundLog.Reset();
                var fill=new GroundChange(GroundKind.Fill,GroundForm.Lump,crown,default,.5f,0,time);
                Stroke(fill,false,"adding soil");
                Stroke(new GroundChange(GroundKind.Dig,GroundForm.Round,crown,default,.65f,0,time),true,"excavation");
                if(!GroundLedger.TryField(east,north,out var pit) || pit.Distance(east,y,north)<=0)
                    throw new InvalidOperationException("The root was never excavated");
                Stroke(fill,true,"refilling the pit");
                if(!GroundLedger.TryField(east,north,out var bed) || bed.Distance(east,y,north)>=0)
                    throw new InvalidOperationException("The refill left air at the crown");
                var history=GroundLog.Capture();
                GroundLog.Restore(history);
                Check(true,"reloading the filled pit");

                // The same packet as a late guest gets, then a redelivery.
                using var bytes=new MemoryStream();
                using var writer=new BinaryWriter(bytes);
                writer.Write((byte)GroundChange.Version);
                writer.Write((byte)GroundLog.Order.Count);
                writer.Write(0);
                foreach(var record in GroundLog.Order) record.Write(writer);
                GroundLog.Reset();
                Check(false,"starting a fresh journey");
                using var guest=new CrewTerrain(game.Crew,game);
                using var reader=new BinaryReader(bytes);
                for(int pass=0;pass<2;pass++)
                {
                    bytes.Position=0;
                    if(guest.Receive(0,reader)!=Verdict.Applied) throw new InvalidOperationException("Rejected root history");
                    guest.Tick(0,false);
                    if(GroundLog.Capture()!=history) throw new InvalidOperationException("Guest root history differs from host");
                    Check(true,"crew replay "+pass);
                }
            }
            finally { GroundLog.Restore(saved); }
            Check(false,"restoring the original journey");
            Debug.Log("LOOK Stovecushion outer roots, cancelled preview, refill, save and duplicate crew replay agree");
        }
    }
}
