using System;
using System.Collections.Generic;
using Unity.Mathematics;
using UnityEngine;
using UnityEngine.Rendering;
using static Heliopause.OceanWorld;

namespace Heliopause
{
    // What a Panewort has under its pane, where somebody has dug beside it. A tool
    // cuts the shaft. Sand that only runs away leaves it standing, as long as the
    // rest of it is held. The list of strokes tells both what was cut and when,
    // so a reload and a guest find the same plant.
    public sealed partial class FloraField
    {
        // The pane, ten pieces of shaft, the cup and the store root, from the top.
        const int Pieces=10,Cup=Pieces+1,Store=Cup+1,Wilting=13;
        const double Wilted=2700;

        sealed class PaneShaft
        {
            internal readonly PaneRoot root;
            internal readonly float scale;
            internal readonly Vector3 axis;
            internal uint cut,shown;                // One bit for each part
            internal float outlet;                // Distance down the axis, zero if blocked
            internal double since=double.PositiveInfinity;
            internal int read,dated=-1;             // Strokes, and changes of the ground when last looked at
            internal PaneShaft(PaneRoot root)
            {
                this.root=root;
                scale=Mathf.Lerp(.45f,.6f,Hash(root.site+8))/FloraGeometry.ShaftLength;
                axis=root.turn*Vector3.up;
            }

            float Depth(int part) => scale*(part==0?.004f:part<Cup?(part-.5f)*FloraGeometry.ShaftPiece:
                FloraGeometry.ShaftLength+(part==Cup?.047f:.15f));

            void At(int part,out double x,out float y,out double z)
            {
                float down=Depth(part);
                x=root.x-axis.x*down;
                y=root.y-axis.y*down;
                z=root.z-axis.z*down;
            }

            // The bore alone, without the sand that runs after it.
            uint Bored(GroundOp op)
            {
                if(op.kind!=GroundKind.Dig || op.x+op.low.x>root.x+1 || op.x+op.high.x<root.x-1) return 0;
                op.side=0;
                uint hit=0;
                var firm=new GroundField.Column {head=float.MaxValue};
                for(int part=0;part<=Store;part++)
                {
                    At(part,out double x,out float y,out double z);
                    var p=new float3((float)(x-op.x),y-op.y,(float)ImpactField.Wrap(Ochre,z-op.z));
                    if(GroundField.Box(p,op)>0) continue;
                    var grain=new GroundField.Grain();
                    if(GroundField.Cut(p,op,x,y,z,firm,false,ref grain)<0) hit|=1u<<part;
                }
                return hit;
            }

            internal void Look(GroundLedger.World ground)
            {
                dated=ground.changes;
                const uint lit=(1u<<Store)-1; // Everything the light passes, down to the cup
                for(;read<ground.log.Count;read++)
                {
                    uint hit=Bored(ground.ops[read]);
                    cut|=hit;
                    if((hit&lit)!=0) since=Math.Min(since,ground.log[read].Time);
                }
                // A hand can still take back what it is working on.
                uint gone=cut;
                for(int id=read;id<ground.ops.Count;id++) gone|=Bored(ground.ops[id]);
                shown=0;
                outlet=0;
                if(!GroundLedger.TryField(root.x,Math.IEEERemainder(root.z,2*Math.PI*Radius),out var field)) return;
                field.rest=true;
                float Gap(int part)
                {
                    At(part,out double x,out float y,out double z);
                    return field.Ask(GroundField.Query.Gap,x,Math.IEEERemainder(z,2*Math.PI*Radius),y);
                }
                // As deep as it grew, so there is no air near any part of it.
                float deep=Gap(Cup);
                if(deep<.04f-Depth(Cup)) return;
                int held=0,free=0;
                uint seen=0;
                for(int part=0;part<=Store+1;part++)
                {
                    if(part>Store || (gone>>part&1)!=0)
                    {
                        // A piece stands or hangs by a seventh of its length.
                        // A pane alone is one that still lies in its sand.
                        if(seen>1 && held>0 && free<=6*held) shown|=seen;
                        held=free=0;
                        seen=0;
                        continue;
                    }
                    float gap=part==Cup?deep:Gap(part);
                    int weight=part==0?0:part<Cup?1:2;
                    if(gap<-.005f) held+=weight; else free+=weight;
                    if(part==0 || gap>(part==1?-.02f:part<Cup?-.045f:-.09f)) seen|=1u<<part;
                }

                // Buried segments do not draw, but still conduct. A broken shaft
                // cannot feed a detached cup, even if both halves are visible.
                if((shown&1)==0 || (gone&((1u<<Cup)-1))!=0) return;
                bool open=(gone>>Cup&1)!=0;
                float down=scale*(FloraGeometry.ShaftLength+(open?0:.097f));
                if(GroundLedger.Gap(root.x-axis.x*down,root.y-axis.y*down,root.z-axis.z*down)>0)
                    outlet=down;
            }

