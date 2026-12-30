using System;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.Rendering;
using static Heliopause.OceanWorld;

namespace Heliopause
{
    internal sealed partial class LifeTown
    {
        // Count local dawns as Stovecushion does. The forecast's length varies
        // through the orbit, so only use it for the fraction of a turn.
        double? dawnPhase;
        internal int PaneDay(in WorldClimate.Day day)
        {
            if(!dawnPhase.HasValue)
            {
                var start=WorldClimate.DayAt(Ochre,East/RadiusOf(Ochre),North/RadiusOf(Ochre),Height,0);
                dawnPhase=start.Sunrise/start.Length;
            }
            return (int)Math.Round(day.Epoch/SolarSystem.DayOf(Ochre)+day.Sunrise/day.Length-dawnPhase.Value);
        }

        int rainEvening=int.MinValue;
        bool rain;

        internal bool PaneRain(int evening,in WorldClimate.Day day,double weather)
        {
            if(evening!=rainEvening)
            {
                rain=Rained(day,weather-day.Epoch);
                rainEvening=evening;
            }
            return rain;
        }

        // Refine both local openings, since the forecast rate changes over a turn.
        // A shower after opening belongs to tomorrow, even for a late arrival.
        internal bool Rained(in WorldClimate.Day day,double lead)
        {
            double lat=East/RadiusOf(Ochre),lon=North/RadiusOf(Ochre);
            double OpeningAt(double t)
            {
                for(int i=0;i<3 && t>0;i++)
                {
                    var d=WorldClimate.DayAt(Ochre,lat,lon,Height,t);
                    t+=d.Sunrise-d.Length+PanewortPlant.FirstHour*3600;
                }
                return Math.Max(0,t);
            }
            double end=OpeningAt(day.Epoch);
            if(end+lead<=0) return false;
            double start=OpeningAt(end-day.Length);
            var point=PointOn(Ochre,lat,lon);
            // Fixed storm-clock samples, with the same liquid cutoff as StormExposure.
            const int step=10*60;
            const float wet=.005f;
            for(double t=Math.Max(0,Math.Ceiling((start+lead)/step)*step);t<end+lead;t+=step)
            {
                var front=new Squall.FrontReading(Ochre,point,(float)t,Height,natural:true);
                if(front.Rain<=wet) continue;
                float air=SnowReading.Temperature(Ochre,East,North,Height,Height,t-lead);
                if(front.Rain*SnowReading.Rise(.3f,2.8f,air)>wet) return true;
            }
            return false;
        }
    }

    public sealed partial class FloraField
    {
        const int PaneForms=PanewortPlant.Largest+1;
        const int Crack=4*PaneForms,Blossom=Crack+1,Nut=Crack+2;

        readonly struct PaneRoot
        {
            internal readonly double x,z;
            internal readonly float y,lod;
            internal readonly Quaternion turn;
            internal readonly uint site;
            internal readonly int form,cell;

            internal PaneRoot(double x,double z,float y,Vector3 normal,uint site,int cell)
            {
                (this.x,this.z,this.y,this.site)=(x,z,y,site);
                this.cell=cell;
                turn=PanewortPlant.Turn(site,normal);
                form=PanewortPlant.Form(site);
                lod=Hash(site+6);
            }
        }

        sealed class PaneBed
        {
            internal readonly LifeTown town;
            internal readonly List<PaneRoot> roots=new();
            internal readonly MaterialPropertyBlock props=new(),bare=new();
            // Roots beside a dig, see FloraPaneShaft.
            internal readonly List<PaneShaft> shafts=new();
            internal readonly HashSet<int> dug=new();
            internal GroundLedger.World ground;
            internal int opened,surveyed,next;
            int cursor;

            internal PaneBed(LifeTown town) => this.town=town;

            internal void Grow(double until)
            {
                while(cursor<LifeTown.Roots)
                {
                    if((cursor&15)==0 && Time.realtimeSinceStartupAsDouble>=until) return;
                    int cell=LifeTown.Cell(cursor);
                    if(!town.Root(cursor++,out double dx,out double dz,out uint site)) continue;
                    double x=town.East+dx,z=ImpactField.Wrap(Ochre,town.North+dz);
                    if(town.Grows(x,z) && TryLand(x,z,out float deck,out var normal))
                        roots.Add(new PaneRoot(x,z,deck+LandingGear.Feet[0].y,normal,site,cell));
                }
            }
        }

