using System;
using System.Collections;
using UnityEngine;

namespace Heliopause
{
    // Backsilver in the marsh shallows that hp-j6uy surveyed, set by hand in a
    // broken crescent until FloraField grows it. A series follows one wave in.
    public static partial class LookViews
    {
        [LookView("backsilver")]
        static IEnumerator BacksilverSurf(Vector3 spot,Vector3 light)
        {
            Helmet(false);
            game.enabled=false;
            Time.captureDeltaTime=1f/30;
            OceanWorld.World=0;
            double globe=OceanWorld.Radius;
            float Still(double x,double z) => OceanWorld.Waterline(x,z)-OpenOcean.Draft-OceanWorld.Height(x,z);
            IEnumerator Stand(double x,double z,int frames)
            {
                game.Local.ManualEntry(x/globe,z/globe,Mathf.Max(0,OceanWorld.Height(x,z))+3,Vector3.zero);
                game.StopTurn(Quaternion.identity);
                game.weather.DebugPanel.Set(game,WeatherPreset.Clear);
                for(int i=0;i<frames;i++) { game.weather.Simulate(game,1f/30); yield return Frames(1); }
            }
            // The marsh shore that hp-j6uy surveyed lies open to the surf, and this
            // plant does not live in breakers. Look for bays with land nearly all
            // round, where a wave still comes in but does not fall over.
            const double shoreX=-16550.4406384, shoreZ=713.0127845;
            var tried=new System.Collections.Generic.List<(double x,double z)>();
            bool Bay(double x,double z)
            {
                foreach(var t in tried) if(Math.Abs(t.x-x)<250 && Math.Abs(t.z-z)<250) return false;
                if(Fall(x,z,6).magnitude is <.02f or >.12f) return false;
                int shut=0;
                for(int i=0;i<16;i++)
                {
                    float turn=i*Mathf.PI/8;
                    bool land=false;
                    for(float r=16;r<240 && !land;r+=16) land=SeaFloor(x+r*Mathf.Cos(turn),z+r*Mathf.Sin(turn))>.2f;
                    if(land) shut++;
                }
                return shut is >=12 and <=15;
            }
            float best=float.PositiveInfinity;
            var away=Vector2.up;
            double foundX=0,foundZ=0;
            for(int trial=0;trial<8 && best>.6f;trial++)
            {
                if(!Seek(shoreX,shoreZ,Bay,5000,out var bay)) break;
                tried.Add((bay.East,bay.North));
                // Long enough for the whole ring of tiles to be laid and surveyed.
                yield return Stand(bay.East,bay.North,200);
                for(int i=-60;i<=60;i++)
                for(int j=-60;j<=60;j++)
                {
                    double x=bay.East+i*4,z=bay.North+j*4;
                    float depth=Still(x,z);
                    if(depth is <.26f or >.40f || OceanWorld.OverlapsRock(x,z,1.2f)) continue;
                    var coast=OceanWorld.Coast(x,z);
                    float fall=Fall(x,z,3).magnitude;
                    if(coast.x is <1.5f or >14 || fall is <.015f or >.14f) continue;
                    float score=Mathf.Abs(coast.y-.12f)*10+Mathf.Abs(fall-.05f)*5;
                    if(score<best) (best,foundX,foundZ,away)=(score,x,z,Fall(x,z,3).normalized);
                }
                Log($"Backsilver bay {trial} at {bay.East:F0},{bay.North:F0}, best so far {best:F2}");
            }
            if(!float.IsFinite(best)) throw new InvalidOperationException("No sheltered shallows on this shore.");
            yield return Stand(foundX,foundZ,120);
            var lee=OceanWorld.Coast(foundX,foundZ);
            // Zero metres along the line is the waterline, positive out to sea.
            double east=foundX-away.x*lee.x, north=foundZ-away.y*lee.x;
            Log($"Backsilver lee at {foundX:F1},{foundZ:F1}, {Still(foundX,foundZ):F2} m deep, {lee.x:F1} m out, open {lee.y:F3}");
            float mid=lee.x;
            var along=new Vector2(away.y,-away.x);
            (double x,double z) Spot(float o,float a) => (east+away.x*(o-4.6f+mid)+along.x*a,north+away.y*(o-4.6f+mid)+along.y*a);

            var strand=new Strand {East=east,North=north,Out=away};
            BinarySystem.Reset(Hour(strand,.55f,.8f,-.2f));
            // The ship is the origin of the water grid. Keep it aside, out of sight.
            var (sx,sz)=Spot(-46,-38);
            yield return Stand(sx,sz,30);
            game.transform.position=Place(sx,sz,OceanWorld.Height(sx,sz)+1);

            var skin=Backsilver.Skin();
            var meshes=new Mesh[8];
            // Metres out to sea, metres along the shore, age.
            var bed=new (float o,float a,float age)[] {
                (4.0f,0,1),(4.7f,1.25f,.85f),(5.5f,2.2f,1),(5.6f,-1.0f,.7f),
                (3.3f,-1.2f,.45f),(6.2f,.7f,.9f),(3.2f,1.5f,.12f),(6.3f,3.2f,.6f) };
            for(int i=0;i<bed.Length;i++)
            {
                meshes[i]=Backsilver.Build(bed[i].age,(uint)(i+11));
                var (x,z)=Spot(bed[i].o,bed[i].a);
                var plant=new GameObject("Backsilver "+i,typeof(MeshFilter),typeof(MeshRenderer));
                plant.GetComponent<MeshFilter>().sharedMesh=meshes[i];
                plant.GetComponent<MeshRenderer>().sharedMaterial=skin;
                plant.transform.SetPositionAndRotation(Place(x,z,OceanWorld.Height(x,z)),
                    Quaternion.Inverse(game.Rotation)*Quaternion.LookRotation(new Vector3(away.x,0,away.y)));
                Log($"Backsilver {i} age {bed[i].age:F2}: {meshes[i].GetIndexCount(0)/3} triangles, {meshes[i].vertexCount} vertices in {Still(x,z):F2} m");
            }
            for(int lod=0;lod<3;lod++)
                Log($"Backsilver old plant at detail {lod}: {Backsilver.Build(1,11,lod).GetIndexCount(0)/3} triangles, new fan {Backsilver.Build(0,11,lod).GetIndexCount(0)/3}");

            Vector3 At(float o,float a,float up) { var (x,z)=Spot(o,a); return Place(x,z,OceanWorld.Height(x,z)+up); }
            void Aim(Vector3 eye,Vector3 mark,float fov)
            {
                game.eyes.transform.SetPositionAndRotation(eye,Quaternion.LookRotation(mark-eye,Plumb));
                game.eyes.fieldOfView=fov;
            }
            IEnumerator Run(int frames)
            {
                for(int i=0;i<frames || UnityEditor.ShaderUtil.anythingCompiling;i++)
                {
                    game.weather.Simulate(game,1f/30);
                    yield return Frames(1);
                }
            }
            // From the water, back to the land, as in the approved picture.
            Aim(At(7.3f,-1.4f,1.75f),At(4.4f,.5f,.1f),55);
            yield return Run(170);
            Save("backsilver-crescent");
            // One wave, half a second apart. It comes from behind the eye.
            for(int k=0;k<14;k++) { Save($"backsilver-wave-{k:D2}"); yield return Run(15); }
            Aim(At(4.6f,-.9f,.95f),At(4.0f,.1f,.16f),50);
            yield return Run(20);
            for(int k=0;k<8;k++) { Save($"backsilver-near-{k:D2}"); yield return Run(30); }
            Time.captureDeltaTime=0;
        }
    }
}
