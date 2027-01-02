using System.Collections.Generic;
using UnityEngine;
using static Heliopause.OceanWorld;
using Clump=Heliopause.PipereedBed.Clump;

namespace Heliopause
{
    public sealed partial class FloraField
    {
        // Streamed floor probes also return the bed under a river. Use the
        // same split and draft as the water atlas at the actual landing point.
        static bool InRiver(double x,double z,float y) =>
            RiverTree(0) && y<Waterline(x,z)-OpenOcean.Draft && !DryPit(x,z);

        // Land 4 publishes a standing surface but no velocity. Use its local
        // grade as a proxy for scour. Reject the drop to sea datum at the
        // buried edge of the water mesh too.
        static bool QuietMargin(double x,double z,float level)
        {
            const float rise=.035f;
            return Mathf.Abs(Waterline(x-4,z)-level)<rise && Mathf.Abs(Waterline(x+4,z)-level)<rise &&
                Mathf.Abs(Waterline(x,z-4)-level)<rise && Mathf.Abs(Waterline(x,z+4)-level)<rise;
        }

        // Share openings across the waterline and between all three layers.
        static float BankPocket(double x,double z) =>
            Mathf.InverseLerp(.39f,.58f,Noise(Point(x/Radius,z/Radius)*.093f));

        // Fill gaps along the contour of a bench or the dry side of a
        // winding channel. InGrove still breaks each run into groups.
        static float ShelfTrees(double east,double north,in Habitat h,in ReliefShelf shelf,float chance)
        {
            float hold=Mathf.InverseLerp(.32f,.72f,shelf.Retention);
            float wet=Mathf.InverseLerp(.58f,.82f,shelf.Wetness);
            float ledge=shelf.Form==ReliefShelf.Shape.Ledge ? 1 : 0;
            float bank=shelf.Form==ReliefShelf.Shape.WetGully ? 1 : 0;
            // A buried water surface falls back to sea datum. Do not trace
            // that contour inland or run a ring of trees round the sea.
            if(h.Ground>h.Clearance)
                bank=Mathf.Max(bank,Mathf.InverseLerp(6,2,h.Clearance));
            float band=Mathf.Max(ledge,bank*wet);
            // Thin the exposed shoulder between shelves without clearing
            // the sheltered valley woods.
            chance*=1-.55f*shelf.Exposure*(1-hold)*(1-band);
            if(band<=0 || hold<=0) return chance;

            double radius=RadiusOf(0);
            var point=PointOn(0,east/radius,north/radius);
            float warmth=PlantLine.Hold(0,PlantLine.Warmth(0,h.Zone,point));
            float fill=hold*band*(.75f+.25f*shelf.Shelter)*(1-.94f*h.Glade);
            return Mathf.Lerp(chance,Mathf.Max(chance,warmth),fill);
        }

        internal static bool RiverBank(in Habitat h) =>
            h.Clearance<=2.4f && h.Ground+OpenOcean.Draft-h.Clearance>OpenOcean.Draft;

        static float BankCover(double x,double z,int species,in Habitat h,float abundance)
        {
            if(abundance<=0 || !RiverBank(in h)) return abundance;
            float level=h.Ground+OpenOcean.Draft-h.Clearance;
            float wet=Mathf.InverseLerp(.49f,.73f,h.Moisture)*Mathf.InverseLerp(.80f,.98f,h.Up);
            float pocket=BankPocket(x,z);
            float bank=Mathf.InverseLerp(2.4f,.65f,h.Clearance);
            // Low cover holds the running edge. Ferns stand farther back,
            // and sedge closes the soft, nearly level bank.
            float fit=species==1 ? Mathf.InverseLerp(.35f,1.1f,h.Clearance) :
                species==2 ? 1 : QuietMargin(x,z,level) ? 1 : .42f;
            return abundance*Mathf.Lerp(1,pocket*(.28f+1.25f*wet*fit),bank);
        }

        // Reuse rejected submerged groundcover slots. Leave 40 cm on each
        // side of a cell so even opposite jitters keep the crowns 80 cm apart.
        static void BankReed(Patch patch,double x,double z,float u,float v,in Habitat h,uint state)
        {
            if(!BankClump(x,z,u,v,h,state,out var root)) return;
            patch.margin??=new();
            patch.margin.Add(root);
        }

