using UnityEngine;
using static Heliopause.OceanWorld;

namespace Heliopause
{
    sealed partial class IslandStream
    {
        internal struct RiverVoice
        {
            public Vector3 offset;
            public float gain, range, narrow;
            public Vector2 slope;

            public void Offer(Vector3 delta,Vector2 gradient,float metres,float strength,float near,float reach)
            {
                if(metres>=reach) return;
                float fade=Mathf.InverseLerp(reach,.65f*reach,metres);
                float level=strength*fade*Mathf.Min(1,near/Mathf.Max(1,metres));
                if(level>gain) (offset,gain,range,slope)=(delta,level,metres,gradient);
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
                    var slope=WaterSlope(cell.x,cell.z,i,j,point.y);
                    float grade=slope.magnitude;
                    if(tree) grade*=Mathf.SmoothStep(0,1,point.y/.35f);
                    if(grade<=.002f) continue;
                    float flow=Mathf.SmoothStep(0,1,Mathf.InverseLerp(.002f,.03f,grade));
                    float drop=Mathf.SmoothStep(0,1,Mathf.InverseLerp(.12f,.57f,grade));
                    float metres=delta.magnitude;
                    run.Offer(delta,slope,metres,.48f*Mathf.Sqrt(flow)*(1-drop),7,68);
                    fall.Offer(delta,slope,metres,.85f*Mathf.Sqrt(drop),16,reach);
                }
            }
            if(tree)
            {
                SizeRiver(east,north,ref run);
                SizeRiver(east,north,ref fall);
            }
            run.Screen(east,north,height);
            fall.Screen(east,north,height);
        }

        // Across the flow at each winning vertex, count contiguous wet
        // samples. Step one grid row or column at a time, even diagonally.
        void SizeRiver(double east,double north,ref RiverVoice voice)
        {
            if(voice.gain<=0) return;
            var slope=voice.slope;
            var across=new Vector2(-slope.y,slope.x)/Mathf.Max(Mathf.Abs(slope.x),Mathf.Abs(slope.y));
            int x=(int)System.Math.Round((east+voice.offset.x)/Spacing);
            int z=(int)System.Math.Round((north+voice.offset.z)/Spacing);
            float step=Spacing*across.magnitude, width=step;
            for(int side=-1;side<=1;side+=2)
            for(int n=side;width<60;n+=side)
            {
                int u=x+Mathf.RoundToInt(n*across.x), v=z+Mathf.RoundToInt(n*across.y);
                int tx=(int)System.Math.Floor((double)u/Quads), tz=(int)System.Math.Floor((double)v/Quads);
                if(!cells[Slot(tz)*Width+Slot(tx)].Matches(tx,tz)) break;
                var point=atlas[AtlasSlot(tx,tz)+(v-tz*Quads)*AtlasSize+u-tx*Quads];
                if(point.y<=0 || point.x>=point.y-OpenOcean.Draft) break;
                width+=step;
            }
            // A headwater keeps half the level. Full weight at 30 m per bank.
            voice.narrow=Mathf.InverseLerp(60,8,width);
            voice.gain*=1-.5f*voice.narrow;
        }
    }
}
