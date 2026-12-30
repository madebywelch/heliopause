using System;
using System.Collections;
using System.Collections.Generic;
using Unity.Mathematics;
using UnityEngine;

namespace Heliopause
{
    public static partial class LookViews
    {
        // The same pit beside the heart of a living and of a dead town, and the
        // living one again after a walk out of sight.
        [LookView("cellarbread")]
        static IEnumerator Cellarbread(Vector3 spot,Vector3 light)
        {
            Helmet(false);
            game.enabled=false;
            Set("InOrbit",false);
            OceanWorld.World=OceanWorld.Ochre;
            var prior=GroundLog.Capture();
            var towns=new List<LifeTown>();
            var record=new System.Text.StringBuilder();
            try
            {
                foreach(var (east,north) in new[]{(-1170155,2025325),(536359,-3086461)})
                {
                    while(!LifeTown.Around(east,north,80,towns)) yield return Frames(1);
                    var town=towns[0];
                    var day=WorldClimate.DayAt(OceanWorld.World,town.East/OceanWorld.Radius,town.North/OceanWorld.Radius,town.Height,0);
                    BinarySystem.Reset(day.Sunrise+day.Length*.17);
                    game.Local.ManualEntry((town.East+62)/OceanWorld.Radius,town.North/OceanWorld.Radius,town.Height+2,Vector3.zero);
                    game.weather.DebugPanel.Set(game,WeatherPreset.Clear);
                    Set("Sun",SolarSystem.Observe(game));
                    var ray=SolarSystem.Surface(OceanWorld.World,town.East/OceanWorld.Radius,town.North/OceanWorld.Radius,town.Height,BinarySystem.Time).Direction;
                    var sun=new Vector2(ray.x,ray.z).normalized;
                    var up=Quaternion.Inverse(game.Rotation)*Vector3.up;
                    void Aim(float back,float above,float fov)
                    {
                        var side=(Vector2)(Quaternion.Euler(0,0,28)*sun)*back;
                        var target=Place(town.East+sun.x*1.0f,town.North+sun.y*1.0f,town.Height-1.7f);
                        var eye=Place(town.East+side.x,town.North+side.y,town.Height+above);
                        game.eyes.fieldOfView=fov;
                        game.eyes.transform.SetPositionAndRotation(eye,Quaternion.LookRotation(target-eye,up));
                    }
                    IEnumerator Run(float seconds)
                    {
                        float end=Time.time+seconds;
                        for(int i=0;Time.time<end || i<60 || UnityEditor.ShaderUtil.anythingCompiling;i++)
                        {
                            game.weather.Simulate(game,1f/60);
                            game.Fauna.Cellars(1f/60);
                            yield return Frames(1);
                        }
                    }
                    int Count(string label,out double places)
                    {
                        int bare=game.Fauna.Colonies.Bread(town,out places);
                        record.AppendLine($"{(town.Alive?"live":"dead")} {label}: {bare} loaves open, places {places:F4}, gap at the garden {GroundLedger.Gap(town.East+sun.x*1.7,town.Height-1.75,town.North+sun.y*1.7)}");
                        Debug.Log("LOOK "+record);
                        return bare;
                    }
                    Aim(4.4f,.3f,50);
                    yield return Run(1);
                    if(Count("before the cut",out _)!=0) throw new InvalidOperationException("Bread in undisturbed sand");
                    var pit=new double3(town.East+sun.x*1.9,town.Height-1.5,town.North+sun.y*1.9);
                    if(!GroundLedger.Submit(new GroundChange(GroundKind.Dig,GroundForm.Round,pit,new float3(sun.x*.6f,0,sun.y*.6f),.75f,0,(uint)game.EcologyTime)))
                        throw new InvalidOperationException("Cut rejected");
                    yield return Run(5);
                    int open=Count("after the cut",out double places);
                    Save(town.Alive?"cellarbread-live":"cellarbread-dead");
                    if(open>0!=town.Alive) throw new InvalidOperationException($"{open} loaves at a town alive {town.Alive}");
                    if(!town.Alive) continue;
                    Aim(2.5f,-.95f,50);
                    yield return Run(.5f);
                    Save("cellarbread-close");
                    game.eyes.transform.position=Place(town.East+180,town.North,town.Height+2);
                    yield return Run(1);
                    if(Count("from 180 m away",out _)!=0) throw new InvalidOperationException("The garden was kept");
                    Aim(4.4f,.3f,50);
                    yield return Run(1.5f);
                    if(Count("back again",out double again)!=open || Math.Abs(places-again)>1e-6) throw new InvalidOperationException("Loaves moved");
                }
            }
            finally
            {
                GroundLog.Restore(prior);
                System.IO.File.WriteAllText(System.IO.Path.Combine(Folder,"cellarbread.txt"),record.ToString());
            }
            game.weather.DebugPanel.Clear();
            game.enabled=true;
        }
    }
}
