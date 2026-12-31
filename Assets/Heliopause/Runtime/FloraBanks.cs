using UnityEngine;
using static Heliopause.OceanWorld;
using Clump=Heliopause.PipereedBed.Clump;

namespace Heliopause
{
    public sealed partial class FloraField
    {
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

        static float BankCover(double x,double z,int species,in Habitat h,float abundance)
        {
            if(h.Clearance>2.4f || abundance<=0) return abundance;
            float level=h.Ground+OpenOcean.Draft-h.Clearance;
            if(level<=OpenOcean.Draft) return abundance;
            float wet=Mathf.InverseLerp(.49f,.73f,h.Moisture)*Mathf.InverseLerp(.80f,.98f,h.Up);
            float pocket=BankPocket(x,z);
            float bank=Mathf.InverseLerp(2.4f,.65f,h.Clearance);
            // Low cover holds the running edge. Ferns stand farther back,
            // and sedge closes the soft, nearly level shallows.
            float fit=species==1 ? Mathf.InverseLerp(.35f,1.1f,h.Clearance) :
                species==2 ? 1 : QuietMargin(x,z,level) ? 1 : .42f;
            return abundance*Mathf.Lerp(1,pocket*(.28f+1.25f*wet*fit),bank);
        }

        // Reuse rejected submerged groundcover slots. Leave 40 cm on each
        // side of a cell so even opposite jitters keep the crowns 80 cm apart.
        static void BankReed(Patch patch,double x,double z,float u,float v,in Habitat h,uint state)
        {
            if(!PipereedPair.Arrived || h.Clearance<-.8f || h.Up<.93f || h.Moisture<.50f ||
                h.Wind>.42f || h.Bedrock>.55f || h.Zone.Celsius<=1 || h.Ground<=0) return;
            const float step=BedSide/(float)BedRows;
            if(Mathf.Abs(u%step-step*.5f)>step*.5f-.4f || Mathf.Abs(v%step-step*.5f)>step*.5f-.4f) return;
            float pocket=BankPocket(x,z);
            if(pocket<.32f || !QuietMargin(x,z,h.Ground+OpenOcean.Draft-h.Clearance) ||
                GroundLedger.Disturbed(x,z)) return;
            patch.margin??=new();
            patch.margin.Add(new Clump(new Vector3(u,h.Ground,v),360*Draw(ref state),
                .74f+.24f*pocket+.24f*Draw(ref state),(int)(Draw(ref state)*Pipereed.Forms)));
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
                    var at=root.At+offset;
                    float d=(at-new Vector3(0,height,0)-camera).magnitude;
                    if(d>=58) continue;
                    inland??=new PipereedBed(0,0);
                    float scale=root.Scale*Mathf.SmoothStep(1,0,Mathf.InverseLerp(42,58,d));
                    inland.stand.Add(new Clump(at,root.Turn,scale,root.Form));
                }
            }
            if(inland?.stand.Count>0)
                inland.Draw(camera,game.Rotation*game.eyes.transform.forward,inverse,0,0,height,ReedDry);
        }
    }
}