            internal int Stage(double now) =>
                since>now?0:Mathf.RoundToInt(Mathf.Clamp01((float)((now-since)/Wilted))*(Wilting-1));
        }

        readonly Mesh[] shaftMeshes=new Mesh[2+Wilting+PaneForms];
        readonly List<Matrix4x4>[] shaftPoses=new List<Matrix4x4>[2+Wilting+PaneForms];
        readonly List<Matrix4x4>[] barePanes=new List<Matrix4x4>[Crack+1];

        void PrepareShafts()
        {
            shaftMeshes[0]=FloraGeometry.PaneTube();
            shaftMeshes[1]=FloraGeometry.PaneStore();
            for(int i=0;i<Wilting;i++) shaftMeshes[2+i]=FloraGeometry.PaneCup(i/(Wilting-1f));
            for(int i=0;i<PaneForms;i++) shaftMeshes[2+Wilting+i]=FloraGeometry.PaneCollar(i);
            for(int i=0;i<shaftPoses.Length;i++) shaftPoses[i]=new List<Matrix4x4>();
            for(int i=0;i<barePanes.Length;i++) barePanes[i]=new List<Matrix4x4>();
        }

        // Only an opened square can show anything, since a cup hangs less than
        // a metre down. New ones are looked for when a square opens.
        void SurveyShafts(PaneBed bed)
        {
            var ground=GroundLedger.Current;
            if(bed.ground!=ground)
            {
                bed.shafts.Clear();
                bed.dug.Clear();
                bed.opened=bed.surveyed=bed.next=0;
                bed.ground=ground;
            }
            if(ground==null || ground.open.Count==0) return;
            if(bed.opened!=ground.open.Count) bed.surveyed=0;
            bed.opened=ground.open.Count;
            for(;bed.surveyed<bed.roots.Count;bed.surveyed++)
            {
                var root=bed.roots[bed.surveyed];
                if(GroundLedger.Opened(Ochre,root.x,root.z,2) && bed.dug.Add(root.cell)) bed.shafts.Add(new PaneShaft(root));
            }
            double until=Time.realtimeSinceStartupAsDouble+.0005;
            for(int n=0;n<bed.shafts.Count;n++)
            {
                bed.next=(bed.next+1)%bed.shafts.Count;
                var shaft=bed.shafts[bed.next];
                if(shaft.dated==ground.changes) continue;
                shaft.Look(ground);
                if(Time.realtimeSinceStartupAsDouble>=until) break;
            }
        }

        const int PaneLights=6;
        readonly Light[] paneLights=new Light[PaneLights];
        readonly (float square,Vector3 point,Vector3 down,float power)[] beams=new (float,Vector3,Vector3,float)[PaneLights];
        int beamCount;

        // A cup behind the eye can still light the floor ahead.
        void CollectBeam(PaneShaft shaft,Vector3 at,Vector3 camera,float sun)
        {
            var root=shaft.root;
            var point=at-shaft.axis*shaft.outlet;
            float square=(point-camera).sqrMagnitude;
            if(square>=18*18 || beamCount==PaneLights && square>=beams[PaneLights-1].square ||
                FloraHarm.Cracked(tread.Look(Ochre,seed,root.x,root.z,0),root.site+7)) return;
            int slot=Math.Min(beamCount,PaneLights-1);
            while(slot>0 && square<beams[slot-1].square)
            {
                beams[slot]=beams[slot-1];
                slot--;
            }
            // PlanLamps uses 3.5 intensity per kilolumen. A 60 degree cone
            // needs about 0.34 klm for 100 lux on axis two metres below.
            float power=(shaft.shown>>Cup&1)!=0?.15f:1.2f;
            beams[slot]=(square,point,-shaft.axis,power*sun*Mathf.InverseLerp(18*18,12*12,square));
            if(beamCount<PaneLights) beamCount++;
        }

        void LightShafts()
        {
            for(int i=0;i<PaneLights;i++)
            {
                var lamp=paneLights[i];
                if(i>=beamCount)
                {
                    if(lamp && lamp.enabled) lamp.enabled=false;
                    continue;
                }
                if(!lamp)
                {
                    paneLights[i]=lamp=new GameObject("Panewort light").AddComponent<Light>();
                    lamp.transform.SetParent(forest,false);
                    lamp.type=LightType.Spot;
                    lamp.shadows=LightShadows.None;
                    lamp.spotAngle=60;
                    lamp.innerSpotAngle=24;
                    lamp.range=5;
                    lamp.color=new Color(.36f,1,.48f);
                }
                var beam=beams[i];
                lamp.transform.SetLocalPositionAndRotation(beam.point,Quaternion.LookRotation(beam.down,Vector3.forward));
                lamp.intensity=beam.power;
                lamp.enabled=true;
            }
        }

