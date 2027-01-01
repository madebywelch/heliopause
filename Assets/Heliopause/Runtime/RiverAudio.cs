using UnityEngine;
using static Heliopause.OceanWorld;

namespace Heliopause
{
    sealed partial class IslandStream
    {
        internal struct RiverVoice
        {
            public Vector3 offset;
            public float gain, range;

            public void Offer(Vector3 delta,float metres,float strength,float near,float reach)
            {
                if(metres>=reach) return;
                float fade=Mathf.InverseLerp(reach,.65f*reach,metres);
                float level=strength*fade*Mathf.Min(1,near/Mathf.Max(1,metres));
                if(level>gain) (offset,gain,range)=(delta,level,metres);
            }

            public void Screen(double east,double north,float height)
            {
                if(gain==0) return;
                for(float d=2;d<range;d+=4)
                {
                    var p=offset*(d/range);
                    if(TryFloor(east+p.x,north+p.z,out float y) && y>height+p.y+.2f)
                    {
                        gain*=.09f;
                        return;
                    }
                }
            }
        }

        // Read only published contact tiles. The same slopes as Breakers
        // drive both travel and whitewater. Dry banks have no voice.
        internal void ListenRiver(double east,double north,float height,out RiverVoice run,out RiverVoice fall)
        {
            run=fall=default;
            if(wetSlots==0 || !River) return;
            const float reach=120;
            bool tree=RiverTree(World);
            for(int k=0;k<cells.Length;k++)
            {
                if((wetSlots & (1UL<<k))==0) continue;
                var cell=cells[k];
                float x=(float)(cell.x*(double)Side-east), z=(float)(cell.z*(double)Side-north);
                if(x>reach || z>reach || x+Side<-reach || z+Side<-reach) continue;
                int start=AtlasSlot(cell.x,cell.z);
                for(int j=0;j<Quads;j++)
                for(int i=0;i<Quads;i++)
                {
                    var point=atlas[start+j*AtlasSize+i];
                    float surface=point.y-OpenOcean.Draft;
                    if(point.y<=0 || point.x>=surface) continue;
                    var delta=new Vector3(x+i*Spacing,surface-height,z+j*Spacing);
                    if(delta.sqrMagnitude>=reach*reach) continue;
                    float grade=WaterSlope(cell.x,cell.z,i,j,point.y).magnitude;
                    if(tree) grade*=Mathf.SmoothStep(0,1,point.y/.35f);
                    if(grade<=.002f) continue;
                    float flow=Mathf.SmoothStep(0,1,Mathf.InverseLerp(.002f,.03f,grade));
                    float drop=Mathf.SmoothStep(0,1,Mathf.InverseLerp(.12f,.57f,grade));
                    float metres=delta.magnitude;
                    run.Offer(delta,metres,.48f*Mathf.Sqrt(flow)*(1-drop),7,68);
                    fall.Offer(delta,metres,.85f*Mathf.Sqrt(drop),16,reach);
                }
            }
            run.Screen(east,north,height);
            fall.Screen(east,north,height);
        }
    }
}
