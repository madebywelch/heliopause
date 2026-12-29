using System;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.Rendering;
using static Heliopause.OceanWorld;

namespace Heliopause
{
    public sealed partial class FloraField
    {
        const int PaneForms=PanewortPlant.Flower+1;
        const int Crack=4*PaneForms;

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
                turn=Quaternion.FromToRotation(Vector3.up,normal)*Quaternion.AngleAxis(360*Hash(site+3),Vector3.up);
                form=Hash(site+4)<.02f?PanewortPlant.Flower:Math.Min(9,(int)(Hash(site+5)*10));
                lod=Hash(site+6);
            }
        }

        sealed class PaneBed
        {
            internal readonly LifeTown town;
            internal readonly List<PaneRoot> roots=new();
            internal readonly MaterialPropertyBlock props=new();
            int cursor;

            internal PaneBed(LifeTown town) => this.town=town;

            // Scatter the work over the whole bed while approaching. The odd stride
            // visits each half-metre cell of the 64 m square exactly once.
            internal void Grow(double until)
            {
                while(cursor<128*128)
                {
                    if((cursor&15)==0 && Time.realtimeSinceStartupAsDouble>=until) return;
                    int cell=cursor++*7919 & 16383;
                    int i=cell%128-64,j=cell/128-64;
                    uint site=unchecked(town.Seed+0x9e3779b9u*(uint)cell);
                    double dx=i*.5+.09+.32*Hash(site+1),dz=j*.5+.09+.32*Hash(site+2);
                    double radial=(dx*dx+dz*dz)/(town.Radius*town.Radius);
                    if(radial>1) continue;
                    // One guaranteed candidate per square metre, up to three more.
                    if(((i|j)&1)!=0 && Hash(site)>=(1-radial)*(town.Alive?1:.5)) continue;
                    double x=town.East+dx,z=ImpactField.Wrap(Ochre,town.North+dz);
                    if(town.Grows(x,z) && TryLand(x,z,out float deck,out var normal))
                        roots.Add(new PaneRoot(x,z,deck+LandingGear.Feet[0].y,normal,site,cell));
                }
            }
        }

        readonly List<LifeTown> bedTowns=new();
        readonly List<PaneBed> beds=new();
        readonly Mesh[] panes=new Mesh[Crack+1];
        readonly List<Matrix4x4>[] panePoses=new List<Matrix4x4>[Crack+1];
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
            glass=new Material(Resources.Load<Shader>("FloraPanewort")) {enableInstancing=true};
            quartz=PanewortPlant.Grains();
            glass.SetTexture("_Quartz",quartz);
            glass.SetTexture("_Ice",Resources.Load<Texture2D>("VisorFrost"));
            hem=PanewortPlant.Edge(glass);
            for(int i=0;i<PaneForms;i++) paneShades[i]=FloraGeometry.PanewortShade(i);
            for(int i=0;i<Crack;i++)
                panes[i]=FloraGeometry.Panewort(i%PaneForms,(i/PaneForms&1)!=0,i>=2*PaneForms);
            panes[Crack]=FloraGeometry.CrackedPane();
            for(int i=0;i<panes.Length;i++) panePoses[i]=new List<Matrix4x4>();
        }

        void DrawBeds(Vector3 camera,Quaternion inv)
        {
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
                    bool cracked=FloraHarm.Cracked(tread.Look(Ochre,seed,root.x,root.z,0),root.site+7);
                    int index=root.form+(distance>3+3*root.lod?2*PaneForms:0);
                    var pose=Matrix4x4.TRS(inv*at,turn,Vector3.one);
                    panePoses[index].Add(pose);
                    if(cracked) panePoses[Crack].Add(Matrix4x4.TRS(inv*at,turn,Vector3.one*radius));
                    else panePoses[index+PaneForms].Add(pose);
                }
                var props=bed.props;
                props.SetVector("_PupilFrost",new Vector4(state.x,state.y,0,0));
                props.SetFloat("_Opening",PanewortPlant.Opening((day.Length-day.Sunrise)/3600));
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
                        if(whole) Graphics.RenderMeshInstanced(cast,paneShades[i%PaneForms],0,poses,count,k);
                    }
                }
            }
            if(bedCount==0) return;
            paneMap.SetPixels32(panePixels);
            paneMap.Apply(false);
            Shader.SetGlobalTexture("_PaneRoots",paneMap);
            Shader.SetGlobalVectorArray("_PaneBeds",paneCentres);
            Shader.SetGlobalInteger(PaneCount,bedCount);
        }
    }
}
