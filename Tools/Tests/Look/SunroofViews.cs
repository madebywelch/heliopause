using System;
using System.Collections;
using System.IO;
using System.Linq;
using System.Collections.Generic;
using UnityEngine;

namespace Heliopause
{
    public static partial class LookViews
    {
        [LookView("vesper-organwood")]
        static IEnumerator VesperOrganwood(Vector3 spot,Vector3 light) => WildTree("Organwood","organwood-gully",13);

        [LookView("vesper-organwood-bark")]
        static IEnumerator OrganwoodBark(Vector3 spot,Vector3 light) => WildTree("Organwood","organwood-bark",13,bark:true);

        [LookView("vesper-sunroof")]
        static IEnumerator VesperSunroof(Vector3 spot,Vector3 light) => WildTree("Sunroof","sunroof-plain",13);

        [LookView("vesper-skirtleaf")]
        static IEnumerator VesperSkirtleaf(Vector3 spot,Vector3 light) => WildTree("Skirtleaf","skirtleaf-gap",9);

        [LookView("vesper-bowfall")]
        static IEnumerator VesperBowfall(Vector3 spot,Vector3 light) => WildTree("Bowfall","bowfall-edge",12);

        [LookView("vesper-rushbrush")]
        static IEnumerator VesperRushbrush(Vector3 spot,Vector3 light) => WildTree("Rushbrush","rushbrush-bank",9);

        [LookView("vesper-knifefan")]
        static IEnumerator VesperKnifefan(Vector3 spot,Vector3 light) => WildTree("Knifefan","knifefan-ridge",13);

        [LookView("vesper-knifefan-young")]
        static IEnumerator VesperKnifefanYoung(Vector3 spot,Vector3 light) => WildTree("Knifefan","knifefan-young",13,young:true);

        [LookView("vesper-stairpine")]
        static IEnumerator VesperStairpine(Vector3 spot,Vector3 light) => WildTree("Stairpine","stairpine-slope",13);

        [LookView("vesper-needlekeep")]
        static IEnumerator VesperNeedlekeep(Vector3 spot,Vector3 light) => WildTree("Needlekeep","needlekeep-valley",13);

        [LookView("vesper-burrowbush")]
        static IEnumerator VesperBurrowbush(Vector3 spot,Vector3 light) => WildTree("Burrowbush","burrowbush-meadow",13);

        [LookView("vesper-red-arch")]
        static IEnumerator VesperRedArch(Vector3 spot,Vector3 light) => WildTree("Bowfall","red-arch",12,true);

