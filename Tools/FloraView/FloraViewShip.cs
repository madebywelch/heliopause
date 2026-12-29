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
        readonly CargoRamp gate;
        readonly float incline;
        public float FloorRadius {get;}

        public Bounds Bounds { get; }
        public int Triangles { get; }

        public FloraViewShip(Transform parent,ShipType type)
        {
            ship=KestrelModel.Load(parent,type);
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
            ladder=new BoardingLadder(ship.transform,type);
            shutter=BoardingSteps.BuildShutter(ship.transform,ship,p=>p.Transform);
            if(type.Stern)
            {
                new CargoInterior(ship.transform,false);
                gate=new CargoRamp(ship.transform,false);
                // Use the actual tread tip. The studio surface has no terrain collider.
                float flat=0,steep=35;
                for(int i=0;i<12;i++)
                {
                    float trial=(flat+steep)*.5f;
                    gate.Pose(1,trial);
                    if(gate.Tip.y<bounds.min.y+.039f) steep=trial;
                    else flat=trial;
                }
                incline=flat;
                FloorRadius=bounds.center.z-gate.Tip.z+2;
            }
            foreach(var mesh in ship.GetComponentsInChildren<MeshFilter>())
                Triangles+=(int)mesh.sharedMesh.GetIndexCount(0)/3;
            shell=WeatherShell.Build(ship);
            Debug.Log($"VIEWER {ship.name} {ship.Parts.Count} meshes, {Triangles} triangles, {panes} panes, {bounds.size:F3} m");
        }

        public void Pose(float stairs,float ramp)
        {
            BoardingSteps.OpenShutter(shutter,stairs);
            ladder.Pose(Mathf.Clamp01(stairs*3),Mathf.InverseLerp(.2f,1,stairs),BoardingLadder.Full);
            gate?.Pose(ramp,incline);
            WeatherShell.Gate(gate);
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
            gate?.Dispose();
            Shader.SetGlobalFloat("_KestrelWeather",0);
            Shader.SetGlobalTexture("_PressureShell",null);
            Object.Destroy(shell);
        }
    }
}
