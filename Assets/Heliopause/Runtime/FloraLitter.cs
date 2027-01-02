using System;
using System.Collections.Generic;
using UnityEngine;
using static Heliopause.OceanWorld;

namespace Heliopause
{
    // What a Tidewillow drops lies under it: dry fronds, twigs, flakes of bark
    // and now and then a broken limb. It follows from the tree and its ground,
    // so nothing of it is saved.
    public sealed partial class FloraField
    {
        struct Scrap
        {
            public Vector3 at; // East and north of the trunk, height above the sea
            public Quaternion turn;
            public float scale;
            public int mesh;
        }

        sealed class TreeLitter
        {
            public double x,z;
            public float ground,born,reach;
            public Scrap[] scraps;
            public int prepared;
        }

        const float LitterRange=36, LitterAhead=46;
        const int LitterBudget=6, LitterMeshBudget=2;
        int litterFrame=-1, treesLeft, meshesLeft;
        readonly Dictionary<(int x,int z),TreeLitter> treeLitter=new();
        readonly List<(int x,int z)> staleLitter=new();
        readonly List<Scrap> scrapWork=new();
        static int FirstParasol => LineCount*FloraGeometry.LitterForms;
        readonly Batch[] litterBatches=new Batch[FirstParasol+3];
        double litterEast=double.NaN,litterNorth;
        bool litterPending, waitingForLitter;

        void ClearTreeLitter()
        {
            treeLitter.Clear();
            litterEast=double.NaN;
        }

        void ClearLitterMeshes()
        {
            ClearTreeLitter();
            foreach(var batch in litterBatches) batch?.ClearMesh();
        }

        // Dug, paved or built ground gets its litter anew, without what lay there.
        void DisturbLitter(double x,double z,float radius)
        {
            if(float.IsPositiveInfinity(radius)) { ClearTreeLitter(); return; }
            staleLitter.Clear();
            foreach(var (site,bed) in treeLitter)
            {
                // Ground edits publish the larger of their two half extents.
                double reach=radius+bed.reach;
                if(Math.Abs(bed.x-x)<=reach && Math.Abs(ImpactField.Wrap(world,bed.z-z))<=reach)
                    staleLitter.Add(site);
            }
            foreach(var site in staleLitter) treeLitter.Remove(site);
            litterPending=true;
        }

        // Look for trees again after a few steps, and now and then for a patch
        // that has only just grown. Spread the ground samples over the frames.
        void SurveyLitter(double x,double z)
        {
            if(!litterPending && !(Nursed && GrownPatches>0) && Math.Abs(x-litterEast)<4 && Math.Abs(z-litterNorth)<4 && Time.frameCount%30!=0) return;
            (litterEast,litterNorth,litterPending)=(x,z,false);
            staleLitter.Clear();
            foreach(var (site,bed) in treeLitter)
                if((bed.x-x)*(bed.x-x)+(bed.z-z)*(bed.z-z)>64*64) staleLitter.Add(site);
            foreach(var site in staleLitter) treeLitter.Remove(site);
            var layer=layers[0];
            for(int j=(int)Math.Floor((z-LitterAhead)/TreeSide);j<=Math.Floor((z+LitterAhead)/TreeSide);j++)
            for(int i=(int)Math.Floor((x-LitterAhead)/TreeSide);i<=Math.Floor((x+LitterAhead)/TreeSide);i++)
            {
                var patch=layer.At(i,j);
                if(patch.x!=i || patch.z!=j || patch.disturbed || patch.refill) continue;
                for(int k=0;k<patch.count;k++)
                {
                    ref readonly var tree=ref patch.plants[k];
                    double tx=i*(double)TreeSide+tree.root.x,tz=j*(double)TreeSide+tree.root.z;
                    if((tx-x)*(tx-x)+(tz-z)*(tz-z)>LitterAhead*LitterAhead) continue;
                    var site=(i*layer.rows+tree.site%layer.rows,j*layer.rows+tree.site/layer.rows);
                    if(treeLitter.ContainsKey(site) || Fallen(patch,layer,tree.site)) continue;
                    if(treesLeft==0) { litterPending=true; return; }
                    treesLeft--;
                    treeLitter.Add(site,new TreeLitter { x=tx,z=tz,ground=tree.ground,
                        reach=3.75f*tree.scale+1.75f, scraps=Shed(in tree,tx,tz) });
                }
            }
        }

