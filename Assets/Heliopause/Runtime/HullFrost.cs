using System;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.Rendering;

namespace Heliopause
{
    public sealed partial class HullDamage
    {
        internal IceLoad Ice;
    }

    // Coverage of the cold skin and the independently heated drive jackets.
    // Integrate deposition on bare metal and ablation on ice analytically so
    // fast-forward and long frames cannot overshoot the available surface.
    internal struct IceLoad
    {
        internal float Hull {get;private set;}
        internal float Engines {get;private set;}
        internal ushort Packed => (ushort)((int)Math.Round(Hull*255) | (int)Math.Round(Engines*255)<<8);
        internal IceLoad(ushort packed)
        {
            Hull=(packed&255)/255f;
            Engines=(packed>>8)/255f;
        }

        static float Film(float ice,float dt,float deposit,float melt)
        {
            float rate=deposit+melt;
            if(rate<=0) return ice;
            double equilibrium=deposit/rate;
            return (float)(equilibrium+(ice-equilibrium)*Math.Exp(-dt*rate));
        }

        internal void Advance(float dt,float frost,float moisture,float density,float flux,float drive)
        {
            if(!(dt>0) || !float.IsFinite(dt+frost+moisture+density+flux+drive)) return;
            float cold=Math.Clamp(frost,0,1);
            float air=Math.Clamp(density,0,1);
            float heat=Math.Clamp(flux,0,1);
            float engines=Math.Clamp(drive,0,1);
            float deposit=.038f*cold*Math.Clamp(moisture,0,1)*air*Math.Max(0,1-heat*9);
            float melt=.085f*air*(1-cold)+2.5f*heat;
            Hull=Film(Hull,dt,deposit,melt);
            Engines=Film(Engines,dt,deposit*Math.Max(0,1-4*engines),melt+.85f*engines);
        }
    }

    internal sealed class HullFrost : IDisposable
    {
        readonly List<(MeshRenderer face,MeshFilter filter,int slot,bool engine)> surfaces=new();
        Material material;
        MaterialPropertyBlock hull,drives;
        KestrelModel bound;
        Habitat climate;
        int world=-1;
        float refresh;

        void Weather(Expedition game,float dt,float flux)
        {
            var air=game.weather.Airflow;
            float height=game.Altitude;
            float damp=0;
            float density=game.InOrbit?0:air.Density;
            if(density>0 && height<air.CloudTop+300)
            {
                refresh-=dt;
                if(refresh<=0 || world!=OceanWorld.World)
                {
                    world=OceanWorld.World;
                    refresh=.5f;
                    double east=game.Latitude*OceanWorld.Radius,north=game.SurfaceAngle*OceanWorld.Radius;
                    float ground=Math.Max(0,OceanWorld.Height(east,north));
                    climate=Habitat.Sample(east,north,ground,Vector3.up);
                }
                float mist=air.Coverage*Mathf.InverseLerp(air.CloudBase-200,air.CloudBase+100,height);
                float dew=Mathf.InverseLerp(.27f,.72f,climate.Moisture)*(1-Mathf.InverseLerp(0,600,height-climate.Elevation));
                damp=Math.Max(Math.Max(air.Rain,mist),game.Afloat?1:dew*.8f)*
                    (1-Mathf.InverseLerp(air.CloudTop,air.CloudTop+300,height));
            }
            else
            {
                // Above the wet layer the last sampled ground temperature
                // no longer applies. Only engine and entry heat shed the film.
                refresh=0;
                density=0;
            }
            game.damage.Ice.Advance(dt,climate.Zone.Frost,damp,density,flux,.25f*game.EngineSpool+.75f*game.Output);
        }

