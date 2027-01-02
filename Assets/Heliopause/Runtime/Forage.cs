using System;
using UnityEngine;
using static Heliopause.OceanWorld;

namespace Heliopause
{
    // Keep a handle to an existing plant. Patch slots and compacted indices
    // are reused as the observer travels, so both coordinates and site matter.
    public struct Forage
    {
        internal struct Root
        {
            public int kind,x,z,index,site;
            public double east,north;
            public float ground;
            public string name;

            public Vector2 Offset(in FaunaContact animal) =>
                new((float)(east-animal.East),(float)(north-animal.North));
        }

        FloraField field;
        Root target;
        uint animal;
        float retry,stalled,best,avoid;
        double avoidX,avoidZ;

        public static int Favorite(int species) => FaunaPopulation.BodyPlan(species) switch
        {
            0 => 3, // Ribbon Sedge or Tidal Rush
            1 => 2, // Amber Cushion or Frost Rosette
            _ => throw new ArgumentOutOfRangeException(nameof(species))
        };

        // Project the model's nose about its neck pivot at full grazing pitch.
        public static float Reach(int species) => species==FaunaKinds.Lowmane?1.24f:FaunaPopulation.BodyPlan(species)==0?1.30f:1.04f;
        internal bool HasTarget => field;
        internal string PlantName => target.name;
        // On its way to a tuft that somebody planted, out of its usual round.
        internal bool Drawn { get; private set; }
        internal bool Seeks(in Root root) => Drawn && target.x==root.x && target.z==root.z && target.site==root.site;

        internal bool Choose(FloraField flora,in Root root,uint id)
        {
            Reject();
            if(!flora.Claim(in root,id)) return false;
            (field,target,animal)=(flora,root,id);
            retry=stalled=0;
            best=float.MaxValue;
            return Drawn=true;
        }

        internal bool TryGoal(FloraField flora,FaunaField fauna,int index,float dt,out Vector2 plant,
            float ground,Vector3 slope)
        {
            plant=default;
            avoid-=dt;
            if((retry-=dt)>0) return false;
            var p=fauna[index];
            if(!flora || !flora.Foraging || p.Running || p.Predator ||
                field && (field!=flora || animal!=p.Id || !field.Standing(in target)))
            {
                Reject();
                return false;
            }
            if(!field)
            {
                if(!flora.FindFood(in p,ground,slope,avoid>0?avoidX:double.PositiveInfinity,avoidZ,out target))
                {
                    // Desynchronise retries, especially outside the live plant ring.
                    retry=.47f+.54f*((p.Id>>8)&255)/255;
                    return false;
                }
                field=flora;
                animal=p.Id;
                retry=stalled=0;
                best=float.MaxValue;
            }
            plant=target.Offset(in p);
            float distance=plant.magnitude;
            // A root on the far lip of a terrace can appear close in plan.
            // Require the ground under the muzzle to meet the stance plane.
            if(distance<Reach(p.Species)*p.Scale+.25f &&
                !Level(plant,target.ground-ground,slope))
            {
                Reject();
                plant=default;
                return false;
            }
            if(distance<best-.18f) { best=distance; stalled=0; }
            else stalled+=dt;
            if(stalled>5 || !field.Claim(in target,animal))
            {
                Reject();
                plant=default;
                return false;
            }
            return true;
        }

        internal static bool Level(Vector2 offset,float rise,Vector3 slope) =>
            Mathf.Abs(offset.x*slope.x+offset.y*slope.z+rise*slope.y)<.14f;

        internal float Bite(float dt,out int seeds)
        {
            seeds=0;
            if(!field || !field.Standing(in target)) return 0;
            stalled=0;
            return field.Crop(in target,animal,dt,out seeds);
        }

        internal void Reject()
        {
            if(field)
            {
                field.ReleaseFood(in target,animal);
                // A blocked approach need not prevent another animal eating.
                avoidX=target.east;
                avoidZ=target.north;
                avoid=6;
            }
            field=null;
            target=default;
            Drawn=false;
            retry=.26f;
        }
    }

