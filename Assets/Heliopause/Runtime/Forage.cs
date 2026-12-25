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
        bool bitten;

        public static int Favorite(int species) => Biome(species) switch
        {
            0 => 3, // Ribbon Sedge or Tidal Rush
            1 => 2, // Amber Cushion or Frost Rosette
            _ => throw new ArgumentOutOfRangeException(nameof(species))
        };

        // Project the model's nose about its neck pivot at full grazing pitch.
        public static float Reach(int species) => Biome(species)==0?1.30f:1.04f;
        internal string PlantName => target.name;

        internal bool TryGoal(FloraField flora,FaunaField fauna,int index,float dt,out Vector2 plant,
            float ground,Vector3 slope)
        {
            plant=default;
            avoid-=dt;
            if((retry-=dt)>0) return false;
            var p=fauna[index];
            if(!flora || !flora.Foraging || p.Running ||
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
            if(bitten) return true;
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

        internal void Bite()
        {
            if(!field || bitten || !field.Standing(in target)) return;
            field.Crop(in target,animal);
            bitten=true;
        }

        internal void Reject()
        {
            if(field && !bitten)
            {
                field.ReleaseFood(in target,animal);
                // A blocked approach need not prevent another animal eating.
                avoidX=target.east;
                avoidZ=target.north;
                avoid=6;
            }
            field=null;
            target=default;
            bitten=false;
            retry=.26f;
        }
    }

    public sealed partial class FloraField
    {
        struct Browse
        {
            public double x,z;
            public float remaining,radius;
            public uint owner;
        }

        // Occupied plants are held only while approached. A clipped tuft and
        // its immediate neighbours take longer to recover than a herd's pause.
        readonly Browse[] plots=new Browse[FaunaField.Capacity*6];
        int occupied;
        double browseX,browseZ;
        float browseY;
        uint browseSeed;
        int browseWorld=-1;

        internal bool Foraging => isActiveAndEnabled && world==World && seed==Seed(world);

        internal void AdvanceForage(float dt)
        {
            if(Foraging)
            {
                var eye=game.Rotation*game.eyes.transform.position;
                browseX=east+eye.x;
                browseZ=north+eye.z;
                browseY=height+eye.y;
            }
            if(browseWorld!=world || browseSeed!=seed)
            {
                occupied=0;
                browseWorld=world;
                browseSeed=seed;
            }
            for(int i=occupied-1;i>=0;i--)
                if((plots[i].remaining-=dt)<=0) plots[i]=plots[--occupied];
        }

        int Plot(double x,double z)
        {
            for(int i=0;i<occupied;i++)
            {
                ref var plot=ref plots[i];
                double dx=x-plot.x,dz=z-plot.z;
                if(dx*dx+dz*dz<plot.radius*plot.radius) return i;
            }
            return -1;
        }

        internal bool Claim(in Forage.Root root,uint id)
        {
            int i=Plot(root.east,root.north);
            if(i>=0)
            {
                if(plots[i].owner!=id) return false;
                plots[i].remaining=.65f;
                return true;
            }
            if(occupied==plots.Length) return false;
            plots[occupied++]=new Browse{x=root.east,z=root.north,remaining=.65f,radius=1.65f,owner=id};
            return true;
        }

        internal void ReleaseFood(in Forage.Root root,uint id)
        {
            int i=Plot(root.east,root.north);
            if(i>=0 && plots[i].owner==id) plots[i]=plots[--occupied];
        }

        internal void Crop(in Forage.Root root,uint id)
        {
            int i=Plot(root.east,root.north);
            if(i<0 || plots[i].owner!=id) return;
            plots[i].owner=0;
            plots[i].remaining=root.kind==3?24:38;
            plots[i].radius=1.25f;
        }

        internal bool Standing(in Forage.Root root)
        {
            var layer=layers[root.kind];
            var patch=layer.At(root.x,root.z);
            if(patch.x!=root.x || patch.z!=root.z || root.index>=patch.count) return false;
            ref var plant=ref patch.plants[root.index];
            double x=root.east-browseX,z=root.north-browseZ,y=plant.root.y-browseY;
            return plant.site==root.site && lines[plant.line].SpeciesName==root.name &&
                Time.unscaledTime-patch.born>=.58f && x*x+y*y+z*z<layer.far*layer.far;
        }

        // Search only the nearby, fully grown patches. No habitat resampling,
        // terrain queries, or dependence on which plants face the camera.
        internal bool FindFood(in FaunaContact p,float ground,Vector3 slope,double skipX,double skipZ,
            out Forage.Root result)
        {
            result=default;
            float reach=Forage.Reach(p.Species)*p.Scale;
            int preferred=Forage.Favorite(p.Species);
            float minSize=(Biome(p.Species)==1?.77f:.53f)*p.Scale;
            for(int pass=0;pass<2;pass++)
            {
                int kind=pass==0?preferred:preferred==3?2:3;
                var layer=layers[kind];
                float range=kind==3?3.8f:5.6f;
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
                    double originX=x*(double)layer.side,originZ=z*(double)layer.side;
                    for(int i=0;i<patch.count;i++)
                    {
                        ref var plant=ref patch.plants[i];
                        double e=originX+plant.root.x,n=originZ+plant.root.z;
                        var offset=new Vector2((float)(e-p.East),(float)(n-p.North));
                        float square=offset.sqrMagnitude;
                        if(square<.88f*reach*reach || square>range*range) continue;
                        float distance=Mathf.Sqrt(square);
                        var line=lines[plant.line];
                        float size=plant.scale*line.Length;
                        // A higher grazing jaw needs a taller plant.
                        if(size<minSize) continue;
                        float turn=1-Vector2.Dot(p.Direction,offset)/distance;
                        float cost=Mathf.Abs(distance-reach)+1.15f*turn-.19f*size;
                        if(line.Variant==(int)(p.Id%FloraLineage.Varieties)) cost-=.12f;
                        if(cost>=best) continue;
                        if((e-skipX)*(e-skipX)+(n-skipZ)*(n-skipZ)<.95f*.95f) continue;
                        float y=plant.root.y+.032f*plant.scale;
                        if(distance<reach+.25f && !Forage.Level(offset,y-ground,slope)) continue;
                        double u=e-browseX,v=n-browseZ,h=plant.root.y-browseY;
                        if(u*u+v*v+h*h>visible*visible || Plot(e,n)>=0) continue;
                        best=cost;
                        result=new Forage.Root{kind=kind,x=x,z=z,index=i,site=plant.site,
                            east=e,north=n,ground=y,name=line.SpeciesName};
                    }
                }
                if(result.name!=null) return true;
            }
            return false;
        }

        // Resolve a reported bite against the live patch, independently of the
        // animal's cached handle. Plant is relative to the feet in arc metres.
        public bool HasForage(in FaunaContact p)
        {
            if(!Foraging || p.FeedingOn==null) return false;
            double e=p.East+p.Plant.x,n=p.North+p.Plant.y;
            for(int kind=2;kind<=3;kind++)
            {
                var layer=layers[kind];
                int x=(int)Math.Floor(e/layer.side),z=(int)Math.Floor(n/layer.side);
                var patch=layer.At(x,z);
                if(patch.x!=x || patch.z!=z) continue;
                for(int i=0;i<patch.count;i++)
                {
                    ref var plant=ref patch.plants[i];
                    if(Math.Abs(e-(x*(double)layer.side+plant.root.x))<.005 &&
                        Math.Abs(n-(z*(double)layer.side+plant.root.z))<.005 &&
                        lines[plant.line].SpeciesName==p.FeedingOn) return true;
                }
            }
            return false;
        }
    }
}
