using System;
using System.Collections;
using System.IO;
using System.Linq;
using System.Text;
using UnityEngine;

namespace Heliopause
{
    public static partial class LookViews
    {
        // Rainfern, Lantern Mat and Ribbon Sedge as a walker finds them in the
        // landing valley, up to three of each, and the height of every variety in metres.
        [LookView("vesper-plants")]
        static IEnumerator VesperPlants(Vector3 spot,Vector3 light) => PlantPortraits(spot,light,1,3);

        [LookView("vesper-lantern")]
        static IEnumerator VesperLantern(Vector3 spot,Vector3 light) => PlantPortraits(spot,light,2,2);

        static IEnumerator PlantPortraits(Vector3 spot,Vector3 light,int first,int lastSpecies)
        {
            Helmet(false);
            var field=game.weather.GetComponent<FloraField>();
            var text=new StringBuilder();
            for(int world=0;world<3;world+=2)
                for(int species=0;species<4;species++)
                    for(int variant=0;variant<3;variant++)
                        for(int group=0;group<2;group++)
                        {
                            var line=FloraLineage.For(world,species,variant,group);
                            text.AppendLine(FormattableString.Invariant($"{line.Name}\t{line.Habitat}\t{FloraGeometry.Body(line).Height:F2}"));
                        }
            File.WriteAllText(Path.Combine(Folder,"plants.txt"),text.ToString());
            var level=new Vector3(light.x,0,light.z).normalized;
            var across=Vector3.Cross(Vector3.up,level);
            for(int species=first;species<=lastSpecies;species++)
            {
                var found=field.Portraits(species,spot,species==3?14:45);
                if(first==2) found=found.OrderBy(p=>p.name=="Dwarf Lantern Mat").ToList();
                int taken=0;
                var last=Vector3.positiveInfinity;
                foreach(var (at,tall,name) in found)
                {
                    if(species==2 && !name.EndsWith("Lantern Mat",StringComparison.Ordinal)) continue;
                    if((at-last).sqrMagnitude<16) continue;
                    last=at;
                    Debug.Log(FormattableString.Invariant($"LOOK {name} {tall:F2} m at {at}"));
                    float back=Mathf.Max(.9f,1.9f*tall);
                    var way=(across+level*.55f).normalized*(taken%2==0?1:-1);
                    if(Vector3.Dot(way,level)<0) way=(way+level*1.2f).normalized;
                    yield return Photograph($"vesper-{new[]{"","fern","lantern","sedge"}[species]}-{taken}",
                        Ground(at+way*back)+Vector3.up*Mathf.Max(.35f,.75f*tall),at+Vector3.up*(.48f*tall),46);
                    if(++taken==3) break;
                }
            }
        }
    }
}
