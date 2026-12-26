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
            Require(pressure && Shader.GetGlobalFloat("_KestrelWeather")==2 &&
                .5f/scale.y>17.6f && .5f/scale.x>7.25f,"marine mask spans the full Sounder");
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
                for(float z=-17.56f;z<=-9.36f;z+=1f/32)
                for(float x=-2.15f;x<=2.15f;x+=1f/32)
                {
                    var span=At(x,z);
                    if(span.x>.01f || span.y<2.60f) leaks++;
                }
                Require(leaks==0,"ocean excluded from the hold up to the ramp threshold");
                foreach(float side in new[]{-6.6f,6.6f})
                {
                    var pod=At(side,-9);
                    var sea=At(side,-16);
                    Require(pod.x<1 && pod.y>2 && sea.x>sea.y,"water reaches the outside of the cargo pod");
                }
            }

            var rain=game.weather.Contact;
            var ramp=game.CargoRamp;
            bool wet=rain.gameObject.activeSelf;
            try
            {
                rain.gameObject.SetActive(true);
                rain.SetFlow(Vector3.down,new Vector3(0,-15,21));
                Physics.SyncTransforms();
                Require(ramp.Open && !rain.Trace(new(0,1,-19),new(0,1,-16),out _) &&
                    rain.Trace(new(0,7,-15),new(0,1,-15),out var roof) && roof.point.y>3,
                    "rain can cross the open threshold but stops at the roof");
                Require(rain.Trace(new(0,1,-20),new(0,-4,-20),out var slide) && slide.point.y<.05f,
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