        // The open square can still contain intact turf. Check every quarter
        // metre survey cell under the handful, including across a square edge.
        bool DugUnder(double e,double n,float room)
        {
            if(!GroundLedger.Opened(world,e,n,room)) return false;
            for(double x=Math.Floor((e-room)*4);x<=Math.Floor((e+room)*4);x++)
            for(double z=Math.Floor((n-room)*4);z<=Math.Floor((n+room)*4);z++)
                if(GroundLedger.Disturbed((x+.5)*.25,(z+.5)*.25)) return true;
            return false;
        }

        // Use the two spatial terms of GrassPocket. The potential edge stays
        // put even when the grass patch itself is beyond drawing distance.
        static float LitterGrass(double x,double z)
        {
            var point=Point(x/Radius,z/Radius);
            return .54f*Noise(RotateBand(point)*.27f)+.46f*Noise(point*.93f);
        }

        // Compare three short crossings of the turf. Bank the leaves on the
        // thinner side, favouring a sharp change over uniformly bare soil.
        static (Vector3 centre,Vector3 across) LeafBank(double x,double z,float size,float angle,float u)
        {
            float best=float.NegativeInfinity;
            Vector3 centre=default,across=default;
            for(int i=0;i<3;i++)
            {
                float a=angle+(i-1)*.55f;
                var radial=new Vector3(Mathf.Cos(a),0,Mathf.Sin(a));
                var p=radial*(size*(1.55f+1.15f*u));
                var step=radial*(.38f*size);
                float inner=LitterGrass(x+p.x-step.x,z+p.z-step.z);
                float outer=LitterGrass(x+p.x+step.x,z+p.z+step.z);
                float score=Mathf.Abs(inner-outer)-Mathf.Abs(Mathf.Min(inner,outer)-.39f);
                if(score<=best) continue;
                best=score;
                centre=p+(inner<outer?-step:step);
                across=radial;
            }
            return (centre,across);
        }

