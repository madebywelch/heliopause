using System;
using UnityEngine;
using Object = UnityEngine.Object;

namespace Heliopause
{
    // Use the flight joints to inspect the range of motion. This display
    // never instantiates a pilot, gameplay controller, collider or audio source.
    internal sealed class FloraViewShip
    {
        readonly KestrelModel ship;
        readonly Texture2D shell;
        readonly BoardingLadder ladder;
        readonly Transform[] shutter;

        public Bounds Bounds { get; }
        public int Triangles { get; }

        public FloraViewShip(Transform parent)
        {
            ship=KestrelModel.Load(parent,ShipType.Kestrel);
            var bounds=ship.Parts[0].Bounds;
            int panes=0;
            foreach(var part in ship.Parts)
            {
                bounds.Encapsulate(part.Bounds);
                if(part.Material=="K / silica laminate" &&
                   part.Renderer.sharedMaterial.shader.name=="Heliopause/Pressure glass") panes++;
            }
            if(panes!=2 || bounds.size.z<26 || bounds.size.y<5)
                throw new InvalidOperationException($"Incomplete {ship.name} display, {panes} panes, {bounds.size} m");
            Bounds=bounds;
            ladder=new BoardingLadder(ship.transform,ship.Type);
            shutter=BoardingSteps.BuildShutter(ship.transform,ship,p=>p.Transform);
            foreach(var mesh in ship.GetComponentsInChildren<MeshFilter>())
                Triangles+=(int)mesh.sharedMesh.GetIndexCount(0)/3;
            shell=WeatherShell.Build(ship);
            Debug.Log($"VIEWER {ship.name} {ship.Parts.Count} meshes, {Triangles} triangles, {panes} panes, {bounds.size:F3} m");
        }

        public void Pose(float stairs)
        {
            BoardingSteps.OpenShutter(shutter,stairs);
            ladder.Pose(Mathf.Clamp01(stairs*3),Mathf.InverseLerp(.2f,1,stairs),ladder.Full);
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
            ladder.Dispose();
            Shader.SetGlobalFloat("_KestrelWeather",0);
            Shader.SetGlobalTexture("_PressureShell",null);
            Object.Destroy(shell);
        }
    }
}