        readonly List<LifeTown> bedTowns=new();
        readonly List<PaneBed> beds=new();
        readonly Mesh[] panes=new Mesh[Nut+1];
        readonly List<Matrix4x4>[] panePoses=new List<Matrix4x4>[Nut+1];
        readonly Mesh[] paneShades=new Mesh[PaneForms];
        Material glass,hem;
        Texture2D quartz;

        // A 360 m survey square intersects at most four 512 m LifeTown plots.
        // Each strip has one texel per half-metre Grow cell, including empty cells.
        readonly Vector4[] paneCentres=new Vector4[4];
        Color32[] panePixels;
        Texture2D paneMap;
        static readonly int PaneCount=Shader.PropertyToID("_PaneBedCount");

        void ClearBeds()
        {
            Shader.SetGlobalInteger(PaneCount,0);
            if(paneMap) Destroy(paneMap);
            panePixels=null;
            bedTowns.Clear();
            beds.Clear();
            if(glass) Destroy(glass);
            if(hem) Destroy(hem);
            if(quartz) Destroy(quartz);
            foreach(var mesh in panes) if(mesh) Destroy(mesh);
            foreach(var mesh in paneShades) if(mesh) Destroy(mesh);
            ClearShafts();
            glass=null;
        }

        void SurveyBeds()
        {
            LifeTown.Around(east,north,180,bedTowns);
            for(int i=beds.Count-1;i>=0;i--)
                if(!bedTowns.Contains(beds[i].town)) beds.RemoveAt(i);
            double until=Time.realtimeSinceStartupAsDouble+.001;
            foreach(var town in bedTowns)
            {
                PaneBed bed=null;
                foreach(var known in beds) if(known.town==town) bed=known;
                if(bed==null) beds.Add(bed=new PaneBed(town));
                bed.Grow(until);
            }
        }

        void PreparePanes()
        {
            glass=PanewortPlant.Paint(game.weather.Rock,out quartz);
            hem=PanewortPlant.Edge(glass);
            for(int i=0;i<PaneForms;i++) paneShades[i]=FloraGeometry.PanewortShade(i);
            for(int i=0;i<Crack;i++)
                panes[i]=FloraGeometry.Panewort(i%PaneForms,(i/PaneForms&1)!=0,i>=2*PaneForms);
            panes[Crack]=FloraGeometry.CrackedPane();
            panes[Blossom]=FloraGeometry.PaneStalk(false);
            panes[Nut]=FloraGeometry.PaneStalk(true);
            for(int i=0;i<panes.Length;i++) panePoses[i]=new List<Matrix4x4>();
        }