        // Keep the limb and four possible antler sites. Group the remaining
        // handfuls before clearance checks so a dig leaves a gap in the drift.
        Scrap[] Shed(in Specimen tree,double x,double z)
        {
            scrapWork.Clear();
            float old=Blend(.12f,.6f,tree.ecology.Age),size=tree.scale;
            int count=Mathf.RoundToInt(Mathf.Min(1.3f,size)*Mathf.Lerp(4,22,old));
            uint state=tree.lineageSite^0x5d1e77a3u;
            if(state==0) state=1;
            int first=tree.line*FloraGeometry.LitterForms;
            Vector3 centre=default,across=default;
            float start=0;
            for(int i=0;i<count;i++)
            {
                float u=Draw(ref state),angle=2*Mathf.PI*Draw(ref state),yaw=360*Draw(ref state),k=Draw(ref state),pick=Draw(ref state);
                bool limb=i==0 && old>.5f && pick<.6f;
                float reach=size*(limb?1.3f+1.2f*u:.45f+3.3f*u);
                var at=new Vector3(reach*Mathf.Cos(angle),0,reach*Mathf.Sin(angle));
                if(i>=5)
                {
                    int slot=(i-5)%5;
                    if(i==5) start=angle;
                    if(slot==0)
                        (centre,across)=LeafBank(x,z,size,start+2.4f*((i-5)/5),u);
                    var along=new Vector3(-across.z,0,across.x);
                    float offset=(slot-2)*.61f+.34f*(k-.5f);
                    at=centre+size*(along*offset+across*(.36f*(yaw/360-.5f)-.16f*offset*offset));
                    yaw=Mathf.Atan2(-along.z,along.x)*Mathf.Rad2Deg+48*(u-.5f)+(angle>Mathf.PI?180:0);
                }
                double e=x+at.x,n=z+at.z;
                float scale=(limb?.75f+.35f*k:.7f+.5f*k)*Mathf.Lerp(1,.75f,u);
                // Include the offset of each twig or blade from the handful's centre.
                float room=(limb?.9f:1.2f)*scale;
                if(DugUnder(e,n,room) || Struck(e,n) || !CachedFloor(e,n,out float y,out var normal) || y<.15f || normal.y<.8f ||
                    InRiver(e,n,y) || OverlapsRock(e,n,.35f) || LandingSite.Clear(world,e,n,room) ||
                    Homes.Occupied(world,e,n,room) || Homes.KeepClear(world,e,n,room) ||
                    LavaTubes.Around(world,e,n,room+2).active) continue;
                // Share the tree's ground survey and clearance checks. Reserve
                // only the outer gaps, so young trunks and level woods stay open.
                bool antler=i is >=1 and <=4 && reach>1.1f && normal.y is >.88f and <.995f &&
                    AntlerSoil(Habitat.Sample(0,e,n,y,normal));
                at.y=y;
                scrapWork.Add(new Scrap {
                    at=at,turn=Quaternion.FromToRotation(Vector3.up,normal)*Quaternion.AngleAxis(yaw,Vector3.up),
                    scale=antler?.76f+.39f*k:scale,
                    mesh=first+(antler?FloraGeometry.AntlerForm:limb?FloraGeometry.LimbForm:(int)(pick*FloraGeometry.LimbForm))
                });
            }
            if(tree.CrownScale>.55f && lines[tree.line].Tree.Name is "Needlekeep" or "Splitfin" or "Organwood")
                Parasols(in tree,x,z);
            return scrapWork.ToArray();
        }

        // The forest roots in Habitat already retain fines on these slopes.
        static bool AntlerSoil(in Habitat bed) => bed.Zone.Celsius>=0 && bed.Elevation<=49 &&
            bed.Soil>.28f && bed.Rock<.65f && bed.Moisture is >=.4f and <=.93f;

        // Prepare the whole bed out to LitterAhead, even behind the camera.
        // Start its usual fade only once every form it uses is ready.
        bool PrepareLitter(TreeLitter bed)
        {
            while(bed.prepared<bed.scraps.Length)
            {
                int index=bed.scraps[bed.prepared].mesh;
                var batch=litterBatches[index]??=new Batch(3,grazers);
                if(!batch.mesh)
                {
                    if(meshesLeft==0) return false;
                    meshesLeft--;
                    batch.mesh=index>=FirstParasol
                        ? FloraGeometry.Parasol(lines[0],index-FirstParasol)
                        : FloraGeometry.TreeLitter(lines[index/FloraGeometry.LitterForms],index%FloraGeometry.LitterForms);
                    batch.mesh.UploadMeshData(false);
                }
                bed.prepared++;
            }
            bed.born=Nursed?float.NegativeInfinity:Time.unscaledTime;
            return true;
        }