        static IEnumerator WildTree(string name,string label,float clearance,bool fruit=false,bool bark=false,bool young=false)
        {
            Helmet(false);
            HideShip(true);
            bool gully=name=="Organwood";
            bool Site(double x,double z)
            {
                if(!OceanWorld.TryLand(x,z,out float deck,out var normal)) return false;
                var bed=Habitat.Sample(x,z,deck+LandingGear.Feet[0].y,normal);
                if(name=="Rushbrush")
                    return bed.Suitable(0) && bed.Wooded is >.22f and <.74f && bed.Grass>.25f &&
                        bed.Zone.Celsius>3 && bed.Soil>.48f && bed.Moisture>.72f && bed.Elevation<18 && normal.y>.96f;
                if(name=="Knifefan")
                    return bed.Suitable(0) && bed.Elevation>=14 && bed.Wind<.36f &&
                    bed.Wooded is >.20f and <.66f && bed.Soil>.42f && bed.Moisture is >.54f and <.84f;
                if(name=="Stairpine")
                    return bed.Suitable(0) && bed.Up is >.94f and <.995f && bed.Elevation<35 &&
                    bed.Moisture is >.54f and <.91f && bed.Zone.Celsius>0 && bed.Soil>.32f && bed.Wooded>.25f;
                if(name=="Needlekeep")
                    return bed.Suitable(0) && bed.Elevation<18 && bed.Moisture>.68f &&
                    bed.Up>.965f && bed.Zone.Celsius>1 && bed.Soil>.39f;
                if(name=="Bowfall")
                    return normal.y>.95f && bed.Suitable(0) && bed.Wooded is >.22f and <.68f &&
                        bed.Zone.Celsius>3 && bed.Grass>.30f && bed.Soil>.42f && bed.Moisture is >.45f and <.62f;
                if(name=="Skirtleaf")
                    return bed.Suitable(0) && bed.Wooded is >.28f and <.72f && bed.Grass>.27f &&
                        bed.Zone.Celsius>3 && bed.Soil>.48f && bed.Moisture is >.62f and <.92f;
                if(gully) return bed.Suitable(0) && bed.Wooded>.2f && bed.Zone.Celsius>=3 &&
                    bed.Soil>=.48f && bed.Moisture>=.58f && FloraGeometry.OrganwoodGully(bed,x,z);
                return normal.y>.98f && bed.Suitable(0) && bed.Wooded is >.22f and <.70f &&
                    bed.Zone.Celsius>3 && bed.Grass>.3f && bed.Soil>.45f && bed.Moisture<(name=="Burrowbush" ? .69f : .86f);
            }
            var field=game.weather.GetComponent<FloraField>();
            for(int attempt=0;attempt<6;attempt++)
            {
                yield return Settle(171+attempt,Site,0,6,(x,z)=>{});
                for(int frame=0;frame<90;frame++)
                {
                    game.weather.Simulate(game,1f/60);
                    field.Refresh(false);
                    yield return Frames(1);
                }
                field.Refresh(true);
                var facing=new Dictionary<Vector3,Vector3>();
                var wood=field.Portraits(0,Vector3.zero,270,facing);
                Log($"Vesper terrain {ReliefMap.Revision}, mature trees {wood.Count}, {name}s {wood.Count(t=>t.name==name)}");
                var tree=wood.Where(t=>t.name==name)
                    .OrderByDescending(t=>(name=="Burrowbush" ? -6*Mathf.Abs(t.tall-2.6f) : t.tall)-wood.Count(w=>(w.at-t.at).sqrMagnitude<clearance*clearance))
                    .FirstOrDefault();
                if(young)
                {
                    var pairs=field.KnifefanPairs();
                    Log($"Young Knifefans beside an adult: {pairs.Count}");
                    if(pairs.Count==0) continue;
                    var pair=pairs[0];
                    // Aim between the two and look across the line that joins them.
                    wood.RemoveAll(t=>t.at==pair.old);
                    tree=(.5f*(pair.young+pair.old),pair.tall,name);
                    var line=pair.young-pair.old;
                    facing[tree.at]=new Vector3(-line.z,0,line.x).normalized;
                }
                if(tree.tall<=0) continue;
                double e=game.Latitude*OceanWorld.Radius+tree.at.x;
                double n=game.SurfaceAngle*OceanWorld.Radius+tree.at.z;
                float y=game.Local.Position.y+tree.at.y;
                // Centre the ground cache here as well as the camera.
                game.Local.ManualEntry(e/OceanWorld.Radius,n/OceanWorld.Radius,y+6,Vector3.zero);
                for(int frame=0;frame<150;frame++)
                {
                    game.weather.Simulate(game,1f/60);
                    yield return Frames(1);
                }
                var inv=Quaternion.Inverse(game.Rotation);
                var up=inv*Vector3.up;
                var root=Place(e,n,y);
                var sun=Vector3.ProjectOnPlane(SolarSystem.Observe(game).Direction,Vector3.up).normalized;
                if(fruit)
                {
                    field.Refresh(true);
                    var canes=field.Portraits(2,Vector3.zero,24).Where(p=>p.name=="Red Arch").ToArray();
                    Log($"Mature Red Arch plants near {name}: {canes.Length}");
                    if(canes.Length==0) continue;
                    var obstacles=field.Portraits(1,Vector3.zero,32).Concat(field.Portraits(0,Vector3.zero,32)).ToArray();
                    // Keep the foreground clear and let the sun fall across the fruit.
                    var view=(from c in canes
                              from k in Enumerable.Range(-4,9)
                              let d=Quaternion.AngleAxis(20*k,Vector3.up)*sun
                              let gap=obstacles.Select(o=>{
                                  var q=o.at-c.at;
                                  q.y=0;
                                  return (q-d*Mathf.Clamp(Vector3.Dot(q,d),0,2.8f)).magnitude;
                              }).DefaultIfEmpty(5).Min()
                              orderby c.tall+Mathf.Min(2,gap)+.45f*Vector3.Dot(sun,d) descending
                              select (c,d)).First();
                    double ce=game.Latitude*OceanWorld.Radius+view.c.at.x;
                    double cn=game.SurfaceAngle*OceanWorld.Radius+view.c.at.z;
                    double ex=ce+2.65*view.d.x,nz=cn+2.65*view.d.z;
                    if(!Bare(ex,nz,out float soil)) continue;
                    var aim=Place(ce,cn,game.Local.Position.y+view.c.at.y)+up*(.65f*view.c.tall);
                    yield return Still(label,Place(ex,nz,soil+1.45f),aim,up,41);
                    HideShip(false);
                    game.enabled=true;
                    yield break;
                }
                float distance=young ? 6.5f : name switch
                {
                    "Skirtleaf" or "Rushbrush" => Mathf.Clamp(1.95f*tree.tall,5,28),
                    "Knifefan" => Mathf.Clamp(2.05f*tree.tall,3.8f,7),
                    "Organwood" => (bark ? .43f : 1.52f)*tree.tall,
                    "Stairpine" => 1.53f*tree.tall,
                    "Needlekeep" => 1.42f*tree.tall,
                    "Burrowbush" => Mathf.Clamp(2.35f*tree.tall,4,8),
                    _ => Mathf.Clamp(1.95f*tree.tall,12,28)
                };
                // Check the whole sight line for trees hanging over the smaller plant.
                float Clearance(Vector3 offset,Vector3 direction)
                {
                    if((gully && !bark) || name=="Sunroof") return (offset-direction*distance*.68f).magnitude;
                    offset.y=0;
                    float along=Mathf.Clamp(Vector3.Dot(offset,direction),0,distance);
                    return (offset-direction*along).magnitude;
                }
                float Broadside(Vector3 d) => (gully || young ? 12 : name=="Burrowbush" ? 8 : 0)*Mathf.Abs(Vector3.Dot(d,facing[tree.at]));
                var way=Enumerable.Range(-4,9).Select(k=>Quaternion.AngleAxis(21*k,Vector3.up)*sun)
                    .OrderByDescending(d=>wood.Where(w=>w.at!=tree.at)
                        .Select(w=>Clearance(w.at-tree.at,d)).DefaultIfEmpty(30).Min()
                        +3*Vector3.Dot(d,sun)+Broadside(d)).First();
                double x=e+distance*way.x,z=n+distance*way.z;
                if(!Bare(x,z,out float floor)) continue;
                Log($"{name} at {e:F1},{n:F1}, height {tree.tall:F1} m, view {way}");
                yield return Still(label,Place(x,z,floor+1.7f),root+up*(tree.tall*(bark ? .17f : .49f)),up,48);
                if(name=="Sunroof")
                {
                    var approach=way*.96f+Vector3.up*.28f;
                    var aim=root+up*4;
                    field.CheckSunroof(e,n);
                    yield return Still("sunroof-300m",aim+inv*(approach*300),aim,up,38);
                    game.eyes.fieldOfView=38;
                    using(var movie=File.Create(Path.Combine(Folder,"sunroof-approach.mjpeg")))
                    {
                        for(int frame=0;frame<96;frame++)
                        {
                            var eye=aim+inv*(approach*(410-2*frame));
                            game.eyes.transform.SetPositionAndRotation(eye,Quaternion.LookRotation(aim-eye,up));
                            yield return Frames(1);
                            movie.Write(Jpeg());
                        }
                    }
                    // Move the terrain and collision window off the tree as in flight.
                    double farX=e+1000*approach.x,farZ=n+1000*approach.z;
                    game.Local.ManualEntry(farX/OceanWorld.Radius,farZ/OceanWorld.Radius,y+284,Vector3.zero);
                    for(int frame=0;frame<240;frame++)
                    {
                        game.weather.Simulate(game,1f/60);
                        var target=Place(e,n,y+4);
                        var eye=Place(farX,farZ,y+284);
                        game.eyes.transform.SetPositionAndRotation(eye,Quaternion.LookRotation(target-eye,Quaternion.Inverse(game.Rotation)*Vector3.up));
                        yield return Frames(1);
                    }
                    field.CheckSunroof(e,n);
                    yield return Still("sunroof-1000m",Place(farX,farZ,y+284),Place(e,n,y+4),Quaternion.Inverse(game.Rotation)*Vector3.up,38);
                }
                else if(!bark && name!="Burrowbush" && name!="Knifefan" && name!="Rushbrush" && name!="Skirtleaf") yield return Still(name.ToLowerInvariant()+"-300m",root+inv*(way*288+Vector3.up*84),root+up*4,up,38);
                if(name=="Stairpine") yield return StairpineShelves(field);
                if(name=="Needlekeep")
                {
                    // Retrace the 300 m sightline through the last mesh and the
                    // painted canopy. Keep the surveyed root at the centre.
                    var eyes=game.eyes;
                    var home=(eyes.transform.localPosition,eyes.transform.localRotation,eyes.fieldOfView);
                    using var film=File.Create(Path.Combine(Folder,"needlekeep-edge.mjpeg"));
                    eyes.fieldOfView=38;
                    for(int frame=-24;frame<=90;frame++)
                    {
                        float range=230+2*Mathf.Max(0,frame);
                        var eye=root+inv*(way*288+Vector3.up*84)*(range/300);
                        eyes.transform.SetPositionAndRotation(eye,Quaternion.LookRotation(root+up*4-eye,up));
                        yield return Frames(1);
                        if(frame>=0) film.Write(Jpeg());
                    }
                    (eyes.transform.localPosition,eyes.transform.localRotation,eyes.fieldOfView)=home;
                }
                if(name=="Burrowbush") yield return BurrowbushChange(field);
                HideShip(false);
                game.enabled=true;
                yield break;
            }
            throw new InvalidOperationException($"No mature {name} at the surveyed sites.");
        }
    }
}