    public sealed partial class FloraField
    {
        struct Browse
        {
            public Forage.Root root;
            public float lease,radius,remaining,renewal;
            public uint owner,terrain;
            public int planet;
            public double clippedAt;
            public float clipped;
            public bool changed;
            public readonly bool Here(int world,uint seed) => planet==world && terrain==seed;
        }

        // The lease protects a grazer's approach. Its clipped roots keep
        // growing independently after that animal flees or leaves the area.
        internal const float Stubble=.28f;
        // A fan can lose its outer third once. Leave the stalk and runner
        // intact, and wait for a full replacement before offering it again.
        internal const float FanBase=.67f;
        static bool OpenFan(in Specimen plant) =>
            plant.thaw>=1 && plant.ecology.Stage==FloraStage.Mature && !plant.harm.Any;
        readonly Browse[] plots=new Browse[FaunaField.Capacity*12];
        int occupied;
        double lastBrowseTime;
        double browseX,browseZ;
        float browseY;
        uint browseSeed;
        int browseWorld=-1;

        internal bool Foraging => isActiveAndEnabled && world==World && seed==Seed(world);
        public int CompletedMeals {get;private set;}
        public int CroppedPlants
        {
            get
            {
                int count=0;
                for(int i=0;i<occupied;i++)
                    if(plots[i].Here(world,seed) && plots[i].remaining<1) count++;
                return count;
            }
        }

        internal void AdvanceForage(float dt)
        {
            if(!(dt>0) || !float.IsFinite(dt)) return;
            if(Foraging)
            {
                var eye=game.Rotation*game.eyes.transform.position;
                browseX=east+eye.x;
                browseZ=north+eye.z;
                browseY=height+eye.y;
            }
            if(browseWorld!=world || browseSeed!=seed)
            {
                CompletedMeals=0;
                browseWorld=world;
                browseSeed=seed;
            }
            // Fauna sleep during orbit and transfer. Count that interval
            // once when the surface simulation resumes.
            double now=game.EcologyTime;
            double elapsed=now-lastBrowseTime;
            lastBrowseTime=now;
            float recovery=elapsed>1 ? (float)Math.Min(600,elapsed) : dt;
            for(int i=occupied-1;i>=0;i--)
            {
                ref var plot=ref plots[i];
                if(plot.terrain!=Seed(plot.planet))
                {
                    plots[i]=plots[--occupied];
                    continue;
                }
                if(plot.owner!=0 && (plot.lease-=recovery)>0) continue;
                plot.owner=0;
                // The durable stand owns regrowth. Keep a finished bite only
                // until the crew channel has published it.
                if(plot.planet==0 && plot.root.kind==3 && sedgeBeds.Count>0 &&
                    sedgeBeds.ContainsKey((plot.root.x,plot.root.z,plot.root.site)))
                {
                    if(!plot.changed || game.Crew?.Active!=true) plots[i]=plots[--occupied];
                    continue;
                }
                plot.radius=1.05f;
                var patch=plot.Here(world,seed)?Locate(in plot.root):null;
                if(plot.clipped>0)
                    plot.remaining=Regrow(plot.root.kind,plot.clipped,plot.renewal,now-plot.clippedAt,plot.planet);
                else
                {
                    if(patch!=null) plot.renewal=patch.plants[plot.root.index].ecology.Regrowth;
                    plot.remaining=Regrow(plot.root.kind,plot.remaining,plot.renewal,recovery,plot.planet);
                }
                if(patch!=null)
                {
                    ref var plant=ref patch.plants[plot.root.index];
                    plant.remaining=plot.remaining;
                    Resize(ref plant,plot.root.kind);
                }
                if(plot.remaining>=1) plots[i]=plots[--occupied];
            }
        }