        void DrawShafts(PaneBed bed,Vector3 camera,Quaternion inv,Vector2 state,float sun,in RenderParams plain)
        {
            SurveyShafts(bed);
            if(bed.shafts.Count==0) return;
            if(!shaftMeshes[0]) PrepareShafts();
            foreach(var poses in shaftPoses) poses.Clear();
            foreach(var poses in barePanes) poses.Clear();
            foreach(var shaft in bed.shafts)
            {
                if(shaft.shown==0) continue;
                var root=shaft.root;
                var at=new Vector3((float)(root.x-east),root.y-height,(float)ImpactField.Wrap(Ochre,root.z-north));
                var delta=at-.35f*shaft.axis-camera;
                float square=delta.sqrMagnitude, far=45+10*root.lod;
                if(square>far*far) continue;
                bool visible=view.cone==Vector3.zero || view.Visible(delta,square,.5f,1);
                bool lit=sun>0 && shaft.outlet>0 && shaft.dated==bed.ground.changes;
                if(!visible && !lit) continue;
                if(Struck(root.x,root.z) || Homes.Overgrown(Ochre,root.x,root.z,2)) continue;
                if(lit) CollectBeam(shaft,at,camera,sun);
                if(!visible) continue;
                var turn=inv*root.turn;
                void Add(List<Matrix4x4> poses,float down,float scale) =>
                    poses.Add(Matrix4x4.TRS(inv*(at-shaft.axis*down),turn,Vector3.one*scale));
                for(int part=1;part<Cup;part++)
                    if((shaft.shown>>part&1)!=0) Add(shaftPoses[0],shaft.scale*FloraGeometry.ShaftPiece*(part-1),shaft.scale);
                float end=shaft.scale*FloraGeometry.ShaftLength;
                if((shaft.shown>>Cup&1)!=0) Add(shaftPoses[2+shaft.Stage(game.EcologyTime)],end,shaft.scale);
                if((shaft.shown>>Store&1)!=0) Add(shaftPoses[1],end,shaft.scale);
                // Where the surface holds, DrawBeds has the pane with its skirt.
                if((shaft.shown&1)==0 || !Scoured(root.x,root.z)) continue;
                Add(shaftPoses[2+Wilting+root.form],0,1);
                if(FloraHarm.Cracked(tread.Look(Ochre,seed,root.x,root.z,0),root.site+7)) Add(barePanes[Crack],0,.02f+.0025f*root.form);
                else Add(barePanes[root.form+PaneForms+(square>9?2*PaneForms:0)],0,1);
            }
            bed.bare.SetVector("_PupilFrost",new Vector4(state.x,state.y,0,0));
            bed.bare.SetFloat("_Standing",1);
            var draw=plain;
            draw.matProps=bed.bare;
            draw.shadowCastingMode=ShadowCastingMode.On;
            void Submit(in RenderParams with,Mesh mesh,List<Matrix4x4> poses)
            {
                for(int k=0;k<poses.Count;k+=511) Graphics.RenderMeshInstanced(with,mesh,0,poses,Math.Min(511,poses.Count-k),k);
            }
            for(int i=0;i<shaftMeshes.Length;i++) Submit(draw,shaftMeshes[i],shaftPoses[i]);
            for(int i=0;i<barePanes.Length;i++) Submit(draw,panes[i],barePanes[i]);
        }

        void ClearShafts()
        {
            beamCount=0;
            LightShafts();
            foreach(var mesh in shaftMeshes) if(mesh) Destroy(mesh);
        }
    }

    public sealed partial class FloraGeometry
    {
        // Metres on the middle size. A plant scales the whole by a seventh at most.
        internal const float ShaftPiece=.0525f,ShaftLength=10*ShaftPiece;

        // Rings around an axis, down the outside and up the inside, so that
        // every face looks out of the skin. A point given twice makes an edge.
        static Mesh Lathe(string name,int sides,float part,IReadOnlyList<Vector2> profile,Func<float,Vector2,Vector3> shape,
            Func<float,Vector2,int,Color> dye,Func<int,float> inside)
        {
            var vertices=new List<Vector3>();
            var tint=new List<Color>();
            var data=new List<Vector4>();
            var indices=new List<int>();
            for(int j=0;j<profile.Count;j++)
            for(int i=0;i<sides;i++)
            {
                float a=2*Mathf.PI*i/sides;
                var p=shape(a,profile[j]);
                vertices.Add(p);
                tint.Add(dye(a,profile[j],j));
                data.Add(new Vector4(p.x,p.y+p.z,inside(j),part));
                if(j==0) continue;
                int b=j*sides+i,d=j*sides+(i+1)%sides;
                indices.Add(b-sides); indices.Add(d-sides); indices.Add(b);
                indices.Add(b); indices.Add(d-sides); indices.Add(d);
            }
            var mesh=new Mesh {name=name};
            mesh.SetVertices(vertices);
            mesh.SetColors(tint);
            mesh.SetUVs(0,data);
            mesh.SetTriangles(indices,0);
            mesh.RecalculateNormals();
            return mesh;
        }

