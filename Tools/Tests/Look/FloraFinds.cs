using System;
using System.Collections.Generic;
using UnityEngine;

namespace Heliopause
{
    // Copied beside the field by render.sh, whose private rows hold every plant.
    public sealed partial class FloraField
    {
        // Where the plants of one tree kind and population stand, east and north of the player.
        internal List<Vector2> Leaning(int kind,int population)
        {
            double east=game.Latitude*OceanWorld.Radius, north=game.SurfaceAngle*OceanWorld.Radius;
            var found=new List<Vector2>();
            foreach(var patch in layers[0].patches)
                foreach(ref readonly var plant in patch.plants[..patch.count])
                    if(lines[plant.line].TreeKind==kind && lines[plant.line].Population==population)
                        found.Add(new Vector2((float)(patch.x*(double)layers[0].side+plant.root.x-east),
                            (float)(patch.z*(double)layers[0].side+plant.root.z-north)));
            return found;
        }

        internal IEnumerable<(double e,double n,float y,float scale)> WildAntlers()
        {
            foreach(var bed in treeLitter.Values)
                foreach(var plant in bed.scraps)
                    if(plant.mesh%FloraGeometry.LitterForms==FloraGeometry.AntlerForm)
                        yield return (bed.x+plant.at.x,bed.z+plant.at.z,plant.at.y,plant.scale);
        }

        internal void SwitchKeepnuts(bool enabledPair)
        {
            KeepnutPair.Arrived=enabledPair;
            foreach(var patch in layers[1].patches)
                if(patch.count>0) Grow(patch,patch.x,patch.z,1,layers[1]);
        }

        internal void CheckKeepnutSites()
        {
            if(Keepnut.Site(0,.45f,5,1,4) || Keepnut.Site(0,.5f,4,1,4) ||
                Keepnut.Site(0,.5f,5,0,4) || Keepnut.Site(2,.5f,5,1,4) ||
                !Keepnut.Site(0,.46f,4.01f,.5f,4))
                throw new InvalidOperationException("Keepnut climate or fringe");
            var layer=layers[1];
            int roots=0,shrubs=0;
            foreach(var patch in layer.patches)
            {
                if(patch.count==0) continue;
                var before=patch.plants[..patch.count].ToArray();
                KeepnutPair.Arrived=false;
                Grow(patch,patch.x,patch.z,1,layer);
                if(before.Length!=patch.count) throw new InvalidOperationException("Fern count changed");
                for(int i=0;i<patch.count;i++)
                {
                    ref readonly var fern=ref patch.plants[i];
                    if(fern.shrub!=0 || before[i].lineageSite!=fern.lineageSite) throw new InvalidOperationException("Fern replaced while disabled");
                }
                KeepnutPair.Arrived=true;
                Grow(patch,patch.x,patch.z,1,layer);
                if(before.Length!=patch.count) throw new InvalidOperationException("Rebuilt count changed");
                var sky=new float[patch.count];
                CrownLight(patch,sky);
                for(int i=0;i<patch.count;i++)
                {
                    ref readonly var plant=ref patch.plants[i];
                    roots++;
                    if(before[i].lineageSite!=plant.lineageSite || before[i].Model!=plant.Model)
                        throw new InvalidOperationException("Rebuilt site differs");
                    if(plant.shrub==0) continue;
                    if(sky[i]<.5f) throw new InvalidOperationException("Keepnut in deep shade");
                    shrubs++;
                }
            }
            if(shrubs==0) throw new InvalidOperationException("No Keepnuts");
            Debug.Log($"LOOK keepnut {shrubs} shrubs among {roots} original fern sites, same after rebuild");
            for(int lod=0;lod<3;lod++)
            {
                int budget=int.MaxValue;
                for(int line=LinesPerSpecies;line<2*LinesPerSpecies;line++)
                {
                    var fern=Build(line,lod);
                    budget=Math.Min(budget,fern.triangles.Length/3);
                    Destroy(fern);
                }
                for(int form=0;form<Keepnut.Forms;form++)
                {
                    var shrub=Build(FirstKeepnut+form,lod);
                    int cost=shrub.triangles.Length/3;
                    Destroy(shrub);
                    if(cost>budget) throw new InvalidOperationException("Keepnut exceeds fern budget");
                    Debug.Log($"LOOK keepnut form {form} lod {lod} {cost} triangles vs {budget} minimum fern");
                }
            }
        }

        internal double FanDusk(Vector3 trough,Vector3 axis,double start,double freeze)
        {
            var row=new List<(double east,double north,float along,Specimen plant)>();
            var layer=layers[3];
            foreach(var patch in layer.patches)
                foreach(ref readonly var plant in patch.plants[..patch.count])
                {
                    if(!lines[plant.line].Thawfold || plant.buried) continue;
                    double e=patch.x*(double)layer.side+plant.root.x,n=patch.z*(double)layer.side+plant.root.z;
                    var delta=new Vector3((float)(e-game.Latitude*OceanWorld.Radius),0,
                        (float)(n-game.SurfaceAngle*OceanWorld.Radius))-trough;
                    float along=Vector3.Dot(delta,axis);
                    if(along < -1.5f || along>6 || Mathf.Abs(Vector3.Cross(delta,axis).y)>1) continue;
                    row.Add((e,n,along,plant));
                }
            if(row.Count<2) throw new System.InvalidOperationException("Missing Thawfold row");
            row.Sort((a,b)=>a.along.CompareTo(b.along));
            // Prefer a balance of fully spread and silver fans over half-folded ones.
            double dusk=start;
            float best=-1;
            for(int i=0;i<=256;i++)
            {
                double epoch=start+(freeze-start)*i/256;
                float open=0,closed=0;
                foreach(var fan in row)
                {
                    float t=FanThaw(fan.east,fan.north,fan.plant,epoch,out _,out _);
                    open+=t*t*t;
                    closed+=(1-t)*(1-t)*(1-t);
                }
                if(open*closed<=best) continue;
                best=open*closed;
                dusk=epoch;
            }
            foreach(var fan in row)
            {
                float thaw=FanThaw(fan.east,fan.north,fan.plant,dusk,out float pocket,out float air);
                Debug.Log(System.FormattableString.Invariant($"LOOK fan {fan.east:F3},{fan.north:F3} along {fan.along:F2} pocket {pocket:F3} air {air:F3} thaw {thaw:F3}"));
            }
            return dusk;
        }

