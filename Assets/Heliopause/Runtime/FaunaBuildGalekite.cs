using UnityEngine;

namespace Heliopause
{
    internal sealed partial class FaunaBuild
    {
        // It stands on its wrists and its feet, and moves by FlightMotion alone.
        // The numbers for hoofed limbs do not reach it.
        static partial void Galekite(ref FaunaBuild b) => b=new() {
            Name="Galekite",Bulk=1.3f,Pose=(bones,build,id)=>new FlightMotion(bones,build,id),
            Feet=new Vector3[]{new(.165f,0,.205f),new(.078f,0,-.055f)},Walking=Pacing,Trotting=Diagonal,Bounding=Diagonal,Folded=new[]{.2f,-.05f},
            Stride=FlightMotion.Stride,Lip=new(0,-.046f,.053f),Height=.30f,Flank=new(.30f,.09f),
            Chest=new(0,.34f,.02f),Girth=new(.10f,.12f,.24f),Nape=new(0,.45f,.15f),Head=new(0,.62f,.30f),Cranium=new(.035f,.04f,.11f),Bow=70
        };
    }
}
