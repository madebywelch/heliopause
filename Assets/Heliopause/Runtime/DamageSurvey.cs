using System.Collections.Generic;
using UnityEngine;

namespace Heliopause
{
    public sealed partial class HullDamage
    {
        internal readonly struct DamageSite
        {
            public readonly Vector3 Point;
            public readonly string Label;
            public readonly float Radius;
            public readonly bool Critical;
            public DamageSite(Vector3 point,string label,float radius,bool critical)
            {
                Point=point; Label=label; Radius=radius; Critical=critical;
            }
        }

        // Contacts and openings share one station when a dent becomes a breach.
        // Keep the actionable fault in front of any earlier cosmetic marks.
        readonly List<DamageSite> sites=new();
        internal IReadOnlyList<DamageSite> Sites => sites;
        void Mark(Vector3 point,string label,float radius,bool critical=false)
        {
            for(int i=0;i<sites.Count;i++)
            {
                var prior=sites[i];
                if((prior.Point-point).sqrMagnitude>.30f*.30f) continue;
                if(prior.Critical && !critical || critical==prior.Critical && prior.Radius>=radius) return;
                sites.RemoveAt(i);
                break;
            }
            var site=new DamageSite(point,label,radius,critical);
            if(critical) sites.Insert(0,site);
            else sites.Add(site);
        }

        public bool Surveying { get; private set; }
        Material survey,structure;
        readonly Vector4[] anchors=new Vector4[16];
        readonly Dictionary<MeshRenderer,Material[]> surfaces=new();
        readonly List<MeshRenderer> sheets=new();
        readonly List<Material> paint=new();
        Camera observer;

        public void SetSurvey(Expedition game,bool held)
        {
            bool active=held && !game.AtTitle && !game.Lost && !game.Paused && game.Crew?.Visiting!=true;
            if(active==Surveying) return;
            if(!active) { EndSurvey(); return; }
            if(!survey)
            {
                var shader=Resources.Load<Shader>("DamageSurvey");
                if(!shader || !shader.isSupported) return;
                survey=new Material(shader);
                structure=new Material(shader);
                structure.SetFloat("_Stations",Kestrel.Active?.87f:1.33f);
                structure.SetFloat("_Shell",1);
            }
            observer=game.eyes;
            Surveying=true;
            if(game.Model!=null)
            {
                foreach(var part in game.Model.Parts)
                {
                    bool shell=part.Path=="Kestrel/Upper aeroshell" || part.Path=="Kestrel/Lower monocoque";
                    Include(part.Renderer,shell);
                }
                // Landing gear replaces the exported parts with articulated rigid groups.
                foreach(var r in game.Model.GetComponentsInChildren<MeshRenderer>(true)) Include(r,false);
                var ports=game.weather.transform.Find("Ceramic control ports");
                if(ports) Include(ports.GetComponent<MeshRenderer>(),false);
            }
            else
            {
                foreach(var r in skin.GetComponentsInChildren<MeshRenderer>(true)) Include(r,r.name=="Hull");
                foreach(var r in game.avionics.GetComponentsInChildren<MeshRenderer>(true)) Include(r,false);
            }
        }

        // Keep real articulated renderers in the camera pass. Transient draw
        // submissions disappear on frames when the Game view renders later.
        internal Material[] Finishes(MeshRenderer renderer) =>
            surfaces.TryGetValue(renderer,out var paint)?paint:renderer.sharedMaterials;

        void Include(MeshRenderer renderer,bool shell)
        {
            if(!renderer || renderer.forceRenderingOff || surfaces.ContainsKey(renderer)) return;
            if(!renderer.enabled && !renderer.name.StartsWith("Landing ",System.StringComparison.Ordinal)) return;
            if(shell) sheets.Add(renderer);
            surfaces.Add(renderer,Replace(renderer,shell?structure:survey));
        }

        Material[] Replace(MeshRenderer renderer,Material material)
        {
            var original=renderer.sharedMaterials;
            paint.Clear();
            for(int i=0;i<original.Length;i++) paint.Add(material);
            renderer.SetSharedMaterials(paint);
            return original;
        }

        void LateUpdate()
        {
            if(!Surveying) return;
            if(!observer || Debris) { EndSurvey(); return; }
            if(game && game.VesselLights is { NeedsService:true } lights)
                for(int i=0;i<lights.Count;i++)
                    if(lights.Broken(i)) Mark(lights.Center(i),lights.Label(i),.42f,true);
            int count=Mathf.Min(anchors.Length,sites.Count);
            for(int i=0;i<count;i++)
            {
                var site=sites[i];
                anchors[i]=new Vector4(site.Point.x,site.Point.y,site.Point.z,site.Radius);
            }
            survey.SetFloat("_DamageCount",count);
            survey.SetVectorArray("_Anchors",anchors);
            structure.SetFloat("_DamageCount",count);
            structure.SetVectorArray("_Anchors",anchors);
            // A new tear or a repair can replace a sheet's finish in flight.
            foreach(var renderer in sheets)
                if(renderer && renderer.sharedMaterial!=structure) surfaces[renderer]=Replace(renderer,structure);
        }

        void EndSurvey()
        {
            foreach(var (renderer,original) in surfaces)
                if(renderer && (renderer.sharedMaterial==structure || renderer.sharedMaterial==survey)) renderer.sharedMaterials=original;
            surfaces.Clear();
            sheets.Clear();
            Surveying=false;
        }
        void OnDisable() => EndSurvey();
    }

    public sealed partial class Instruments
    {
        readonly Rect[] labels=new Rect[6];

        void DrawDamageSurvey(float w,float h)
        {
            var hull=game.damage;
            Fill(25,24,284,85,panel);
            Fill(25,24,3,85,hull.CanSeal?water:amber);
            Text(42,28,"STRUCTURAL SURVEY",14,water,250);
            Text(42,50,$"Hull  {hull.Integrity:0.#}%     Gear  {hull.LegsIntact}/4",17,frost,250);
            string pressure=hull.CanSeal?game.DoorOpen?"Hatch open":"Sealed":$"{hull.LeakCount} open";
            Text(42,77,$"{hull.Pressure:0.0} kPa      {pressure}",14,hull.CanSeal?muted:amber,250);
            var camera=game.eyes;
            int shown=0;
            foreach(var site in hull.Sites)
            {
                var p=camera.WorldToViewportPoint(site.Point);
                if(p.z<=0 || p.x<0 || p.x>1 || p.y<0 || p.y>1) continue;
                float x=p.x*w, y=(1-p.y)*h;
                var tone=site.Critical?new Color(1,.39f,.25f):amber;
                Fill(x-5,y-5,10,10,ink);
                Fill(x-3,y-3,6,6,tone);
                if(shown==labels.Length) continue;
                face.fontSize=14;
                float width=face.CalcSize(new GUIContent(site.Label)).x+22;
                var tag=new Rect(x<w/2?x+10:x-10-width,y-14,width,28);
                if(tag.yMin<10 || tag.yMax>h-10 || tag.x<313 && tag.y<112) continue;
                bool clear=true;
                for(int i=0;i<shown;i++) if(labels[i].Overlaps(tag)) { clear=false; break; }
                if(!clear) continue;
                labels[shown++]=tag;
                Fill(tag.x,tag.y,tag.width,tag.height,panel);
                Text(tag.x,tag.y,site.Label,14,tone,width,true);
            }
        }
    }
}
