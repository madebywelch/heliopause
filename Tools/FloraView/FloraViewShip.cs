using System;
using UnityEngine;
using Object = UnityEngine.Object;

namespace Heliopause
{
    // Use the flight model in its authored, landed rest pose. This display
    // never instantiates a pilot, gameplay controller, collider or audio source.
    internal sealed class FloraViewShip
    {
        readonly KestrelModel ship;
        readonly Texture2D shell;

        public Bounds Bounds { get; }
        public int Triangles { get; }

        public FloraViewShip(Transform parent)
        {
            ship=KestrelModel.Load(parent);
            var bounds=ship.Parts[0].Bounds;
            int panes=0;
            foreach(var part in ship.Parts)
            {
                bounds.Encapsulate(part.Bounds);
                Triangles+=(int)part.Mesh.GetIndexCount(0)/3;
                if(part.Material=="K / silica laminate" &&
                   part.Renderer.sharedMaterial.shader.name=="Heliopause/Pressure glass") panes++;
            }
            if(panes!=2 || bounds.size.z<26 || bounds.size.y<5)
                throw new InvalidOperationException($"Incomplete Kestrel display, {panes} panes, {bounds.size} m");
            Bounds=bounds;
            // The stairs are in their landed pose, so park the outer
            // wind shutter in its jambs while the pressure door stays shut.
            var shutter=BoardingSteps.BuildShutter(ship.transform,ship,p=>p.Transform);
            BoardingSteps.OpenShutter(shutter,1);
            shell=WeatherShell.Build(ship);
            Debug.Log($"VIEWER Kestrel {ship.Parts.Count} meshes, {Triangles} triangles, {panes} panes, {bounds.size:F3} m");
        }

        public void Show(bool visible)
        {
            ship.gameObject.SetActive(visible);
            Shader.SetGlobalTexture("_PressureShell",visible?shell:null);
            Shader.SetGlobalFloat("_KestrelWeather",visible?1:0);
            Shader.SetGlobalVector("_FlightRotation",new Vector4(0,0,0,1));
            Shader.SetGlobalTexture("_PaneRain",Texture2D.blackTexture);
        }

        public void Dispose()
        {
            Shader.SetGlobalFloat("_KestrelWeather",0);
            Shader.SetGlobalTexture("_PressureShell",null);
            Object.Destroy(shell);
        }
    }
}
