using UnityEngine;
using UnityEngine.Rendering;

namespace Heliopause
{
    public static partial class FreightChecks
    {
        static void CheckSternWeather()
        {
            var pressure=Shader.GetGlobalTexture("_PressureShell");
            var scale=Shader.GetGlobalVector("_PressureScale");
            Require(pressure && Shader.GetGlobalFloat("_KestrelWeather")==game.Hull.ShellKind &&
                .5f/scale.y>game.Hull.Size.z/2 && .5f/scale.x>game.Hull.Size.x/2,"marine mask spans the Dray");
            if(SystemInfo.supportsAsyncGPUReadback)
            {
                var read=AsyncGPUReadback.Request(pressure,0);
                read.WaitForCompletion();
                Require(!read.hasError,"read marine sections from GPU");
                var sections=read.GetData<Vector2>();
                Vector2 At(float x,float z) =>
                    sections[Mathf.FloorToInt((.5f+z*scale.y)*pressure.height)*pressure.width+
                        Mathf.FloorToInt((.5f+x*scale.x)*pressure.width)];
                int leaks=0;
                for(float z=-8.3f;z<=4.3f;z+=1f/32)
                for(float x=-2.1f;x<=2.1f;x+=1f/32)
                {
                    var span=At(x,z);
                    if(span.x>.01f || span.y<2.60f) leaks++;
                }
                Require(leaks==0,"ocean excluded from the hold up to the ramp threshold");
            }

            var rain=game.weather.Contact;
            var ramp=game.CargoRamp;
            bool wet=rain.gameObject.activeSelf;
            try
            {
                rain.gameObject.SetActive(true);
                rain.SetFlow(Vector3.down,new Vector3(0,-15,21));
                Physics.SyncTransforms();
                var opening=ramp.Sill+Vector3.up;
                bool blocked=rain.Trace(opening+Vector3.back*1.5f,opening+Vector3.forward*1.5f,out var hit);
                Require(ramp.Open && !blocked,blocked ?
                    $"rain blocked by {hit.collider.name} at {hit.point:F3}, sill {ramp.Sill:F3}" : "rain can cross the open threshold");
                Require(rain.Trace(new(0,7,-5),new(0,1,-5),out var roof) && roof.point.y>=game.Hull.Walls.Dry[1].max.y,
                    "the roof keeps rain above the hold");
                Require(rain.Trace(new(0,1,-11),new(0,-4,-11),out var slide) && slide.point.y<.05f,
                    "rain lands on the extended deck");
                int entered=rain.IngressCount,deck=rain.DeckHits;
                for(int i=0;i<60;i++) rain.SimulateDrops(1f/60);
                Require(rain.IngressCount>entered && rain.DeckHits>deck,
                    "following wind carries droplets into the hold and onto the floor");
            }
            finally
            {
                rain.gameObject.SetActive(wet);
            }
        }
    }
}
