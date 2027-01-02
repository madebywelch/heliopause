using System.Collections.Generic;
using UnityEngine;
using UnityEngine.Rendering;

namespace Heliopause
{
    public sealed partial class HullDamage
    {
        public readonly struct DamageSite
        {
            public readonly Vector3 Point;
            public readonly string Label;
            public readonly float Radius;
            public readonly bool Critical, Flowing;
            public Color Tone => Critical ? CabinLight.Flare : CabinLight.Cabin;
            public DamageSite(Vector3 point,string label,float radius,bool critical,bool flowing=false)
            {
                Point=point; Label=label; Radius=radius; Critical=critical; Flowing=flowing;
            }
        }

        // Appearance history must never displace actionable faults.
        readonly List<DamageSite> marks=new();
        readonly List<DamageSite> sites=new();
        void Mark(Vector3 point,string label,float radius)
        {
            for(int i=0;i<marks.Count;i++)
            {
                var prior=marks[i];
                if(prior.Label!=label || (prior.Point-point).sqrMagnitude>.30f*.30f) continue;
                if(prior.Radius>=radius) return;
                marks.RemoveAt(i);
                break;
            }
            if(marks.Count==Limit) marks.RemoveAt(0);
            marks.Add(new DamageSite(point,label,radius,false));
        }

        // Rebuild from live components so repairs, detached landing gear and
        // moving fixtures cannot leave stale markers on the overlay.
        public IReadOnlyList<DamageSite> SurveySites(bool operating=false)
        {
            sites.Clear();
            foreach(var hole in openings) sites.Add(new(hole.Point+Carried(hole),hole.Fault,.96f,true,VentFlow(hole,out _)>0));
            for(int i=0;i<broken.Length;i++)
                if(broken[i]) sites.Add(new(gear.Socket(i),"Landing leg broken",.81f,true));
            if(game && game.VesselLights is { NeedsService:true } lights)
                for(int i=0;i<lights.Count;i++)
                    if(lights.Broken(i)) sites.Add(new(lights.Center(i),lights.Label(i),.42f,true));
            if(operating && game && ObservedHull==ShipType.Swift)
            {
                var entry=ObservedHull.Entry;
                if(game.SideHatchOpen)
                    sites.Add(new(new(entry.Out*entry.Seal,1,entry.Z),"Side door open",.84f,false));
                if(game.ObservedRamp!=null && game.RampUnsealed) sites.Add(new(ObservedHull.Aft.Sill,"Ramp open",.84f,false));
                if(!game.EngineOn || Debris)
                    foreach(var outlet in KestrelDrives.VanOutlets)
                        if(outlet.Radius>0)
                            sites.Add(new(outlet.Point,Debris?"Drive lost":"Engine off",.54f,Debris));
            }
            // The guest's own paint history belongs to the parked ship.
            if(guestHull) return sites;
            if(game && game.steps && game.steps.OuterPlate is { } plate)
                foreach(var hit in strikes)
                    if(hit.OuterDoor) sites.Add(new(hit.Point+plate.transform.localPosition,"Door dented",.48f,false));
            for(int i=marks.Count-1;i>=0;i--)
                sites.Add(new(marks[i].Point+Carried(marks[i].Point),marks[i].Label,marks[i].Radius,marks[i].Critical));
            return sites;
        }

        // Where to walk to. Everyone knows where the hatch is.
        internal static string Place(Vector3 p)
        {
            string side=Mathf.Abs(p.x)<1.3f ? p.y>1.4f ? "Crown" : "Keel" :
                (p.x>0 ? "Starboard" : "Port")+(p.y<0 ? ", low" : p.y>2 ? ", high" : "");
            float ahead=p.z-(Kestrel.Active ? Fleet.Active.Entry.Z : -3.32f);
            return side+(Mathf.Abs(ahead)<1.2f ? ", at the side door" :
                $", {Mathf.Abs(ahead):0} m {(ahead>0 ? "forward" : "aft")} of the side door");
        }