        internal void Tick(Expedition game,float dt,float flux)
        {
            if(game.AtTitle || !game.damage) return;
            var crew=game.Crew;
            bool aboard=crew?.Visiting==true;
            if(!aboard && (!game.Halted || crew?.Active==true)) Weather(game,dt,flux);
            var ice=aboard?new IceLoad(crew.Get<CrewDamage>()?.For(crew.Me.Aboard)?.Ice??0):game.damage.Ice;
            if(ice.Packed==0 || game.damage.Surveying) return;
            var model=aboard?crew.Deck:game.Model;
            if(bound!=model || surfaces.Count==0)
            {
                surfaces.Clear();
                bound=model;
                if(model)
                {
                    foreach(var part in model.Parts) Bind(part,part.Renderer,model.Type.Skin);
                    // The visited deck borrows unchanged fittings from home.
                    if(model!=game.Model)
                        foreach(var part in game.Model.Parts) Bind(part,part.Renderer,game.Model.Type.Skin);
                }
                else BindLegacy(game.damage.skin.transform);
                if(game.steps.Ladder is { } ladder) Bind(ladder.Skin);
            }
            Draw(ice,game.ObservedRamp as CargoRamp);
        }

        internal void Bind(KestrelModel.Part part,MeshRenderer renderer,HullSkin skin)
        {
            bool engine=skin.Engine(part) && (skin.Weathers(part) || part.Material=="Kestrel  /  Drive  /  Satin titanium");
            if(engine || skin.Outer(part) && skin.Weathers(part))
                surfaces.Add((renderer,renderer.GetComponent<MeshFilter>(),0,engine));
        }

        // A hull that says itself which of its paint lies outside.
        internal void Bind(IEnumerable<MeshRenderer> skin)
        {
            foreach(var face in skin) surfaces.Add((face,face.GetComponent<MeshFilter>(),0,false));
        }

        internal void BindLegacy(Transform skin)
        {
            if(surfaces.Count>0) return;
            foreach(Transform part in skin)
            {
                if(part.name is not ("Hull" or "VectorDrive" or "Nozzles")) continue;
                var renderer=part.GetComponent<MeshRenderer>();
                var filter=part.GetComponent<MeshFilter>();
                if(!renderer || !filter) continue;
                var finishes=renderer.sharedMaterials;
                for(int i=0;i<finishes.Length;i++)
                    if(finishes[i] && finishes[i].name is "HullIvory" or "HullBone" or "HullDark" or "HullOrange" or "HullAlloy" or "HullIron")
                        surfaces.Add((renderer,filter,i,part.name!="Hull"));
            }
        }

        internal void Draw(IceLoad ice,CargoRamp ramp,float visibility=1)
        {
            if(ice.Packed==0) return;
            if(!material)
            {
                material=new Material(Resources.Load<Shader>("HullFrost"));
                hull=new MaterialPropertyBlock();
                drives=new MaterialPropertyBlock();
            }
            hull.SetFloat("_Ice",ice.Hull);
            drives.SetFloat("_Ice",ice.Engines);
            material.SetFloat("_Visibility",visibility);
            var draw=new RenderParams(material) { shadowCastingMode=ShadowCastingMode.Off };
            void Coat(MeshRenderer face,MeshFilter filter,int slot,bool engine)
            {
                if((engine?ice.Engines:ice.Hull)<.002f || !face || !face.enabled || face.forceRenderingOff ||
                    !face.gameObject.activeInHierarchy || !filter) return;
                var mesh=filter.sharedMesh;
                if(!mesh || slot>=mesh.subMeshCount) return;
                draw.matProps=engine?drives:hull;
                Graphics.RenderMesh(draw,mesh,slot,face.transform.localToWorldMatrix);
            }
            foreach(var (face,filter,slot,engine) in surfaces) Coat(face,filter,slot,engine);
            if(ramp!=null)
            {
                if(ramp.HoodShield) Coat(ramp.HoodShield,ramp.HoodShield.GetComponent<MeshFilter>(),CargoRamp.Enamel,false);
                if(ramp.RampShield) Coat(ramp.RampShield,ramp.RampShield.GetComponent<MeshFilter>(),CargoRamp.Enamel,false);
            }
        }

        public void Dispose()
        {
            if(material) UnityEngine.Object.Destroy(material);
            material=null;
        }
    }
}
