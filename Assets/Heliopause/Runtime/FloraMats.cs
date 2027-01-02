using Unity.Collections;
using UnityEngine;

namespace Heliopause
{
    // Groundcover on the new Vesper spreads by runners, so one founder's shoots
    // close into a mat and leave open ground to the next. Every root of an
    // 8 m square is drawn into the mat of that square.
    public sealed partial class FloraField
    {
        const float MatCell=8;
        FixedList64Bytes<Vector2> matSpans;

        // Measure the six far meshes once per world, before wind padding.
        void MeasureMats()
        {
            matSpans.Clear();
            if(!Matted(world,2)) return;
            for(int i=0;i<LinesPerSpecies;i++)
                matSpans.Add(FloraGeometry.MatSpan(lines[2*LinesPerSpecies+i]));
        }

        static bool Matted(int planet,int species) => planet==0 && species==2 && ReliefMap.SurfaceRevision==4;

        // A pure function of the address, so guests and saved bites agree.
        // Mats of neighbouring squares may merge, but all stay in their bed.
        // Edge runs from 0 at the founder to 1 at the last runner.
        static void MatRoot(int i,int j,ref float u,ref float v,out float edge)
        {
            int squares=(int)(BedSide/MatCell);
            int col=Mathf.Min(squares-1,(int)(u/MatCell)),row=Mathf.Min(squares-1,(int)(v/MatCell));
            uint mat=OceanWorld.SiteSeed(0,i*squares+col,j*squares+row)^0x5bd1e995u;
            float radius=Mathf.Lerp(1.3f,2.8f,Draw(ref mat));
            float east=Mathf.Clamp(MatCell*(col+.1f+.8f*Draw(ref mat)),radius,BedSide-radius);
            float north=Mathf.Clamp(MatCell*(row+.1f+.8f*Draw(ref mat)),radius,BedSide-radius);
            float turn=2*Mathf.PI*Draw(ref mat),lobe=2*Mathf.PI*Draw(ref mat);
            // Map the square onto a disc, which keeps the spacing of the roots.
            float p=2*(u/MatCell-col)-1,q=2*(v/MatCell-row)-1;
            float a=p*Mathf.Sqrt(1-.5f*q*q),b=q*Mathf.Sqrt(1-.5f*p*p);
            edge=Mathf.Min(1,Mathf.Sqrt(a*a+b*b));
            float way=Mathf.Atan2(b,a);
            float reach=radius*(.76f+.15f*Mathf.Sin(2*way+turn)+.09f*Mathf.Sin(3*way+lobe));
            u=east+a*reach;
            v=north+b*reach;
        }
    }

    public sealed partial class FloraGeometry
    {
        internal static Vector2 MatSpan(FloraLineage line)
        {
            var vertices=Grow(line,2).points;
            float square=0,low=0,high=0;
            for(int i=0;i<vertices.Count;i++)
            {
                low=Mathf.Min(low,vertices[i].y);
                high=Mathf.Max(high,vertices[i].y);
                for(int j=0;j<i;j++)
                    square=Mathf.Max(square,(vertices[i]-vertices[j]).sqrMagnitude);
            }
            return new Vector2(Mathf.Sqrt(square),high-low);
        }
    }
}