        void DrawBeds(Vector3 camera,Quaternion inv)
        {
            beamCount=0;
            int bedCount=0;
            foreach(var bed in beds)
            {
                var town=bed.town;
                var centre=new Vector3((float)(town.East-east),town.Height-height,(float)ImpactField.Wrap(Ochre,town.North-north));
                if((centre-camera).sqrMagnitude>135*135) continue;
                if(!glass) PreparePanes();
                if(!paneMap)
                {
                    paneMap=new Texture2D(128,128*paneCentres.Length,TextureFormat.RGBA32,false,true);
                    panePixels=new Color32[paneMap.width*paneMap.height];
                }
                int offset=bedCount*128*128;
                Array.Clear(panePixels,offset,128*128);
                var day=WorldClimate.DayAt(Ochre,town.East/Radius,town.North/Radius,town.Height,game.EcologyTime);
                var state=PanewortPlant.State(day.Now);
                int evening=town.PaneDay(day);
                double hours=(day.Length-day.Sunrise)/3600;
                float opening=PanewortPlant.Opening(hours);
                bool rain=opening>0 && town.PaneRain(evening,day,game.weather.Airflow.SeaTime);
                game.Fauna.Colonies.TrySwarm(town,out var swarm);
                float fruit=swarm!=null && swarm.EveningNumber==evening-1
                    ? Mathf.SmoothStep(0,1,(float)Math.Min(hours*2,22-hours)) : 0;
                paneCentres[bedCount++]=new Vector4(centre.x,centre.z,state.y,0);
                // The painted roots close under the same powder as the meshes in FloraPanewort.shader.
                float powder=SnowField.Powder*game.weather.Snow.On(town.East,town.North,town.Height,Vector3.up).depth;
                float bare=1-Mathf.SmoothStep(0,1,Mathf.InverseLerp(.006f,.015f,powder));
                foreach(var poses in panePoses) poses.Clear();
                foreach(var root in bed.roots)
                {
                    var at=new Vector3((float)(root.x-east),root.y-height,(float)ImpactField.Wrap(Ochre,root.z-north));
                    var delta=at-camera;
                    float square=delta.sqrMagnitude;
                    if(square>95*95 || view.cone!=Vector3.zero && !view.Visible(delta,square,.15f,1)) continue;
                    if(Scoured(root.x,root.z) || Homes.Overgrown(Ochre,root.x,root.z,2)) continue;
                    float distance=Mathf.Sqrt(square);
                    float radius=.02f+.0025f*root.form;
                    // One decision per root, including exclusions and the staggered switch.
                    if(distance>29+6*root.lod)
                    {
                        float size=radius*2.7f*bare*Mathf.InverseLerp(95,65,distance);
                        double u=(root.x-town.East)*2+64-root.cell%128;
                        double v=ImpactField.Wrap(Ochre,root.z-town.North)*2+64-root.cell/128;
                        panePixels[offset+root.cell]=new Color32((byte)(255*u+.5),(byte)(255*v+.5),
                            (byte)(2000*size+.5),255);
                        continue;
                    }
                    var turn=inv*root.turn;
                    bool cracked=PanewortPlant.Cracked(tread,root.x,root.z,root.site);
                    int index=root.form+(distance>3+3*root.lod?2*PaneForms:0);
                    var pose=Matrix4x4.TRS(inv*at,turn,Vector3.one);
                    panePoses[index].Add(pose);
                    if(opening>0 && !cracked && PanewortPlant.Blooms(root.site,evening,rain) ||
                       fruit>0 && swarm.Visited.Contains(root.site))
                    {
                        var stem=inv*at+turn*PanewortPlant.StalkOffset(root.form);
                        panePoses[opening>0?Blossom:Nut].Add(Matrix4x4.TRS(stem,turn,Vector3.one));
                    }
                    if(cracked) panePoses[Crack].Add(Matrix4x4.TRS(inv*at,turn,Vector3.one*radius));
                    else panePoses[index+PaneForms].Add(pose);
                }
                var props=bed.props;
                props.SetVector("_PupilFrost",new Vector4(state.x,state.y,0,0));
                // Seed heads fall before the new flowers open.
                props.SetFloat("_Opening",Mathf.Max(opening,fruit));
                var draw=new RenderParams(glass) {layer=Sightlines.Landscape,receiveShadows=true,matProps=props,
                    shadowCastingMode=ShadowCastingMode.Off,lightProbeUsage=LightProbeUsage.Off};
                var fade=draw;
                fade.material=hem;
                var cast=draw;
                cast.shadowCastingMode=ShadowCastingMode.ShadowsOnly;
                for(int i=0;i<panes.Length;i++)
                {
                    var poses=panePoses[i];
                    // Whole panes only: the dome of a cracked one would darken the shards.
                    bool whole=i<Crack && (i/PaneForms&1)!=0;
                    for(int k=0;k<poses.Count;k+=511)
                    {
                        int count=Math.Min(511,poses.Count-k);
                        Graphics.RenderMeshInstanced(draw,panes[i],0,poses,count,k);
                        if(panes[i].subMeshCount>1) Graphics.RenderMeshInstanced(fade,panes[i],1,poses,count,k);
                        if(i==Blossom || i==Nut) Graphics.RenderMeshInstanced(cast,panes[i],0,poses,count,k);
                        if(whole) Graphics.RenderMeshInstanced(cast,paneShades[i%PaneForms],0,poses,count,k);
                    }
                }
                DrawShafts(bed,camera,inv,state,day.Sun(),draw);
            }
            LightShafts();
            if(bedCount==0) return;
            paneMap.SetPixels32(panePixels);
            paneMap.Apply(false);
            Shader.SetGlobalTexture("_PaneRoots",paneMap);
            Shader.SetGlobalVectorArray("_PaneBeds",paneCentres);
            Shader.SetGlobalInteger(PaneCount,bedCount);
        }
    }
}
