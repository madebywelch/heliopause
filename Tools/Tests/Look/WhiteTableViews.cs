using System;
using System.Collections;
using System.Collections.Generic;
using UnityEngine;

namespace Heliopause
{
    public static partial class LookViews
    {
        [LookView("white-tables")]
        static IEnumerator WhiteTables(Vector3 spot,Vector3 light) => FlowerDrift(false);

        [LookView("pink-spires")]
        static IEnumerator PinkSpires(Vector3 spot,Vector3 light) => FlowerDrift(true);

        static IEnumerator FlowerDrift(bool pink)
        {
            string label=pink ? "pink-spires" : "white-tables";
            deadline+=600;
            Helmet(false);
            HideShip(true);
            var field=game.weather.GetComponent<FloraField>();
            bool OpenMeadow(double e,double n)
            {
                if(!OceanWorld.TryLand(e,n,out float deck,out var normal) || normal.y<.97f) return false;
                var bed=Habitat.Sample(e,n,deck+LandingGear.Feet[0].y,normal);
                return bed.Suitable(3) && bed.Abundance(3)>.45f && bed.Soil>.4f && bed.Zone.Celsius>10 &&
                    bed.BiomeName=="Meadow" && bed.Abundance(0)<.30f && bed.StandingCanopy<.18f;
            }

            var patch=new Knotbloom.Patch();
            var flowers=new List<Vector3>();
            for(int seed=41;seed<45;seed++)
            {
                yield return Settle(seed,OpenMeadow,0,10,(x,z)=>{});
                double east=game.Latitude*OceanWorld.Radius,north=game.SurfaceAngle*OceanWorld.Radius;
                var inv=Quaternion.Inverse(game.Rotation);
                Vector3 Ground(Vector3 p) => new(p.x,OceanWorld.Height(east+p.x,north+p.z)-game.Local.Position.y,p.z);
                game.eyes.transform.position=inv*(Ground(Vector3.zero)+Vector3.up*1.6f);
                for(int i=0;i<160;i++)
                {
                    game.weather.Simulate(game,1f/60);
                    field.Refresh(false);
                    yield return Frames(1);
                }
                const int side=FloraField.GrassSide;
                flowers.Clear();
                for(int i=-2;i<=2;i++)
                for(int j=-2;j<=2;j++)
                {
                    field.Flowers((int)Math.Floor(east/side)+i,(int)Math.Floor(north/side)+j,BinarySystem.Time,patch);
                    if(patch.Opening<.8f) continue;
                    foreach(var f in patch.Flowers)
                        if((f.form<Knotbloom.PinkForms)==pink)
                            flowers.Add(new Vector3((float)(f.east-east),f.height-game.Local.Position.y,(float)(f.north-north))
                                +f.rotation*Knotbloom.Heads(f.form)[0].centre*f.scale);
                }
                Debug.Log($"LOOK {label} seed {seed}, {flowers.Count} open plants");
                if(flowers.Count<3) continue;
                // Face across the thickest group with sunlight over one shoulder.
                var sun=Vector3.ProjectOnPlane(SolarSystem.Observe(game).Direction,Vector3.up).normalized;
                var back=Quaternion.AngleAxis(48,Vector3.up)*sun;
                var head=flowers[0];
                int best=0;
                foreach(var f in flowers)
                {
                    int neighbours=0;
                    foreach(var g in flowers) if((f-g).sqrMagnitude<4) neighbours++;
                    if(neighbours>best) (best,head)=(neighbours,f);
                }
                var eye=pink ? Ground(head+back*.95f)+Vector3.up*.82f
                    : Ground(head+back*1.65f)+Vector3.up*1.35f;
                var aim=pink ? head-Vector3.up*.16f : head+Vector3.up*.22f-back*.4f;
                game.eyes.transform.SetPositionAndRotation(inv*eye,Quaternion.LookRotation(inv*(aim-eye),inv*Vector3.up));
                for(int i=0;i<70;i++) { field.Refresh(true); yield return Frames(1); }
                yield return Still(label,inv*eye,inv*aim,inv*Vector3.up,pink ? 40 : 52);
                yield break;
            }
            throw new InvalidOperationException($"No open {label} drift in the surveyed meadows");
        }
    }
}