        void DrawLitter(Vector3 camera,Quaternion inv)
        {
            // Boarding can refresh the field several times in one frame.
            if(litterFrame!=Time.frameCount)
            {
                litterFrame=Time.frameCount;
                treesLeft=LitterBudget;
                meshesLeft=LitterMeshBudget;
            }
            SurveyLitter(east+camera.x,north+camera.z);
            waitingForLitter=litterPending;
            // LandingSite reserves the starting berth. Later landings can move
            // over an already prepared bed. Fade under Swift and its folding steps.
            float clearance=game.Hull==ShipType.Swift && !game.InOrbit
                ? (game.Hovering?Blend(2,4,game.Local.Clearance):0) : 1;
            var toe=clearance<1?game.steps.RampTip:Vector3.zero;
            var half=ShipType.Swift.Size*.5f;
            foreach(var bed in treeLitter.Values)
            {
                if(bed.prepared<bed.scraps.Length && !PrepareLitter(bed))
                {
                    waitingForLitter=true;
                    continue;
                }
                var foot=new Vector3((float)(bed.x-east),bed.ground-height,(float)(bed.z-north));
                var delta=foot-camera;
                float square=delta.sqrMagnitude;
                if(square>(LitterRange+5)*(LitterRange+5) || view.cone!=Vector3.zero && !view.Visible(delta,square,6,0)) continue;
                float arrival=Mathf.Clamp01((Time.unscaledTime-bed.born)*1.5f);
                foreach(ref readonly var scrap in bed.scraps.AsSpan())
                {
                    var p=new Vector3(foot.x+scrap.at.x,scrap.at.y-height,foot.z+scrap.at.z);
                    // Narrowed by the shader, so it neither pops nor dithers.
                    float weight=arrival*(1-Blend(.6f*LitterRange,LitterRange,(p-camera).magnitude));
                    if(weight<.02f) continue;
                    var deck=inv*p;
                    if(clearance<1)
                    {
                        float hull=Mathf.Max(Mathf.Abs(deck.x)-half.x,Mathf.Abs(deck.z)-half.z);
                        float steps=Mathf.Max(Mathf.Abs(deck.x-toe.x)-.6f,Mathf.Abs(deck.z-toe.z)-.85f);
                        float gap=Mathf.Min(hull,steps);
                        weight*=Mathf.Max(clearance,Blend(1.5f,2,gap));
                        if(weight<.02f) continue;
                    }
                    litterBatches[scrap.mesh].Add(Matrix4x4.TRS(deck,inv*scrap.turn,Vector3.one*scrap.scale),weight,Vector2.zero,Vector4.zero,farParams);
                }
            }
            foreach(var batch in litterBatches) batch?.Flush(farParams);
        }
    }

    public sealed partial class FloraGeometry
    {
        // Three mixed handfuls, a broken limb and a living shrub.
        internal const int LimbForm=3, AntlerForm=4, LitterForms=5;

        // Lies in the plane of its ground, in the bark and the dried fronds of its own tree.
        internal static Mesh TreeLitter(FloraLineage line,int form)
        {
            if(form==AntlerForm)
            {
                var shrub=new FloraGeometry(line,1,litter:true) { name="Little antlers" };
                shrub.LittleAntlers();
                shrub.Clump();
                return shrub.Finish();
            }
            bool limb=form==LimbForm;
            var litter=new FloraGeometry(line,limb?0:1,litter:true) { name=$"Tidewillow litter {form}" };
            if(limb) litter.BrokenLimb();
            else litter.Handful(form);
            // Negative shelter keeps it still in wind, above the value of wet cave litter.
            for(int i=0;i<litter.points.Count;i++) litter.Shelter(i,-.1f,Vector3.up);
            return litter.Finish();
        }

        // Three low arms fork twice. Keep the middle bare so daylight
        // separates the copper stems below the fans of folded leaves.
        void LittleAntlers()
        {
            var up=Vector3.up;
            for(int arm=0;arm<3;arm++)
            {
                float a=Turn*arm+.48f*Sample(810+arm);
                var outwards=Ray(a);
                var side=Ray(a+Mathf.PI*.5f);
                var elbow=outwards*.14f+up*(.12f+.08f*Sample(820+arm));
                Stem(new Shoot(-up*.045f,elbow+up*.045f,default),.025f,.014f,5,1);
                Stem(new Shoot(up*.012f,outwards*.21f-up*.072f,up*.016f),.021f,.004f,4,2);
                for(int fork=-1;fork<=1;fork+=2)
                {
                    var limb=outwards*.065f+side*(fork*.105f)+up*.13f;
                    Stem(new Shoot(elbow,limb,default),.015f,.009f,4,1);
                    for(int tine=-1;tine<=1;tine+=2)
                    {
                        int seed=850+8*arm+fork+2*tine;
                        var twig=outwards*(tine*.083f)+side*(fork*.045f)+up*(.08f+.09f*Sample(seed));
                        Stem(new Shoot(elbow+limb,twig,default),.01f,.004f,4,1);
                        var tip=elbow+limb+twig;
                        for(int leaf=0;leaf<4;leaf++)
                        {
                            float angle=a+leaf*Turn+fork;
                            var blade=Ray(angle)*(.065f+.036f*Sample(seed+40*leaf))+up*(.08f-.025f*leaf);
                            Blade(new Shoot(tip,blade,up*.017f),Ray(angle+Mathf.PI*.5f),.035f,.32f,.22f,
                                new Color32(83,97,35,255),new Color32(195,202,94,255),.018f,3,true);
                        }
                    }
                }
            }
            for(int i=0;i<points.Count;i++)
                if(crown[i].w==Wood) colors[i]=Color.Lerp(new Color32(105,58,32,0),
                    new Color32(219,147,71,0),points[i].y*2+.15f);
        }