        static bool BankClump(double x,double z,float u,float v,in Habitat h,uint state,out Clump root)
        {
            root=default;
            if(!PipereedPair.Arrived || h.Clearance<-.8f || h.Up<.93f || h.Moisture<.50f ||
                h.Wind>.42f || h.Bedrock>.55f || h.Zone.Celsius<=1 || h.Ground<=0) return false;
            const float step=BedSide/(float)BedRows;
            if(Mathf.Abs(u%step-step*.5f)>step*.5f-.4f || Mathf.Abs(v%step-step*.5f)>step*.5f-.4f) return false;
            float pocket=BankPocket(x,z);
            if(pocket<.32f || !QuietMargin(x,z,h.Ground+OpenOcean.Draft-h.Clearance) ||
                GroundLedger.Disturbed(x,z)) return false;
            root=new Clump(new Vector3(u,h.Ground,v),360*Draw(ref state),
                .74f+.24f*pocket+.24f*Draw(ref state),(int)(Draw(ref state)*Pipereed.Forms));
            return true;
        }

        // RootOffset never crosses a cell boundary. The list index, in
        // contrast, can change when a neighbour is dug out or grows back.
        static int MarginSlot(Vector3 at) =>
            ReedSlots+(int)(at.x*BedRows/BedSide)+BedRows*(int)(at.z*BedRows/BedSide);

        // The host may be nowhere near the gardener. Replay Grow for one
        // site using the same ground triangle and random stream.
        static bool SurveyMargin(int i,int j,int slot,out Clump root)
        {
            root=default;
            RootOffset(0,2,i,j,slot-ReedSlots,BedRows,BedSide/(float)BedRows,out uint state,out float u,out float v);
            double x=i*(double)BedSide+u,z=j*(double)BedSide+v;
            if(Scoured(x,z) || Habitat.Regrowth(x,z,2)<=.09f ||
                !RootBed(x,z,2,false,0,out float y,out var normal) || OverlapsRock(x,z,.16f)) return false;
            var nearby=new List<Lode>();
            Strata.Near(0,(i+.5)*BedSide,(j+.5)*BedSide,BedSide*.75f,nearby);
            return !Recruit(0,2,x,z,y,normal,state,nearby,false,out var h,out _,out _,out _) &&
                h.Clearance<0 && BankClump(x,z,u,v,h,state,out root);
        }

        // Only the cells touching the exclusion disc can block a runner.
        static bool ClearMargin(double x,double z)
        {
            const double step=BedSide/(double)BedRows;
            for(int i=(int)System.Math.Floor((x-.8)/step);i*step<=x+.8;i++)
            for(int j=(int)System.Math.Floor((z-.8)/step);j*step<=z+.8;j++)
            {
                int a=(int)System.Math.Floor(i/(double)BedRows),b=(int)System.Math.Floor(j/(double)BedRows);
                int slot=ReedSlots+i-a*BedRows+(j-b*BedRows)*BedRows;
                var local=new Vector3((float)(x-a*(double)BedSide),0,(float)(z-b*(double)BedSide));
                if(SurveyMargin(a,b,slot,out var other) && CloseTo(local,other.At,.8f)) return false;
            }
            return true;
        }

        PipereedBed inland;
        void DrawMargins(Vector3 camera,Quaternion inverse)
        {
            inland?.stand.Clear();
            foreach(var patch in layers[2].patches)
            {
                if(patch.x==int.MinValue || patch.margin==null || patch.margin.Count==0) continue;
                var offset=new Vector3((float)(patch.x*(double)BedSide-east),0,(float)(patch.z*(double)BedSide-north));
                foreach(var root in patch.margin)
                {
                    if(!reedBeds.TryGetValue((patch.x,patch.z,MarginSlot(root.At)),out var bed))
                    {
                        DrawMargin(root.At+offset,root.Turn,root.Scale,root.Form,0,camera);
                        continue;
                    }
                    DrawMargin(root.At+offset,root.Turn,root.Scale,root.Form,
                        bed.cutYear==ReedYear?DepthAt(root.At,bed)+.05f:0,camera);
                    if(bed.carrier!=-2) continue;
                    var at=RunnerAt(bed);
                    if(!WetBed(ref at,game.Drill,bed)) continue;
                    float growth=Mathf.SmoothStep(.25f,1,(float)(BinarySystem.Time-bed.time)/RootSeconds);
                    DrawMargin(at+offset,root.Turn+137,root.Scale*growth,root.Form,
                        bed.runnerYear==ReedYear?DepthAt(at,bed)+.05f:0,camera);
                }
            }
            if(inland?.stand.Count>0)
                inland.Draw(camera,game.Rotation*game.eyes.transform.forward,inverse,0,0,height,ReedDry);
        }

        void DrawMargin(Vector3 at,float turn,float scale,int form,float cut,Vector3 camera)
        {
            float d=(at-new Vector3(0,height,0)-camera).magnitude;
            if(d>=58) return;
            inland??=new PipereedBed(0,0);
            scale*=Mathf.SmoothStep(1,0,Mathf.InverseLerp(42,58,d));
            inland.stand.Add(new Clump(at,turn,scale,form,cut));
        }
    }
}