        public bool Surveying { get; private set; }
        Material survey,structure;
        readonly Vector4[] anchors=new Vector4[16];
        readonly Dictionary<MeshRenderer,Material[]> surfaces=new();
        readonly List<MeshRenderer> sheets=new();
        readonly List<Material> paint=new();
        Camera observer;
        GroupDetail detail;
        readonly HashSet<MeshRenderer> panels=new();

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
                detail=game.Model.Works?.Detail;
                if(detail!=null) detail.Showing+=ShowDetail;
                foreach(var part in game.Model.Parts)
                {
                    bool shell=game.Model.Type.Skin.Outer(part);
                    if(detail!=null && shell) panels.Add(part.Renderer);
                    Include(part.Renderer,shell);
                }
                // Landing gear replaces the exported parts with articulated rigid groups.
                foreach(var r in game.Model.GetComponentsInChildren<MeshRenderer>(true)) Include(r,false);
                if(game.Cargo.Interior is Transform hold)
                    foreach(var r in hold.GetComponentsInChildren<MeshRenderer>(true)) Include(r,false);
                var ports=game.weather.transform.Find("Ceramic control ports");
                if(ports) Include(ports.GetComponent<MeshRenderer>(),false);
            }
            else
            {
                foreach(var r in skin.GetComponentsInChildren<MeshRenderer>(true)) Include(r,r.name=="Hull");
                foreach(var r in game.avionics.GetComponentsInChildren<MeshRenderer>(true)) Include(r,false);
            }
            PublishSurvey();
        }

        // Keep real articulated renderers in the camera pass. Transient draw
        // submissions disappear on frames when the Game view renders later.
        internal Material[] Finishes(MeshRenderer renderer) =>
            surfaces.TryGetValue(renderer,out var paint)?paint:renderer.sharedMaterials;

        // A lamp can split into several slots while the survey covers its glass.
        internal void SetFinishes(MeshRenderer renderer,Material[] finishes)
        {
            if(!surfaces.ContainsKey(renderer))
            {
                renderer.sharedMaterials=finishes;
                return;
            }
            surfaces[renderer]=finishes;
            Cover(renderer,renderer.sharedMaterial,finishes.Length);
        }

        internal Material Finish(MeshRenderer renderer) =>
            surfaces.TryGetValue(renderer,out var original) && original.Length>0 ? original[0] : renderer.sharedMaterial;

        // A detail change can expose another skin while inspection stays on.
        // The group has chosen it even if the drill string temporarily covers it.
        void ShowDetail(MeshRenderer renderer) => Include(renderer,panels.Contains(renderer),true);

        void Include(MeshRenderer renderer,bool shell,bool chosen=false)
        {
            if(!renderer || surfaces.ContainsKey(renderer)) return;
            if(!chosen && (renderer.forceRenderingOff || !renderer.enabled &&
                !renderer.name.StartsWith("Landing ",System.StringComparison.Ordinal))) return;
            if(shell) sheets.Add(renderer);
            surfaces.Add(renderer,Replace(renderer,shell?structure:survey));
        }

        Material[] Replace(MeshRenderer renderer,Material material)
        {
            var original=renderer.sharedMaterials;
            Cover(renderer,material,original.Length);
            return original;
        }

        void Cover(MeshRenderer renderer,Material material,int count)
        {
            paint.Clear();
            for(int i=0;i<count;i++) paint.Add(material);
            renderer.SetSharedMaterials(paint);
        }

        void LateUpdate()
        {
            if(later.Count>0) later.Dequeue()();
            if(!Surveying) return;
            if(!observer || Debris) { EndSurvey(); return; }
            PublishSurvey();
            // A new tear or a repair can replace a sheet's finish in flight.
            foreach(var renderer in sheets)
                if(renderer && renderer.sharedMaterial!=structure) surfaces[renderer]=Replace(renderer,structure);
        }

        // The ordinary rig carries two lengths at the collar. For inspection
        // put the head first, then each length above it in a single draw.
        Mesh stringMesh;
        MeshRenderer stringView;
        readonly List<MeshRenderer> covered=new();
        int headIndices,pipeIndices,joined;

        void BuildString(TurnstoneModel ship)
        {
            var plan=ship.Plan;
            int level=System.Array.FindIndex(plan.levels,l=>l.whole);
            var pipes=new List<Mesh>();
            var pieces=new List<CombineInstance>();
            foreach(var part in ship.All)
            {
                if(part.Body!="String" || part.Level!=level) continue;
                var mesh=part.Skin.GetComponent<MeshFilter>().sharedMesh;
                if(part.Skin.name=="Drill head")
                    pieces.Add(new CombineInstance { mesh=mesh,transform=Matrix4x4.identity });
                else if(!pipes.Contains(mesh)) pipes.Add(mesh);
            }
            headIndices=0;
            foreach(var head in pieces) headIndices+=(int)head.mesh.GetIndexCount(0);
            pipeIndices=0;
            foreach(var pipe in pipes) pipeIndices+=(int)pipe.GetIndexCount(0);
            for(int i=1;i<=plan.pipe.count;i++)
                foreach(var pipe in pipes)
                    pieces.Add(new CombineInstance { mesh=pipe,transform=Matrix4x4.Translate(Vector3.up*(i*plan.pipe.length)) });
            stringMesh=new Mesh { name="Survey string" };
            stringMesh.CombineMeshes(pieces.ToArray());
            var root=new GameObject("Survey string",typeof(MeshFilter));
            root.transform.SetParent(ship.Rig.At("String"),false);
            root.GetComponent<MeshFilter>().sharedMesh=stringMesh;
            stringView=root.AddComponent<MeshRenderer>();
            stringView.sharedMaterial=structure;
            stringView.shadowCastingMode=ShadowCastingMode.Off;
            stringView.enabled=false;
        }

        void ShowString(TurnstoneModel ship,in WellState well)
        {
            var pipe=ship.Plan.pipe;
            // The animated chuck moves up one stroke at handoff, then
            // descends as the stroke advances. Round out its sub-tick lag.
            float lift=ship.Rig.At("String").localPosition.y/pipe.length;
            int count=Mathf.Clamp(well.Rod+Mathf.RoundToInt(lift+well.StrokeShare),0,pipe.count+1);
            if(count==0) { HideString(); return; }
            if(!stringView) BuildString(ship);
            if(!stringView.enabled)
            {
                foreach(var part in ship.All)
                    if(part.Body=="String" && !part.Skin.forceRenderingOff)
                    {
                        covered.Add(part.Skin);
                        part.Skin.forceRenderingOff=true;
                    }
                stringView.enabled=true;
            }
            var at=stringView.transform;
            if(joined!=count)
            {
                joined=count;
                stringMesh.SetSubMesh(0,new SubMeshDescriptor(0,headIndices+pipeIndices*(count-1)),MeshUpdateFlags.DontRecalculateBounds);
                at.localPosition=new Vector3(pipe.well.x,pipe.tip-count*pipe.length,pipe.well.z);
            }
            // Keep the far end three pixels across without changing its depth.
            float range=Vector3.Distance(observer.transform.position,at.position);
            float span=range*Mathf.Tan(observer.fieldOfView*.5f*Mathf.Deg2Rad);
            float width=Mathf.Max(1,3*span/(Mathf.Max(1,observer.pixelHeight)*pipe.radius));
            at.localScale=new Vector3(width,1,width);
        }

        internal bool SurveyTip(out Vector3 tip)
        {
            tip=default;
            if(!Surveying || !stringView || !stringView.enabled) return false;
            tip=stringView.transform.position;
            return true;
        }

        void HideString()
        {
            if(stringView) stringView.enabled=false;
            foreach(var part in covered) if(part) part.forceRenderingOff=false;
            covered.Clear();
        }

        void PublishSurvey()
        {
            if(observer && game && game.Model && game.Model.Works is TurnstoneModel ship && game.Well is { Attached:true } well)
                ShowString(ship,well);
            else if(stringView && stringView.enabled) HideString();
            SurveySites(operating:true);
            int count=Mathf.Min(anchors.Length,sites.Count);
            for(int i=0;i<count;i++)
            {
                var site=sites[i];
                anchors[i]=new Vector4(site.Point.x,site.Point.y,site.Point.z,site.Critical?site.Radius:-site.Radius);
            }
            survey.SetFloat("_DamageCount",count);
            survey.SetVectorArray("_Anchors",anchors);
            structure.SetFloat("_DamageCount",count);
            structure.SetVectorArray("_Anchors",anchors);
        }

        void EndSurvey()
        {
            if(detail!=null) detail.Showing-=ShowDetail;
            detail=null;
            panels.Clear();
            foreach(var (renderer,original) in surfaces)
                if(renderer && (renderer.sharedMaterial==structure || renderer.sharedMaterial==survey)) renderer.sharedMaterials=original;
            HideString();
            surfaces.Clear();
            sheets.Clear();
            Surveying=false;
        }
        void OnDisable()
        {
            EndSurvey();
            if(stringView) Destroy(stringView.gameObject);
            if(stringMesh) Destroy(stringMesh);
            stringView=null;
            joined=0;
        }
    }

    public sealed partial class Instruments
    {
        readonly Rect[] labels=new Rect[6];

        internal static (bool shop,string first,string second) SurveyRepair(Expedition game)
        {
            var hull=game.damage;
            bool shop=hull.LegsIntact<4 || game.VesselLights?.NeedsService==true;
            bool service=shop || !hull.CanSeal && game.avionics.MapMount && game.Manifest.CanRepair(game)==null;
            if(!service) return default;
            if(game.Manifest.Credits<game.Manifest.RepairCost(game))
                return (shop,"Connect the ship to home power.",$"Ship tab, Mend the ship ({game.RepairKg} kg).");
            return (shop,"On the map, open Ship to repair.",null);
        }

        void DrawDamageSurvey(float w,float h)
        {
            var hull=game.damage;
            var critical=CabinLight.Flare;
            var (shop,repair,extra)=SurveyRepair(game);
            bool leaks=!hull.CanSeal;
            int rows=(leaks?1:0)+(repair!=null?1:0)+(extra!=null?1:0);
            float height=rows==0 ? 85 : 112+24*(rows-1);
            bool flowing=hull.LeakGain>0;
            var accent=flowing ? critical : shop || leaks ? amber : water;
            Fill(25,24,310,height,panel);
            Fill(25,24,3,height,accent);
            Text(42,28,"STRUCTURAL SURVEY",14,accent,284);
            Text(42,50,$"Hull  {hull.Integrity:0.#}%     Gear  {hull.LegsIntact}/4",17,frost,280);
            string pressure=leaks ? hull.LeakCount==1?"1 hole":$"{hull.LeakCount} holes" :
                game.RampUnsealed ? "Stern open" : game.SideHatchOpen ? "Side door open" : "Sealed";
            if(leaks) pressure+=flowing?"   Air flowing":"   No flow";
            Text(42,77,$"{hull.Pressure:0.0} kPa      {pressure}",14,leaks?accent:muted,280);
            float rowY=102;
            if(leaks)
            {
                Text(42,rowY,game.Foam.Filler.CanHint(),14,frost,285);
                rowY+=24;
            }
            if(repair!=null) Text(42,rowY,repair,14,amber,285);
            if(extra!=null) Text(42,rowY+24,extra,14,amber,285);
            var camera=game.eyes;
            int shown=0;
            var sites=hull.SurveySites(operating:true);
            // Name the place of every fault, also of those behind the camera.
            float bottom=24+height+4;
            for(int i=0,listed=0;i<sites.Count && listed<4;i++)
            {
                if(!sites[i].Critical || sites[i].Radius<.6f) continue; // lamps have their own marks
                Fill(25,bottom,310,46,panel);
                Fill(25,bottom,3,46,critical);
                Text(42,bottom+3,sites[i].Label,14,critical,284);
                Text(42,bottom+21,HullDamage.Place(sites[i].Point),13,frost,284);
                bottom+=48;
                listed++;
            }
            for(int index=0;index<sites.Count;index++)
            {
                var site=sites[index];
                var p=camera.WorldToViewportPoint(site.Point);
                float x=p.x*w, y=(1-p.y)*h;
                var tone=site.Tone;
                if(p.z<=0 || x<0 || x>w || y<0 || y>h)
                {
                    // Projection mirrors points behind us. Take the bearing
                    // before perspective division, including at the eye plane.
                    var ray=camera.transform.InverseTransformPoint(site.Point);
                    var direction=new Vector2(ray.x,-ray.y);
                    if(direction.sqrMagnitude<1e-6f) direction=Vector2.right;
                    var center=new Vector2(w*.5f,h*.5f);
                    var pin=center+direction/Mathf.Max(Mathf.Abs(direction.x)/(center.x-36),
                        Mathf.Abs(direction.y)/(center.y-36));
                    if(pin.x<348 && pin.y<bottom+14)
                    {
                        if(pin.x<=37) pin.y=bottom+14;
                        else pin.x=348;
                    }
                    PinOutline(pin,direction,tone,true,false);
                    x=pin.x; y=pin.y;
                }
                else
                {
                    float size=site.Critical?5:2;
                    Fill(x-size-1,y-size-1,size*2+2,size*2+2,ink);
                    Fill(x-size,y-size,size*2,size*2,tone);
                }
                if(shown==labels.Length) continue;
                face.fontSize=14;
                float width=face.CalcSize(new GUIContent(site.Label)).x+22;
                for(int attempt=0;attempt<(site.Critical?6:1);attempt++)
                {
                    bool right=(x<w/2)==(attempt%2==0);
                    float row=attempt<2?0:attempt<4?-32:32;
                    var tag=new Rect(right?x+12:x-12-width,y-14+row,width,28);
                    if(tag.xMin<8 || tag.xMax>w-8 || tag.yMin<8 || tag.yMax>h-8 ||
                        tag.x<339 && tag.y<bottom) continue;
                    bool clear=true;
                    for(int i=0;i<shown;i++) if(labels[i].Overlaps(tag)) { clear=false; break; }
                    if(!clear) continue;
                    labels[shown++]=tag;
                    Fill(tag.x,tag.y,tag.width,tag.height,panel);
                    Fill(right?tag.x:tag.xMax-2,tag.y,2,tag.height,tone);
                    Text(tag.x,tag.y,site.Label,14,tone,width,true);
                    break;
                }
            }
        }
    }
}