        void BrokenLimb()
        {
            var elbow=new Vector3(.12f,.05f,.07f);
            Snag(new Vector3(-.78f,.025f,0),elbow,new Vector3(.42f,.05f,-.02f),new Vector3(.74f,.03f,-.05f),.042f,default,2);
            Limb(new Shoot(elbow,new Vector3(.40f,-.03f,.36f),new Vector3(0,.03f,.03f)),default,.017f,3);
            Limb(new Shoot(new Vector3(-.35f,.04f,.03f),new Vector3(.28f,-.02f,-.33f),new Vector3(.03f,.02f,0)),default,.012f,3);
        }

        // Each handful keeps within the vertices and indices reserved for litter.
        void Handful(int form)
        {
            int seed=7001+97*form;
            switch(lineage.Tree.Name)
            {
                case "Needlekeep": FallenSprays(seed,form); break;
                case "Skirtleaf": FoldedLeaves(seed); break;
                default: FallenFronds(seed,form); break;
            }
            for(int i=0;i<3;i++)
            {
                float k=Sample(seed+i+67),a=Turn*i+5*k;
                Flake(Ray(a)*(.12f+.34f*Sample(seed+i+71)),a+2*k,.07f+.07f*k,.030f+.022f*Sample(seed+i+79),bark*(1.05f+.3f*k));
            }
        }

        // From olive to straw and umber. None is fresh.
        (Color shade,Color light) Dried(float k)
        {
            var dry=Color.Lerp(new Color(.56f,.42f,.21f),new Color(.36f,.25f,.15f),k);
            return (Color.Lerp(shade,dry,.72f),Color.Lerp(light,dry,.80f));
        }

        void FallenFronds(int seed,int form)
        {
            for(int i=0;i<3+form%2;i++)
            {
                float k=Sample(seed+i),a=Turn*i+2*k,length=.45f+.55f*Sample(seed+i+11);
                var middle=Ray(a+1.3f)*(.34f*Sample(seed+i+23));
                var along=Ray(a)*length;
                var path=new Shoot(middle-.5f*along+Vector3.up*.012f,along,Ray(a+1.57f)*(.09f*(k-.5f))+Vector3.up*(.012f+.02f*k));
                float radius=.012f+.011f*k;
                Limb(path,default,radius,3);
                if(i%2==0) Limb(new Shoot(path.Join(.45f,3),Ray(a+(k>.5f?.75f:-.75f))*(.42f*length),Vector3.up*.012f),default,radius*.55f,2);
            }
            for(int i=0;i<4;i++)
            {
                float k=Sample(seed+i+37),a=(i%2)*Mathf.PI+1.65f*(k-.5f),length=(.34f+.36f*Sample(seed+i+41))*lineage.Length;
                var along=Ray(a)*length;
                var side=Vector3.Cross(along,Vector3.up).normalized;
                var middle=new Vector3((i-1.5f)*.20f,0,.30f*(Sample(seed+i+53)-.5f));
                var dry=Dried(k);
                Blade(new Shoot(middle-.5f*along+Vector3.up*(.014f+.008f*i),along,Vector3.up*(.01f+.035f*k)+side*(.10f*(k-.5f))),
                    side,.15f*length,.24f,k-.5f,dry.shade,dry.light,0,5,true,pairs:7);
            }
        }

