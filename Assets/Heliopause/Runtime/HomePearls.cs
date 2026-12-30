using System;
using UnityEngine;

namespace Heliopause
{
    // Six resting Foldrays and their brood. The gap runs to a reliable delivery,
    // including flying time. Sunrise alone does not promise food.
    internal sealed class HomePearls
    {
        internal static void DrawShutter(FoldrayNest nest,Matrix4x4 pose,bool open)
        {
            nest.Draw(pose,0);
            // Pull clear of the overhanging stone before lifting the panel.
            if(open) pose*=Matrix4x4.Translate(new Vector3(0,.058f,.052f));
            var (mesh,finish)=HomeParts.Drawing(HomeParts.Part.Shutter);
            for(int i=0;i<finish.Length;i++)
                Graphics.RenderMesh(new RenderParams(finish[i]) { layer=Sightlines.Landscape },mesh,i,pose);
        }

        const double Joules=740, RestWatts=.022;
        internal int Count { get; private set; }
        internal HomePearls(int count)
        {
            if(count<0 || count>FoldrayNest.Hollows) throw new ArgumentOutOfRangeException(nameof(count));
            Count=count;
        }

        internal static double Balance(int pearls,double gap) =>
            gap>=0 ? pearls*Joules-gap*RestWatts : double.NegativeInfinity;

        internal bool BroodPaused(double gap) => Balance(Count,gap)<0;

        internal string Preview(double gap)
        {
            if(Count==0) return "No pearls left.";
            if(Count==1) return "Last pearl kept for retreat.";
            int left=Count-1;
            double balance=Balance(left,gap);
            if(double.IsNegativeInfinity(balance)) return $"{left} left. No reliable feed. Breeding will pause.";
            if(balance>=0) return $"{left} left. Enough until the next feed.";
            double hours=-balance/(RestWatts*3600);
            string shortfall=hours<1 ? "Less than an hour" : hours<1.5 ? "About an hour" : $"About {hours:F0} hours";
            return $"{left} left. {shortfall} short. Breeding will pause.";
        }

        internal bool Take(ref int carried)
        {
            if(Count<=1 || carried<0 || carried==int.MaxValue) return false;
            Count--;
            carried++;
            return true;
        }

        internal bool PutBack(ref int carried)
        {
            if(Count==FoldrayNest.Hollows || carried<=0) return false;
            Count++;
            carried--;
            return true;
        }
    }

    internal sealed class PearlLight
    {
        internal double Seconds { get; private set; }
        internal bool Lit => Seconds>0;

        internal bool Ignite(ref int carried)
        {
            if(Lit || carried<=0) return false;
            carried--;
            Seconds=900;
            return true;
        }

        // A palm-sized version of the ground lamp, independent of the grid.
        internal static Matrix4x4 Pose(Vector3 at,Quaternion turn) =>
            Matrix4x4.TRS(at,turn*Quaternion.Euler(-90,0,0),Vector3.one*.32f);

        internal void Draw(Vector3 at,Quaternion turn,Light light)
        {
            var pose=Pose(at,turn);
            var (body,finish)=HomeParts.Drawing(HomeParts.Part.Lamp);
            for(int i=0;i<finish.Length;i++)
                Graphics.RenderMesh(new RenderParams(finish[i]) { layer=Sightlines.Landscape },body,i,pose);
            var (lens,glass)=HomeParts.Drawing(HomeParts.Part.Lens);
            Graphics.RenderMesh(new RenderParams(Lit?glass[0]:HomeParts.Finish[0]) { layer=Sightlines.Landscape },lens,0,pose);
            if(!light) return;
            light.enabled=Lit;
            if(!Lit) return;
            light.transform.position=at+turn*Vector3.up*.052f;
            light.type=LightType.Point;
            light.color=HomeParts.Warm;
            light.range=1.5f;
            light.intensity=.085f;
        }

        // Advance only by time played here. Never catch up from a timestamp.
        internal void Advance(double elapsed)
        {
            if(elapsed>0 && double.IsFinite(elapsed)) Seconds=Math.Max(0,Seconds-elapsed);
        }
    }
}