        static Vector3 Turned(float a,Vector2 p) => new(Mathf.Cos(a)*p.x,p.y,Mathf.Sin(a)*p.x);

        // Three centimetres wide with a joint at both ends, and hollow.
        internal static Mesh PaneTube()
        {
            const float l=ShaftPiece,inner=.0131f;
            var profile=new Vector2[] {new(.0160f,0),new(.0150f,-.08f*l),new(.0147f,-.5f*l),new(.0150f,-.92f*l),new(.0160f,-l),
                new(.0160f,-l),new(inner,-l),new(inner,-l),new(inner,0),new(inner,0),new(.0160f,0)};
            return Lathe("Panewort shaft",12,5,profile,Turned,(_,_,_) => Color.white,j => j is 7 or 8?1:0);
        }

        // The cuff that carries a pane once the sand around it is gone.
        internal static Mesh PaneCollar(int form)
        {
            float r=.02f+.0025f*form;
            var profile=new Vector2[] {new(r+.002f,.0065f),new(r+.001f,.001f),new(Mathf.Lerp(.018f,r,.55f),-.012f),
                new(.0185f,-.028f),new(.0178f,-.045f),new(.0150f,-.048f)};
            var bark=new Color(.25f,.19f,.12f);
            return Lathe("Panewort collar",16,6,profile,Turned,
                (a,p,_) => bark*(.85f+.25f*Mathf.Cos(7*a)),_ => 0);
        }

        // A fist of dark green skin around the end of the shaft. Cut off from
        // its light it sinks, folds and turns brown.
        internal static Mesh PaneCup(float wilt)
        {
            var profile=new Vector2[] {new(.002f,-.030f),new(.0125f,-.004f),new(.0155f,0),new(.0170f,-.003f),new(.026f,-.009f),new(.038f,-.019f),
                new(.0465f,-.034f),new(.049f,-.049f),new(.0455f,-.064f),new(.036f,-.078f),new(.023f,-.089f),new(.012f,-.096f),new(.002f,-.097f)};
            var fresh=new Color(.018f,.066f,.026f);
            var pale=new Color(.045f,.125f,.042f);
            var dead=new Color(.125f,.078f,.036f);
            float Rib(float a) => .5f+.5f*Mathf.Cos(7*a+.5f*Mathf.Sin(2*a));
            return Lathe("Panewort cup",42,6,profile,(a,p) =>
            {
                float body=Mathf.InverseLerp(.018f,.040f,p.x),down=-p.y/.097f;
                float r=p.x*(1+body*(Mathf.Lerp(.05f,.24f,wilt)*(Rib(a)-.6f)-.34f*wilt+.03f*Mathf.Sin(3*a+1)));
                var q=Turned(a,new Vector2(r,p.y*(1-.12f*wilt*body)));
                q.x+=.012f*wilt*down*down;
                return q;
            },(a,p,_) => Color.Lerp(Color.Lerp(fresh,pale,Mathf.Pow(Rib(a),6)*.8f),dead*(.7f+.5f*Rib(a)),wilt),_ => 0);
        }

        // The rose coloured store root under the cup, 12.5 cm long.
        internal static Mesh PaneStore()
        {
            var profile=new Vector2[] {new(.010f,-.088f),new(.0165f,-.100f),new(.0195f,-.118f),new(.0185f,-.140f),new(.0145f,-.164f),
                new(.0095f,-.186f),new(.0048f,-.203f),new(.0008f,-.215f)};
            var rose=new Color(.50f,.135f,.150f);
            var pale=new Color(.66f,.31f,.27f);
            return Lathe("Panewort store",14,6,profile,(a,p) =>
            {
                float t=Mathf.InverseLerp(-.09f,-.215f,p.y);
                var q=Turned(a,new Vector2(p.x*(1+.06f*Mathf.Sin(3*a+20*t)),p.y));
                q.x+=.010f*Mathf.Sin(3.5f*t)*t;
                q.z+=.006f*Mathf.Sin(6*t);
                return q;
            },(a,p,j) => Color.Lerp(rose,pale,(j&1)*.35f+.15f*Mathf.Sin(5*a)),_ => 0);
        }
    }
}