        internal void SilverDetail(int detail)
        {
            for(int age=0;age<silverFans.Length;age++)
            {
                if(silverFans[age]) Destroy(silverFans[age]);
                silverFans[age]=SilverFan(age,detail);
            }
        }

        // A Knifefan still shut in its spear with an open adult beside it.
        internal List<(Vector3 young,Vector3 old,float tall)> KnifefanPairs()
        {
            double east=game.Latitude*OceanWorld.Radius, north=game.SurfaceAngle*OceanWorld.Radius;
            var layer=layers[0];
            var fans=new List<(Vector3 at,float age,float tall)>();
            foreach(var patch in layer.patches)
                foreach(ref readonly var plant in patch.plants[..patch.count])
                    if(lines[plant.line].Name=="Knifefan" && !plant.harm.Any && !plant.buried && plant.remaining>.95f)
                        fans.Add((new Vector3((float)(patch.x*(double)layer.side+plant.root.x-east),plant.ground-game.Local.Position.y,
                            (float)(patch.z*(double)layer.side+plant.root.z-north)),plant.ecology.Age,plant.scale*Body(plant.line).Height));
            var pairs=new List<(Vector3 young,Vector3 old,float tall)>();
            foreach(var y in fans)
                foreach(var o in fans)
                    if(y.age is >.05f and <.09f && o.age is >.2f and <.75f && (y.at-o.at).magnitude is >2 and <7)
                        pairs.Add((y.at,o.at,o.tall));
            pairs.Sort((a,b)=>(a.young-a.old).sqrMagnitude.CompareTo((b.young-b.old).sqrMagnitude));
            return pairs;
        }

        internal void CheckSunroof(double e,double n)
        {
            int i=(int)Math.Floor(e/TreeSide),j=(int)Math.Floor(n/TreeSide);
            if(stands.TryGetValue(StandSlot(i,j),out var stand) && stand.x==i && stand.z==j)
                foreach(var (root,scale,kind) in stand.roots)
                    if(FloraGeometry.Trees[kind].Name=="Sunroof" && Math.Abs(i*(double)TreeSide+root.x-e)<.05 &&
                        Math.Abs(j*(double)TreeSide+root.z-n)<.05)
                    {
                        Debug.Log($"LOOK Sunroof at {e:F2},{n:F2} in stand {i},{j} scale {scale:F3}, {stands.Count} stands cached");
                        return;
                    }
            throw new InvalidOperationException("Sunroof missing from distant crowns");
        }

        // The picture clock is frozen. Put the footstep two seconds before it.
        internal void BrookStep(Vector3 at)
        {
            Tremor.Feel(east+at.x,north+at.z,Tremor.Step);
            Shudder(game.EcologyTime-2);
        }

        // Grown, whole and standing by themselves, the clearest first.
        internal List<(Vector3 at,float tall,string name)> Portraits(int species,Vector3 near,float within,
            Dictionary<Vector3,Vector3> facing=null)
        {
            double east=game.Latitude*OceanWorld.Radius, north=game.SurfaceAngle*OceanWorld.Radius;
            float height=game.Local.Position.y;
            var layer=layers[species];
            var all=new List<(Vector3 at,float tall,string name,float score)>();
            foreach(var patch in layer.patches)
                foreach(ref readonly var plant in patch.plants[..patch.count])
                {
                    if(plant.ecology.Stage!=FloraStage.Mature || plant.harm.Any || plant.buried || plant.remaining<.95f) continue;
                    var at=new Vector3((float)(patch.x*(double)layer.side+plant.root.x-east),plant.ground-height,
                        (float)(patch.z*(double)layer.side+plant.root.z-north));
                    float away=(at-near).magnitude;
                    if(away>within) continue;
                    if(facing!=null) facing[at]=plant.rotation*Vector3.forward;
                    float tall=plant.redArch ? 1.12f : plant.shrub!=0 ? Keepnut.Height(Keepnut.Grown) : Body(plant.line).Height;
                    string name=plant.redArch ? "Red Arch" : plant.shrub!=0 ? "Keepnut" : lines[plant.line].Name;
                    all.Add((at,plant.scale*tall,name,plant.scale-away*.008f));
                }
            all.Sort((a,b)=>b.score.CompareTo(a.score));
            return all.ConvertAll(p=>(p.at,p.tall,p.name));
        }

        internal int PopulationAt(Vector3 at)
        {
            double east=game.Latitude*OceanWorld.Radius, north=game.SurfaceAngle*OceanWorld.Radius;
            float best=1;
            int population=-1;
            foreach(var patch in layers[0].patches)
                foreach(ref readonly var plant in patch.plants[..patch.count])
                {
                    var p=new Vector3((float)(patch.x*(double)layers[0].side+plant.root.x-east),at.y,
                        (float)(patch.z*(double)layers[0].side+plant.root.z-north));
                    float gap=(p-at).sqrMagnitude;
                    if(gap>=best) continue;
                    best=gap;
                    population=lines[plant.line].Population;
                }
            return population;
        }
    }
}