        // Needlekeep drops the ends of its limbs whole: a short twig with
        // finely cut sprays in pairs behind the one at its tip.
        void FallenSprays(int seed,int form)
        {
            bool small=form==1;
            for(int i=0;i<(small?3:2);i++)
            {
                float k=Sample(seed+i),a=Turn*i+2*k;
                var along=Ray(a)*(.30f+.14f*Sample(seed+i+11));
                var twig=new Shoot(Ray(a+2.2f)*(.16f+.22f*Sample(seed+i+23))-.5f*along+Vector3.up*.024f,along,
                    Ray(a+1.57f)*(.05f*(k-.5f))+Vector3.up*.014f);
                Limb(twig,default,.010f+.006f*k,3);
                for(int j=0;j<(small?3:5);j++)
                {
                    float u=Sample(seed+10*i+j+37);
                    int pair=(j+1)/2;
                    float fork=pair==0?0:(j%2==0?-1:1)*(.60f+.25f*u);
                    float length=(.24f+.11f*u)*lineage.Length;
                    var spray=Ray(a+fork)*length;
                    var dry=Dried(.6f*k+.4f*u);
                    // The midrib stands proud, so the drooping edges stay above the soil.
                    Blade(new Shoot(twig.Join(1-pair/3f,3),spray+Vector3.up*(.03f*u),Vector3.up*(.012f+.02f*u)),
                        Vector3.Cross(spray,Vector3.up).normalized,.29f*length,-.2f,.5f*(u-.5f),dry.shade,dry.light,0,3,true,pairs:14);
                }
            }
        }

        // Skirtleaf drops broad leaves that dry folded along the midrib. One
        // half lies on the ground and the other stands up from it.
        void FoldedLeaves(int seed)
        {
            for(int i=0;i<2;i++)
            {
                float k=Sample(seed+i),a=Turn*i+2*k;
                var along=Ray(a)*(.30f+.25f*Sample(seed+i+11));
                Limb(new Shoot(Ray(a+1.3f)*(.34f*Sample(seed+i+23))-.5f*along+Vector3.up*.012f,along,Vector3.up*.014f),default,.010f+.007f*k,3);
            }
            for(int i=0;i<5;i++)
            {
                float k=Sample(seed+i+37),a=Turn*i+2*k,length=(.36f+.20f*Sample(seed+i+43))*lineage.Length;
                var along=Ray(a)*length;
                float fold=.50f+.35f*k,lean=Mathf.Atan(fold*lineage.Curl)*(i%2==0?1:-1);
                var side=Vector3.Cross(along,Vector3.up).normalized*Mathf.Cos(lean)+Vector3.up*Mathf.Sin(lean);
                var middle=Ray(a+2)*(.12f+.36f*Sample(seed+i+53));
                var dry=Dried(k);
                Blade(new Shoot(middle-.5f*along+Vector3.up*(.020f+.006f*i),along,Vector3.up*(.01f+.02f*k)),
                    side,.35f*length,fold,.3f*(k-.5f),dry.shade,dry.light,0,5,true,pairs:8);
            }
        }

        // A plate of bark on its back, its long edges curled up.
        void Flake(Vector3 middle,float a,float half,float width,Color tint)
        {
            tint.a=0;
            Vector3 along=Ray(a),across=Ray(a+Mathf.PI*.5f);
            int first=points.Count;
            for(int j=0;j<3;j++)
            for(int i=0;i<3;i++)
            {
                float u=i-1,t=j-1;
                var wall=across*(u*width*(1-.22f*t*t+.12f*t*u))+Vector3.up*(.45f*width*u*u);
                Vertex(middle+along*(t*half*(1-.12f*u))+Vector3.up*.010f+wall,tint,u,.5f*j,0,margin:wall,blade:Wood);
                if(i==0 || j==0) continue;
                int q=first+3*j+i;
                Tri(q-4,q-1,q-3);
                Tri(q-1,q,q-3);
            }
        }
    }
}
