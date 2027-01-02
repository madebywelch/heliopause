using System;
using System.Collections.Generic;
using UnityEngine;
using static Heliopause.OceanWorld;

namespace Heliopause
{
    public sealed partial class FloraField
    {
        internal readonly struct StandingTrunk
        {
            internal readonly double East,North;
            internal readonly int Variant,Population;
            internal readonly float Root,Radius,Bottom,Top;

            internal StandingTrunk(double east,double north,float root,float radius,float bottom,float top,int variant,int population)
            {
                Variant=variant;
                Population=population;
                East=east;
                North=north;
                Root=root;
                Radius=radius;
                Bottom=bottom;
                Top=top;
            }
        }

        static bool Reserved(HearthRange[] sites,double east,double north,float radius)
        {
            foreach(var hearth in sites)
                if(hearth!=null && hearth.Occupied(east,north,radius)) return true;
            return false;
        }

#if UNITY_EDITOR
        // A fresh woodland census needs species and habitat, before meshing
        // collision cylinders. Keep the field's root and rock tests.
        internal delegate void WoodlandVisitor(double square,double east,double north,int x,int z,int rows,Habitat bed,int kind);
#endif

        // Standing trunk and stump cylinders intersecting a local disc, in world metres.
        // The caller supplies this world's rock footprints and authoritative cuts.
        // No scene, streamed terrain, physics or change of the active planet.
        internal static void SolidTrunks(int world,double east,double north,float reach,FloraHistory history,
            Func<int,double,double,float,bool> rock,List<StandingTrunk> results
#if UNITY_EDITOR
            ,WoodlandVisitor census=null
#endif
            )
        {
            results.Clear();
            if(world is not (0 or 2)) return;
            if(!double.IsFinite(east) || !double.IsFinite(north) || !float.IsFinite(reach) || reach<0 ||
                Math.Abs(east)>2*RadiusOf(world) || Math.Abs(north)>4*RadiusOf(world) || reach>RadiusOf(world))
                throw new ArgumentOutOfRangeException(nameof(reach));
            if(rock==null) throw new ArgumentNullException(nameof(rock));
            // Include a leaning leader outside the disc. The tallest willow
            // leans under 2 m at unit scale and scale stays below two.
            double margin=reach+4;
            int west=(int)Math.Floor((east-margin)/TreeSide),right=(int)Math.Floor((east+margin)/TreeSide);
            int south=(int)Math.Floor((north-margin)/TreeSide),top=(int)Math.Floor((north+margin)/TreeSide);
            var deposits=new List<Lode>();
            var reserved=world==2?new HearthRange[4]:null;
            uint seed=Seed(world);
            double globe=RadiusOf(world);
            int rows=RowsForTrees(world);
            for(int j=south;j<=top;j++)
            for(int i=west;i<=right;i++)
            {
                double x=i*(double)TreeSide,z=j*(double)TreeSide;
                Strata.Near(world,x+TreeSide*.5,z+TreeSide*.5,TreeSide*.75f,deposits);
                if(world==2) HearthRange.Protect(world,x,z,reserved);
                for(int a=0;a<rows*rows;a++)
                {
                    uint site=RootOffset(world,0,i,j,a,rows,TreeSide/(float)rows,
                        out uint state,out float u,out float v);
                    double e=x+u,b=z+v,dx=e-east,dz=b-north;
                    double square=dx*dx+dz*dz;
                    if(square>margin*margin) continue;
                    history.confirmed.TryGetValue((world,seed,i*rows+a%rows,j*rows+a/rows),out var cut);
                    var log=cut.log;
                    if(log!=null)
                    {
                        if(world!=0 || Homes.Overgrown(world,e,b,0)) continue;
                        // Like LostSupport, retire the pair if the log bed was dug away.
                        double le=e+log.Displacement.x,ln=b+log.Displacement.z;
                        if(GroundLedger.Disturbed(world,le,ln) || Struck(world,le,ln)) continue;
                    }
                    float grove=1;
                    if(rows!=TreeRows && !InGrove(e,b,site,out grove)) continue;
                    float growth=Habitat.Regrowth(world,e,b,0);
                    if(growth<=.09f || GroundLedger.Disturbed(world,e,b) || Struck(world,e,b) ||
                        !RootBed(e,b,0,false,world,out float y,out var normal) ||
                        !Recruit(world,0,e,b,y,normal,state,deposits,false,out var habitat,out int variant,
                            out float poison,out _) || !VisibleRoot(e,b,survey:world)) continue;
                    float scale=Stature(world,0,in habitat,growth,poison,false,ref state);
                    if(!RootZone(e,b,y,scale,world) || world==2 && Reserved(reserved,e,b,WickRoom)) continue;

                    if(grove<1) scale*=GroveScale(grove);

                    var tilt=Quaternion.FromToRotation(Vector3.up,Vector3.Lerp(Vector3.up,normal,.12f));
                    var rotation=tilt*Quaternion.AngleAxis(360*Draw(ref state),Vector3.up);
                    var line=FloraLineage.For(world,0,variant);
                    var point=PointOn(world,e/globe,b/globe);
                    int family=FamilyPopulation(point,Basin(line.VarietySeed),Draw(ref state));
                    if(family!=0) line=FloraLineage.For(world,0,variant,family);
                    if(rows!=TreeRows && log==null && !WoodEdge(point,in habitat,in line,site)) continue;
                    if(world==0 && ReliefMap.Revision>=2)
                    {
                        int kind=TreeKindAt(in habitat,i*rows+a%rows,j*rows+a/rows,rows,e,b);
                        if(kind!=0)
                        {
                            if(Crowded(FloraGeometry.Trees[kind],e,b,scale)) continue;
                            line=FloraLineage.For(world,0,0,family).AsTree(kind);
                            if(line.Tree.Swept) rotation=FloraGeometry.TreeKind.Downwind;
                        }
                    }
#if UNITY_EDITOR
                    if(census!=null)
                    {
                        if(square<=reach*reach && !rock(world,e,b,TreeRockClearance))
                            census(square,e,b,i*rows+a%rows,j*rows+a/rows,rows,habitat,line.TreeKind);
                        continue;
                    }
#endif
                    // Age and mutation are deterministic. Bound the effect of
                    // local weather and litter by using full resource supply.
                    if(log!=null)
                    {
                        scale=log.Scale;
                        rotation=log.initial;
                    }
                    else
                    {
                        scale*=FloraEcology.At(in line,site,1,1,1,LifeClock.Now,mixedAges:rows!=TreeRows).Scale;
                        if(world==2) scale=Mathf.Max(Wickwood.Minimum,scale);
                    }
                    float root=y-TreeBurial*scale;
                    var stem=log==null?FloraGeometry.GrowTrunk(line):FloraGeometry.WillowStump(line);
                    stem.TrunkBounds(rotation,out float radius,out float low,out float high);
                    radius*=scale;
                    // A listener may need to regenerate a rock tile. Only ask
                    // for roots that would otherwise block this placement.
                    if(square<=(reach+radius)*(reach+radius) && !rock(world,e,b,TreeRockClearance))
                        results.Add(new(e,b,root,radius,root+low*scale,root+high*scale,variant,family));
                }
            }
        }
    }

    public sealed partial class FloraGeometry
    {
        // Use the collision rings, including all Wickwood stems. Finish would
        // allocate a Unity mesh and require a scene thread.
        internal void TrunkBounds(Quaternion rotation,out float radius,out float low,out float high)
        {
            float square=0;
            low=float.PositiveInfinity;
            high=float.NegativeInfinity;
            foreach(var vertex in points)
            {
                var p=rotation*vertex;
                square=Mathf.Max(square,p.x*p.x+p.z*p.z);
                low=Mathf.Min(low,p.y);
                high=Mathf.Max(high,p.y);
            }
            radius=Mathf.Sqrt(square);
        }
    }
}
