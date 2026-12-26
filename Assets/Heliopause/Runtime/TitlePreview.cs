using System;
using System.Collections.Generic;
using UnityEngine;
using Object=UnityEngine.Object;

namespace Heliopause
{
    // The live cabin, instruments, landing gear and lighting stay in place.
    // Stage only the other hull's visual differences before the first click.
    sealed class TitlePreview : IDisposable
    {
        readonly List<Renderer> hidden=new();
        readonly List<Light> holdLights=new();
        readonly List<(Renderer part,Material original,Material alternate)> paint=new();
        KestrelModel alternate;
        KestrelDrives ports;
        CargoRamp gate;
        public bool SounderSelected {get;private set;}

        public static TitlePreview Prepare(Expedition game)
        {
            var preview=new TitlePreview();
            try
            {
                preview.Stage(game);
                return preview;
            }
            catch(Exception error)
            {
                preview.Dispose();
                Debug.LogError($"Could not prepare the alternate ship. {error}");
                return null;
            }
        }

        void Stage(Expedition game)
        {
            var home=game.Model;
            SounderSelected=home.IsSounder;
            var parent=home.transform.parent;
            alternate=home.IsSounder?KestrelModel.LoadHull(parent):KestrelModel.LoadOverlay(parent);
            alternate.gameObject.SetActive(false);
            var sounder=home.IsSounder?home:alternate;
            foreach(var part in home.Parts)
            {
                if(sounder.Replaces(part)) Hide(part.Renderer);
                else if(part.Material is "K / deep ocean enamel" or "K / ablation shield" or
                    "K / opaline titanium" or "K / burnished petrol")
                {
                    var material=alternate.Finish(part.Material);
                    if(material) paint.Add((part.Renderer,part.Renderer.sharedMaterial,material));
                }
            }
            // Relocated lamps borrow the live circuit's lens properties. They
            // must not bind a second light, power load or damage fixture.
            var lens=new MaterialPropertyBlock();
            foreach(var part in alternate.Parts)
            {
                if(!sounder.Replaces(part)) part.Renderer.enabled=false;
                else if(part.Material is "K / warm locator" or "K / port" or "K / starboard")
                {
                    foreach(var source in home.Parts)
                    {
                        if(source.Name!=part.Name || source.Material!=part.Material || source.Path!=part.Path) continue;
                        source.Renderer.GetPropertyBlock(lens,0);
                        if(!lens.isEmpty) part.Renderer.SetPropertyBlock(lens,0);
                        break;
                    }
                }
            }
            if(home.IsSounder)
            {
                if(game.CargoRamp!=null)
                    foreach(var panel in game.CargoRamp.Root.GetComponentsInChildren<Renderer>(true)) Hide(panel);
                if(game.Bay.CargoDoor!=null)
                    foreach(var panel in game.Bay.CargoDoor.Root.GetComponentsInChildren<Renderer>(true)) Hide(panel);
            }
            else gate=new CargoRamp(alternate.transform,false);
            // Returning to the title can leave the occupied hold behind the
            // aft bulkhead. Its liner and downlights belong to the old ship.
            var hold=game.Rack.Interior;
            if(hold)
            {
                foreach(var part in hold.GetComponentsInChildren<Renderer>(true)) Hide(part);
                foreach(var lamp in hold.GetComponentsInChildren<Light>(true)) if(lamp.enabled) holdLights.Add(lamp);
            }
            Hide(game.weather.exhaust.transform.Find("Ceramic control ports").GetComponent<MeshRenderer>());
            ports=KestrelDrives.BuildPorts(home,alternate.transform,alternate.IsSounder);
        }

        void Hide(Renderer renderer)
        {
            if(!renderer.forceRenderingOff) hidden.Add(renderer);
        }

        public void Select(bool sounder)
        {
            if(sounder==SounderSelected) return;
            SounderSelected=sounder;
            bool swap=sounder==alternate.IsSounder;
            foreach(var renderer in hidden) if(renderer) renderer.forceRenderingOff=swap;
            foreach(var light in holdLights) if(light) light.enabled=!swap;
            foreach(var (renderer,original,other) in paint) if(renderer) renderer.sharedMaterial=swap?other:original;
            alternate.gameObject.SetActive(swap);
        }

        public void Dispose()
        {
            if(alternate)
            {
                Select(!alternate.IsSounder);
                Object.Destroy(alternate.gameObject);
            }
            ports?.Dispose();
            gate?.Dispose();
        }
    }
}
