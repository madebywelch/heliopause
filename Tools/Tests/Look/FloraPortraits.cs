using System;
using System.Collections;
using System.IO;
using System.Linq;
using System.Text;
using UnityEngine;
using UnityEngine.Rendering;

namespace Heliopause
{
    public static partial class LookViews
    {
        [LookView("vesper-brook-lid")]
        static IEnumerator BrookLid(Vector3 spot,Vector3 light)
        {
            Helmet(false);
            HideShip(true);
            bool Hollow(double x,double z)
            {
                if(!OceanWorld.TryLand(x,z,out float deck,out var normal) || normal.y<.98f) return false;
                var bed=Habitat.Sample(x,z,deck+LandingGear.Feet[0].y,normal);
                return bed.Variety==2 && bed.Suitable(2) && bed.Abundance(2)>.45f && bed.Abundance(0)<.5f;
            }
            var field=game.weather.GetComponent<FloraField>();
            for(int attempt=0;attempt<6;attempt++)
            {
                yield return Settle(213+attempt,Hollow,0,4,(x,z)=>{});
                for(int frame=0;frame<60;frame++)
                {
                    field.Refresh(false);
                    yield return Frames(1);
                }
                field.Refresh(true);
                var mat=field.Portraits(2,Vector3.zero,14).Find(p=>p.name=="Brook Lantern Mat");
                if(mat.tall<=0) continue;
                field.BrookStep(mat.at);
                var inv=Quaternion.Inverse(game.Rotation);
                var sun=Vector3.ProjectOnPlane(SolarSystem.Observe(game).Direction,Vector3.up).normalized;
                var aim=inv*(mat.at+Vector3.up*.032f);
                var eye=aim+inv*(Vector3.up*.48f+Quaternion.AngleAxis(55,Vector3.up)*sun*.31f);
                yield return Still("brook-lid",eye,aim,inv*Vector3.up,19);
                Debug.Log($"LOOK Brook Lantern Mat at {mat.at}, {field.Closed} closed of {field.Openings}");
                HideShip(false);
                game.enabled=true;
                yield break;
            }
            throw new InvalidOperationException("No mature Brook Lantern Mat in six hollows.");
        }

        [LookView("sedge-gust")]
        static IEnumerator SedgeGust(Vector3 spot,Vector3 light)
        {
            Helmet(false);
            var field=game.weather.GetComponent<FloraField>();
            var tuft=field.Portraits(3,spot,22).Find(p=>p.name.Contains("Ribbon Sedge"));
            if(tuft.tall<=0) throw new InvalidOperationException("No mature Ribbon Sedge in view");
            var way=Quaternion.AngleAxis(48,Vector3.up)*Vector3.ProjectOnPlane(light,Vector3.up).normalized;
            var eye=Ground(tuft.at+way*1.05f)+Vector3.up*.83f;
            var target=tuft.at+Vector3.up*(.54f*tuft.tall);
            // Hold the camera and weather steady. Change only the filtered
            // leaf wind after FloraField.LateUpdate, before the camera draws.
            var flow=Vector3.zero;
            void Wind(ScriptableRenderContext context,Camera camera)
            {
                if(camera==game.eyes) Shader.SetGlobalVector("_FloraWind",flow);
            }
            RenderPipelineManager.beginCameraRendering+=Wind;
            try
            {
                yield return Photograph("sedge-calm",eye,target,39);
                flow=Vector3.Cross(way,Vector3.up)*14;
                yield return Photograph("sedge-gust",eye,target,39);
            }
            finally { RenderPipelineManager.beginCameraRendering-=Wind; }
        }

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