        // Recycled or compacted patches can put a surviving root at a
        // different index. Relink the plot by its original lattice site.
        void RestoreBrowse(Patch patch,int species)
        {
            for(int i=0;i<occupied;i++)
            {
                ref var plot=ref plots[i];
                ref var root=ref plot.root;
                if(root.kind!=species || root.x!=patch.x || root.z!=patch.z || !plot.Here(world,seed)) continue;
                for(int j=0;j<patch.count;j++)
                {
                    ref var plant=ref patch.plants[j];
                    if(plant.bloom || plant.site!=root.site) continue;
                    root.index=j;
                    plant.remaining=plot.remaining;
                    break;
                }
            }
        }

        int Plot(double x,double z)
        {
            for(int i=0;i<occupied;i++)
            {
                ref var plot=ref plots[i];
                if(!plot.Here(world,seed)) continue;
                double dx=x-plot.root.east,dz=z-plot.root.north;
                if(dx*dx+dz*dz<plot.radius*plot.radius) return i;
            }
            return -1;
        }

        internal bool Claim(in Forage.Root root,uint id)
        {
            if(id==0 || !CanBrowse(root.kind,root.x,root.z,root.site)) return false;
            int i=Plot(root.east,root.north);
            if(i>=0)
            {
                if(plots[i].owner!=id) return false;
                plots[i].lease=.65f;
                return true;
            }
            // A new visitor needs a ripe stand. The lease above lets the
            // same animal finish its pulls after the first mouthful.
            if(Planted(in root,out var plug) && plug.Blades(game.EcologyTime)<.9f) return false;
            if(occupied==plots.Length) return false;
            plots[occupied++]=new Browse{root=root,remaining=1,lease=.65f,radius=1.65f,
                owner=id,planet=world,terrain=seed};
            return true;
        }

        internal void ReleaseFood(in Forage.Root root,uint id)
        {
            int i=Plot(root.east,root.north);
            if(i<0 || plots[i].owner!=id) return;
            if(plots[i].remaining>=1) plots[i]=plots[--occupied];
            else plots[i].owner=0;
        }

        internal float Crop(in Forage.Root root,uint id,float dt) => Crop(in root,id,dt,out _);

        internal float Crop(in Forage.Root root,uint id,float dt,out int seeds)
        {
            seeds=0;
            if(!(dt>0) || !float.IsFinite(dt) || !CanBrowse(root.kind,root.x,root.z,root.site)) return 0;
            int i=Plot(root.east,root.north);
            if(i<0 || plots[i].owner!=id) return 0;
            if(Planted(in root,out var plug)) return CropPlanted(ref plots[i],in plug,dt);
            if(Locate(in root) is not Patch patch) return 0;
            ref var plot=ref plots[i];
            ref var plant=ref patch.plants[root.index];
            bool fan=lines[plant.line].Thawfold;
            if(fan && !OpenFan(in plant)) return 0;
            float limit=fan?FanBase:Stubble;
            float duration=3+.68f*plant.ecology.Forage;
            float before=plant.remaining;
            plot.remaining=plant.remaining=Mathf.Max(limit,plant.remaining-dt*(1-Stubble)/duration);
            // The scanner loses the ripe bunch at this same cut. One pit
            // per berry in the oldest of StovecushionMesh's eight bunches.
            if(world==2 && root.kind==1 && before>=.9f && plant.remaining<.9f &&
                plant.fruit<8 && plant.fruit-Mathf.Floor(plant.fruit)>.9f*.75f) seeds=3;
            plot.renewal=plant.ecology.Regrowth;
            // The change per frame on Lumen is below float precision.
            // Count from the bite itself, including in single-player games.
            if(game.Crew?.Active==true || world==2 && root.kind is 1 or 2 or 3)
            {
                plot.clipped=plot.remaining;
                plot.clippedAt=game.EcologyTime;
                plot.changed=true;
            }
            Resize(ref plant,root.kind);
            if(plot.remaining<=limit)
            {
                plot.owner=0;
                CompletedMeals++;
            }
            return Mathf.Clamp((before-plot.remaining)*duration/(1-Stubble),0,dt);
        }

