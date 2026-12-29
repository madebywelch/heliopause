using System;
using UnityEngine;

namespace Heliopause
{
    internal static class PulseHull
    {
        // Two chains, counterclockwise from the leftmost low point. Invalid
        // buffers give no outline. A line leaves just its two ends.
        internal static int Outline(Vector2[] samples,int count,Vector2[] output)
        {
            if(samples==null || output==null || samples==output || count<=0 ||
                count>samples.Length || count>output.Length/2) return 0;

            // At most a few dozen projections. Compact and sort this prefix
            // in place without a comparer or scratch array.
            int n=0;
            for(int i=0;i<count;i++)
            {
                var p=samples[i];
                if(!float.IsFinite(p.x) || !float.IsFinite(p.y)) continue;
                int j=n++;
                while(j>0 && (samples[j-1].x>p.x || samples[j-1].x==p.x && samples[j-1].y>p.y))
                {
                    samples[j]=samples[j-1];
                    j--;
                }
                samples[j]=p;
            }
            if(n==0) return 0;

            int used=0;
            for(int side=0;side<2;side++)
            {
                int start=used;
                for(int i=0;i<n;i++)
                {
                    var p=samples[side==0?i:n-1-i];
                    if(used>start && output[used-1].Equals(p)) continue;
                    while(used>=start+2 && !Left(output[used-2],output[used-1],p)) used--;
                    output[used++]=p;
                }
                if(used==1) return used;
                used--; // Each end belongs to just one chain.
            }
            return used;
        }

        static bool Left(Vector2 a,Vector2 b,Vector2 c)
        {
            double left=((double)b.x-a.x)*((double)c.y-a.y);
            double right=((double)b.y-a.y)*((double)c.x-a.x);
            // Each product rounds twice on subtraction and once on
            // multiplication. Use the exact sign near that error bound.
            if(left==0 || right==0 || Math.Abs(left-right)>1e-15*(Math.Abs(left)+Math.Abs(right)))
                return left>right;
            return ExactLeft(a,b,c);
        }

        // Opposite offscreen ends can swamp a narrow bend between them.
        // Each product of two floats fits in a double. Add the six signed
        // terms, retaining the roundoff below each sum, smallest first.
        static bool ExactLeft(Vector2 a,Vector2 b,Vector2 c)
        {
            Span<double> terms=stackalloc double[6]
            {
                (double)a.x*b.y,-(double)b.x*a.y,
                (double)b.x*c.y,-(double)c.x*b.y,
                (double)c.x*a.y,-(double)a.x*c.y
            };
            int length=0;
            for(int i=0;i<terms.Length;i++)
            {
                double value=terms[i];
                int used=0;
                for(int j=0;j<length;j++)
                {
                    double next=terms[j], sum=value+next, part=sum-value;
                    double error=(value-(sum-part))+(next-part);
                    if(error!=0) terms[used++]=error;
                    value=sum;
                }
                if(value!=0) terms[used++]=value;
                length=used;
            }
            return length>0 && terms[length-1]>0;
        }
    }
}
