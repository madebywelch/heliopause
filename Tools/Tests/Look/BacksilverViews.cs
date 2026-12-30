using System;
using System.Collections;
using UnityEngine;

namespace Heliopause
{
    // Vesper seed 1214609885. The hp-j6uy shore has open surf. This creek has rock shelter.
    public static partial class LookViews
    {
        [LookView("backsilver-marsh")]
        static IEnumerator BacksilverMarsh(Vector3 spot,Vector3 light) => BacksilverSurf(spot,light);

        [LookView("backsilver")]
        static IEnumerator BacksilverSurf(Vector3 spot,Vector3 light)
        {
            Helmet(false);
            game.enabled=false;
            Time.captureDeltaTime=1f/30;
            OceanWorld.World=0;
            double globe=OceanWorld.Radius;
            BacksilverChecks.Sites();
            const double x=-25620.423,z=-13885.022;
            var away=new Vector2(-.45f,.89f).normalized;
            var along=new Vector2(away.y,-away.x);
            BinarySystem.Reset(Hour(new Strand{East=x,North=z,Out=away},.55f,.8f,-.2f));
            // Keep the ship outside both frames.
            double sx=x-42*along.x-24*away.x,sz=z-42*along.y-24*away.y;
            game.Local.ManualEntry(sx/globe,sz/globe,Mathf.Max(0,OceanWorld.Height(sx,sz))+3,Vector3.zero);
            game.StopTurn(Quaternion.identity);
            game.weather.DebugPanel.Set(game,WeatherPreset.Clear);
            IEnumerator Run(int frames)
            {
                for(int i=0;i<frames || UnityEditor.ShaderUtil.anythingCompiling;i++)
                {
                    game.weather.Simulate(game,1f/30);
                    yield return Frames(1);
                }
            }
            yield return Run(200);
            game.transform.position=Place(sx,sz,OceanWorld.Height(sx,sz)+1);
            if(!OceanWorld.TryFloor(x,z,out float ground)) throw new InvalidOperationException("Bed did not stream");
            var plants=game.weather.GetComponent<FloraField>();
            if(!(ground< -OpenOcean.Draft) || plants.silver.Count==0)
                throw new InvalidOperationException($"Missing Backsilver creek on Vesper {ReliefMap.Revision}, bed {ground}");
            Log($"Backsilver seed {OceanWorld.Seed(0)} at {x:F3},{z:F3} depth {-ground-OpenOcean.Draft:F3} fetch {OceanWorld.Coast(x,z).y:F3} out {away}");
            Vector3 At(float outwards,float side,float up) =>
                Place(x+outwards*away.x+side*along.x,z+outwards*away.y+side*along.y,ground+up);
            IEnumerator Aim(Vector3 eye,Vector3 mark,float fov)
            {
                game.eyes.transform.SetPositionAndRotation(eye,Quaternion.LookRotation(mark-eye,Plumb));
                game.eyes.fieldOfView=fov;
                yield return Run(60);
            }
            yield return Aim(At(-3,5,9),At(1,0,.1f),53);
            Save("backsilver-flight");
            float side=OceanWorld.OverlapsRock(x+along.x*2,z+along.y*2,.45f)?-1:1;
            yield return Aim(At(-.65f,side*2.1f,1.4f),At(.32f,0,.15f),55);
            Save("backsilver-crescent");
            int named=0;
            foreach(var plant in plants.silver)
            {
                Vector3 foot=Place(plant.x+.1*plant.away.x,plant.z+.1*plant.away.y,plant.bed),top=Place(plant.x+.1*plant.away.x,plant.z+.1*plant.away.y,plant.bed+1.6f);
                if(plants.Identify(new Ray(top,(foot-top).normalized),1.65f,out var name,out _,out _) && name=="Backsilver") named++;
            }
            Log($"Backsilver named on {named} of {plants.silver.Count} plants");
            if(named<.8f*plants.silver.Count || named==0) throw new InvalidOperationException("The scanner does not name Backsilver");
            if(Only=="backsilver")
            {
                for(int k=0;k<14;k++) { Save($"backsilver-wave-{k:D2}"); yield return Run(15); }
                yield return Aim(At(.15f,side*.95f,.9f),At(.1f,0,.16f),50);
                for(int k=0;k<8;k++) { Save($"backsilver-near-{k:D2}"); yield return Run(30); }
                var field=game.weather.GetComponent<FloraField>();
                foreach(var (lod,back,high) in new[] {(1,6f,6f),(2,14f,15f)})
                {
                    yield return Aim(At(back,0,high),At(0,0,.1f),lod==1 ? 32 : 16);
                    Save($"backsilver-{back:F0}m-detail-0");
                    try
                    {
                        field.SilverDetail(lod);
                        yield return Run(2);
                        Save($"backsilver-{back:F0}m-detail-{lod}");
                    }
                    finally { field.SilverDetail(0); }
                }
            }
            BacksilverChecks.Continue(game,x,z);
            Time.captureDeltaTime=0;
        }
    }
}