        internal static float Regrow(int kind,float clipped,float renewal,double elapsed,int planet=0)
        {
            // A hand-sized lobe grows back only a few millimetres a year.
            // The cushion keeps its dome. Another cohort ripens each local day.
            float seconds=planet==2 && kind is 1 or 3?(float)SolarSystem.DayOf(2):
                planet==2 && kind==2?40*Raintripe.Year:kind==3?70:108;
            return Mathf.Min(1,clipped+(float)Math.Max(0,elapsed)*(.55f+.8f*renewal)/seconds);
        }

        Patch Locate(in Forage.Root root)
        {
            var patch=layers[root.kind].At(root.x,root.z);
            return patch.x==root.x && patch.z==root.z && (uint)root.index<patch.count &&
                patch.plants[root.index].site==root.site ? patch : null;
        }

        internal bool Standing(in Forage.Root root)
        {
            if(!CanBrowse(root.kind,root.x,root.z,root.site)) return false;
            if(Planted(in root,out var plug)) return plug.Blades(game.EcologyTime)>Eaten;
            if(Locate(in root) is not Patch patch) return false;
            var layer=layers[root.kind];
            ref var plant=ref patch.plants[root.index];
            double x=root.east-browseX,z=root.north-browseZ,y=plant.root.y-browseY;
            var line=lines[plant.line];
            return (line.Thawfold ? OpenFan(in plant) && plant.remaining>FanBase : plant.remaining>Stubble) &&
                (plant.redArch?"Red Arch":line.SpeciesName)==root.name &&
                Time.unscaledTime-patch.born>=.58f && x*x+y*y+z*z<layer.far*layer.far;
        }

        // Search only the nearby, fully grown patches. No habitat resampling,
        // terrain queries, or dependence on which plants face the camera.
        internal bool FindFood(in FaunaContact p,float ground,Vector3 slope,double skipX,double skipZ,
            out Forage.Root result,bool wideSearch=false)
        {
            result=default;
            if(p.Predator) return false;
            float reach=Forage.Reach(p.Species)*p.Scale;
            int preferred=Forage.Favorite(p.Species);
            bool lowmane=p.Species==FaunaKinds.Lowmane;
            float minSize=(lowmane?.055f:p.BodyPlan==1?.77f:.53f)*p.Scale;
            for(int pass=0;pass<(lowmane?3:2);pass++)
            {
                int kind=lowmane?3-pass:pass==0?preferred:preferred==3?2:3;
                var layer=layers[kind];
                float range=wideSearch?14:kind==1?8:kind==3?3.8f:5.6f;
                float visible=layer.far*.92f;
                double dx=p.East-browseX,dz=p.North-browseZ;
                if(dx*dx+dz*dz>(visible+range)*(visible+range)) continue;
                float best=float.MaxValue;
                int minX=(int)Math.Floor((p.East-range)/layer.side),maxX=(int)Math.Floor((p.East+range)/layer.side);
                int minZ=(int)Math.Floor((p.North-range)/layer.side),maxZ=(int)Math.Floor((p.North+range)/layer.side);
                for(int z=minZ;z<=maxZ;z++)
                for(int x=minX;x<=maxX;x++)
                {
                    var patch=layer.At(x,z);
                    if(patch.x!=x || patch.z!=z || Time.unscaledTime-patch.born<.58f) continue;
                    // A herd can walk a few metres farther for a dense stand.
                    // An individual choosing its next bite still favours reach.
                    float density=wideSearch ? patch.count/(float)(layer.rows*layer.rows) : 0;
                    double originX=x*(double)layer.side,originZ=z*(double)layer.side;
                    var plants=patch.plants;
                    for(int i=0;i<patch.count;i++)
                    {
                        ref var plant=ref plants[i];
                        double e=originX+plant.root.x,n=originZ+plant.root.z;
                        var offset=new Vector2((float)(e-p.East),(float)(n-p.North));
                        float square=offset.sqrMagnitude;
                        if(square<.88f*reach*reach || square>range*range) continue;
                        float distance=Mathf.Sqrt(square);
                        var line=lines[plant.line];
                        if(lowmane && kind==3 && (!line.Thawfold || !OpenFan(in plant))) continue;
                        float size=plant.scale*line.Length;
                        // A higher grazing jaw needs a taller plant.
                        if(kind==1 && plant.fruit>=8) continue;
                        if(plant.bloom || size<minSize || plant.ecology.Forage<.18f || plant.remaining<1 || plant.harm.Any || plant.shy) continue;
                        if(!CanBrowse(kind,x,z,plant.site)) continue;
                        if(plant.transplanted && sedgeBeds.TryGetValue((x,z,plant.site),out var donor) &&
                            !Ripe((x,z,plant.site),donor,out _)) continue;
                        float turn=1-Vector2.Dot(p.Direction,offset)/distance;
                        float cost=Mathf.Abs(distance-reach)+1.15f*turn-.19f*size-(.32f+3*density)*plant.ecology.Forage;
                        if(line.Variant==(int)(p.Id%FloraLineage.Varieties)) cost-=.12f;
                        if(cost>=best) continue;
                        if((e-skipX)*(e-skipX)+(n-skipZ)*(n-skipZ)<.95f*.95f) continue;
                        float y=plant.ground;
                        if(distance<reach+.25f && !Forage.Level(offset,y-ground,slope)) continue;
                        double u=e-browseX,v=n-browseZ,h=plant.root.y-browseY;
                        if(u*u+v*v+h*h>visible*visible || Plot(e,n)>=0) continue;
                        best=cost;
                        result=new Forage.Root{kind=kind,x=x,z=z,index=i,site=plant.site,
                            east=e,north=n,ground=y,name=plant.redArch?"Red Arch":line.SpeciesName};
                    }
                }
                if(result.name!=null) return true;
            }
            return false;
        }

        // The height of the edge of the fan that somebody eats. The tolerance
        // covers the centimetres that a packet to a guest rounds away.
        internal bool FanRim(double e,double n,out float rim)
        {
            rim=0;
            if(!Foraging || world!=2) return false;
            var layer=layers[3];
            double best=.06*.06;
            for(int k=0;k<4;k++)
            {
                int x=(int)Math.Floor((e+(k%2==0?-.06:.06))/layer.side),z=(int)Math.Floor((n+(k<2?-.06:.06))/layer.side);
                var patch=layer.At(x,z);
                if(patch.x!=x || patch.z!=z) continue;
                for(int i=0;i<patch.count;i++)
                {
                    ref var plant=ref patch.plants[i];
                    double dx=e-x*(double)layer.side-plant.root.x,dz=n-z*(double)layer.side-plant.root.z;
                    var line=lines[plant.line];
                    if(!line.Thawfold || dx*dx+dz*dz>=best) continue;
                    best=dx*dx+dz*dz;
                    rim=plant.root.y+plant.scale*FloraGeometry.FanHeight(line,plant.remaining);
                }
            }
            return rim!=0;
        }

        // Resolve a reported bite against the live patch, independently of the
        // animal's cached handle. Plant is relative to the feet in arc metres.
        public bool HasForage(in FaunaContact p)
        {
            if(!Foraging || p.FeedingOn==null) return false;
            double e=p.East+p.Plant.x,n=p.North+p.Plant.y;
            int first=p.Species==FaunaKinds.Lowmane?1:2;
            for(int kind=first;kind<=3;kind++)
            {
                var layer=layers[kind];
                int x=(int)Math.Floor(e/layer.side),z=(int)Math.Floor(n/layer.side);
                var patch=layer.At(x,z);
                if(patch.x!=x || patch.z!=z) continue;
                var plants=patch.plants;
                for(int i=0;i<patch.count;i++)
                {
                    ref var plant=ref plants[i];
                    if(!plant.bloom && Math.Abs(e-(x*(double)layer.side+plant.root.x))<.005 &&
                        Math.Abs(n-(z*(double)layer.side+plant.root.z))<.005 &&
                        lines[plant.line].SpeciesName==p.FeedingOn) return true;
                }
            }
            return false;
        }
    }
}
