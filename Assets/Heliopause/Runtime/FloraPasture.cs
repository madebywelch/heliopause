using System;
using System.Collections.Generic;
using UnityEngine;
using static Heliopause.OceanWorld;
using Change=Heliopause.CrewPlants.Change;
using ReedAction=Heliopause.FloraField.ReedAction;
using Site=System.ValueTuple<int,int,int>;

namespace Heliopause
{
    public sealed partial class FloraField
    {
        internal const int MaxSedges=1024, RootSeconds=30;
        internal Dictionary<Site,Change> sedges => history.sedges;
        internal readonly Dictionary<Site,Site> sedgeBeds=new();
        // Only grass beds participate in the herd's pasture search.
        readonly Dictionary<Site,Site> shrubBeds=new();
        Dictionary<Site,Site> Beds(Site site) => site.Item3>=Change.ShrubTag?shrubBeds:sedgeBeds;
        readonly Dictionary<int,Site> hands=new();
        int Gardener => game.Crew?.Active==true?game.Crew.LocalPeer:0;

        internal static uint SedgePoint(Site site,out double e,out double n)
        {
            var (x,z,a)=site;
            if(a>=Change.ShrubTag) return NutPoint((x,z,a-Change.ShrubTag),out e,out n);
            uint family=RootOffset(0,3,x,z,a,GrassRows,GrassSide/(float)GrassRows,out _,out float u,out float v);
            e=x*(double)GrassSide+u;
            n=z*(double)GrassSide+v;
            return family;
        }

        internal bool CarriedSedge(int peer,out Change plug)
        {
            plug=default;
            return hands.TryGetValue(peer,out var key) && sedges.TryGetValue(key,out plug);
        }

        void DisturbSedge(Site site)
        {
            var (x,z,a)=site;
            bool shrub=a>=Change.ShrubTag;
            if(world==0 && layers[shrub?1:3].At(x,z) is Patch patch && patch.x==x && patch.z==z) patch.refill=true;
            if(shrub)
            {
                nutStands.Remove((x,z));
                return;
            }
            for(int i=occupied-1;i>=0;i--)
            {
                ref var p=ref plots[i];
                if(p.planet==0 && p.root.kind==3 && (p.root.x,p.root.z,p.root.site)==site)
                    plots[i]=plots[--occupied];
            }
        }

        void ClearSedge()
        {
            foreach(var plant in sedges.Values)
            {
                if(!plant.Placed) DisturbSedge(plant.Donor);
                DisturbSedge(plant.Bed);
            }
            ClearCases();
            sedges.Clear();
            hands.Clear();
            sedgeBeds.Clear();
            shrubBeds.Clear();
        }

        internal void PutSedge(Change plug,bool live=false)
        {
            if(sedges.TryGetValue(plug.Donor,out var old))
            {
                if(live && plug.revision<old.revision) return;
                if(live && old.Sealed && old.revision==plug.revision && old.caseId==plug.caseId)
                {
                    UpdateMeter(old,plug);
                    return;
                }
                if(live && plug.carrier==Gardener && plug.injured && !old.injured)
                    game.CrewNotice(plug.Name+" wilted.   Set it in damp soil");
                if(old.carrier==Change.Parked) RemoveCase(old.caseId);
                if(old.carrier==Change.Parked || old.carrier==plug.carrier && old.Bed==plug.Bed) live=false;
                if(old.carrier>=0) hands.Remove(old.carrier);
                Beds(old.Bed).Remove(old.Bed);
                DisturbSedge(old.Bed);
            }
            else if(!plug.Placed) DisturbSedge(plug.Donor);
            if(plug.carrier==Change.Parked)
            {
                parked.Add(plug.caseId,plug);
                live=false;
            }
            sedges[plug.Donor]=plug;
            Beds(plug.Bed)[plug.Bed]=plug.Donor;
            if(plug.carrier>=0) hands[plug.carrier]=plug.Donor;
            DisturbSedge(plug.Bed);

            // A lifted transplant keeps its last bed. Its original donor may be far away.
            if(!live || world!=0 || !game.sounds || !game.Outside) return;
            SedgePoint(plug.Bed,out double e,out double n);
            float x=(float)(e-east),z=(float)(n-north);
            var eye=game.Rotation*game.eyes.transform.position;
            if((x-eye.x)*(x-eye.x)+(z-eye.z)*(z-eye.z)>=12*12 || !CachedFloor(e,n,out float y,out _)) return;
            game.sounds.Sedge(Quaternion.Inverse(game.Rotation)*new Vector3(x,y-height,z),plug.carrier);
        }

        int ShootAt(Site site,out Patch patch)
        {
            var (x,z,a)=site;
            patch=layers[a>=Change.ShrubTag?1:3].At(x,z);
            if(a>=Change.ShrubTag) a-=Change.ShrubTag;
            if(world!=0 || patch.x!=x || patch.z!=z) { patch=null; return -1; }
            for(int i=0;i<patch.count;i++) if(patch.plants[i].site==a) return i;
            return -1;
        }

        // Oil is no ground. What an older flight planted there stays as it is.
        bool OnOil(Site site)
        {
            SedgePoint(site,out double e,out double n);
            return game.Drill.Barren(0,e,n);
        }

        static bool Carrying(FloraHistory history,int peer)
        {
            foreach(var plug in history.sedges.Values)
                if(plug.carrier==peer) return true;
            return false;
        }

        static bool ServerOil(Site site)
        {
            SedgePoint(site,out double e,out double n);
            return ServerOil(e,n);
        }

        static bool ServerOil(double e,double n)
        {
            var bed=Strata.Regional(0)?Pools.Vent(e,n):Drilling.Starter(LandingSite.Host);
            if(!bed.Seep) return false;
            var q=new Vector2((float)(e-bed.East)-4,(float)-ImpactField.Wrap(bed.North-n)-4);
            return q.sqrMagnitude<36 && Drilling.Film(q)<Drilling.Apron;
        }

        static bool ServerSoil(Site site,double now,bool feeding)
        {
            SedgePoint(site,out double e,out double n);
            if(!TryLand(0,e,n,out float deck,out var normal) || normal.y<.82f) return false;
            float y=deck+LandingGear.Feet[0].y;
            var habitat=Habitat.Sample(e,n,y,normal);
            double radius=RadiusOf(0);
            float warmth=feeding?WorldClimate.Celsius(0,e/radius,n/radius,y,y,now):float.PositiveInfinity;
            return habitat.Soil>=.25f && habitat.Suitable(3) && SedgeClimate(1,habitat.Moisture,y,warmth);
        }

        // The listener has no streamed patches. Sample just the requested
        // lattice slot using Grow's selection and random draw order.
        internal static bool WildGrass(ref Change move)
        {
            int x=move.x,z=move.z;
            uint family=RootOffset(0,3,x,z,move.site,GrassRows,GrassSide/(float)GrassRows,out uint state,out float u,out float v);
            double e=x*(double)GrassSide+u,n=z*(double)GrassSide+v;
            if(Scoured(e,n) || !TryLand(0,e,n,out float deck,out var normal) || normal.y<=.73f) return false;
            float y=deck+LandingGear.Feet[0].y;
            if(y<-.03f || y<3 && Strata.Sand(0,e,n,y)>.35f+.9f*Hash01(state)) return false;
            var habitat=Habitat.Sample(e,n,y,normal);
            uint selection=state^0x9e3779b9u;
            if(!WildSite(0,3,habitat) || Draw(ref selection)>habitat.Abundance(3)) return false;
            var lodes=new List<Lode>();
            Strata.Near(0,(x+.5)*GrassSide,(z+.5)*GrassSide,GrassSide*.75f,lodes);
            float poison=Strata.Outcrop(e,n,y,lodes,clearRim:true);
            if(poison>.12f+.8f*Hash01(state)) return false;
            var point=PointOn(0,e/RadiusOf(0),n/RadiusOf(0));
            move.size=(.62f+.72f*Draw(ref state))*(.76f+.38f*habitat.Soil);
            move.size*=habitat.Stature(3)*(1-.55f*poison);
            if(!GrassPocket(0,point,habitat,family,state,Highland(0),MeadowPair.Arrived,ref move.size,out move.bloom)) return false;
            Draw(ref state); // yaw
            uint h=FloraLineage.FromSeed(0,move.seed,3,habitat.Variety).VarietySeed;
            move.line=Population(3*FloraLineage.Varieties+habitat.Variety,point,Draw(ref state),
                new Vector3(h&1023,(h>>10)&1023,h>>20));
            move.renewal=0;
            move.shoots=0;
            return true;
        }

        const double BloomReach=.8;

        static bool NearbyBloom(Site bed,uint seed,double now,FloraHistory history)
        {
            if(!MeadowPair.Arrived) return false;
            SedgePoint(bed,out double e,out double n);
            foreach(var flower in history.sedges.Values)
            {
                if(!flower.bloom || !flower.Rooted(now)) continue;
                SedgePoint(flower.Bed,out double x,out double z);
                if((x-e)*(x-e)+(z-n)*(z-n)<=BloomReach*BloomReach) return true;
            }

            // RootOffset keeps each root inside its cell. Clip the search to
            // overlapping cells before sampling terrain, even across a patch seam.
            const double cells=GrassRows/(double)GrassSide;
            for(int x=(int)Math.Floor((e-BloomReach)/GrassSide);x<=Math.Floor((e+BloomReach)/GrassSide);x++)
            for(int z=(int)Math.Floor((n-BloomReach)/GrassSide);z<=Math.Floor((n+BloomReach)/GrassSide);z++)
            {
                double u=e-x*(double)GrassSide,v=n-z*(double)GrassSide;
                int left=Math.Max(0,(int)Math.Floor((u-BloomReach)*cells));
                int bottom=Math.Max(0,(int)Math.Floor((v-BloomReach)*cells));
                int right=Math.Min(GrassRows-1,(int)Math.Floor((u+BloomReach)*cells));
                int top=Math.Min(GrassRows-1,(int)Math.Floor((v+BloomReach)*cells));
                for(int row=bottom;row<=top;row++)
                for(int col=left;col<=right;col++)
                {
                    var wild=new Change { seed=seed,x=x,z=z,site=row*GrassRows+col };
                    uint family=SedgePoint(wild.Donor,out double east,out double north);
                    double dx=east-e,dz=north-n;
                    if(dx*dx+dz*dz>BloomReach*BloomReach || !Knotbloom.Family(family) ||
                        history.sedges.ContainsKey(wild.Donor)) continue;
                    if(WildGrass(ref wild) && wild.bloom) return true;
                }
            }
            return false;
        }

        internal static bool ServerBite(in Change bite,FloraHistory history,out Change plug)
        {
            plug=default;
            if(bite.planet!=0 || bite.kind!=3) return false;
            foreach(var plant in history.sedges.Values)
            {
                if(plant.Bed!=bite.Donor || plant.seed!=bite.seed) continue;
                plug=plant;
                break;
            }
            if(plug.kind!=Change.Sedge || !Bite(ref plug,bite.clipped,bite.renewal,bite.time,null,history)) return false;
            history.sedges[plug.Donor]=plug;
            return true;
        }

        internal static bool TendGarden(in Change move,int planet,uint terrain,double now,FloraHistory history,bool spread,out Change plug)
        {
            plug=default;
            if(planet!=0 || World!=planet || move.planet!=planet || move.seed!=terrain || terrain!=Seed(planet) ||
                move.Shrub || !history.sedges.TryGetValue(move.Donor,out plug) || plug.seed!=terrain ||
                plug.Bed!=move.Bed || plug.bloom!=move.bloom || plug.revision!=move.revision || !plug.Rooted(now)) return false;
            if(spread)
            {
                if(plug.bloom || plug.composted || plug.Blades(now)>=.9f || ServerOil(plug.Bed) || !ServerSoil(plug.Bed,now,true)) return false;
                Compost(ref plug,now);
            }
            else if(plug.Blades(now)<.9f) return false;
            else if(plug.bloom)
            {
                if(!MeadowPair.Arrived || plug.CutsThisSeason(now)>=2 ||
                    Knotbloom.Leaves(FlowerDay(plug.bedX,plug.bedZ,now).Low)<=0) return false;
                CutFlower(ref plug,now);
            }
            else if(!Bite(ref plug,Stubble,plug.renewal>0?plug.renewal:.5f,now,null,history)) return false;
            history.sedges[plug.Donor]=plug;
            return true;
        }

        // The host serialises lift, set and press. A distant pilot can be
        // outside its streamed turf, but never override an existing move.
        internal bool AcceptSedge(ref Change move,int peer) =>
            AcceptSedge(ref move,peer,0,Seed(0),game.EcologyTime,history,this);

        internal static bool AcceptSedge(ref Change move,int peer,int planet,uint terrain,double now,FloraHistory history,
            FloraField field=null,CrewSleep sleep=null)
        {
            // Habitat uses the active terrain profile. The listener stays on Vesper.
            if(planet!=0 || !field && World!=planet || terrain!=Seed(planet) ||
                move.kind!=Change.Sedge || move.planet!=planet || move.seed!=terrain) return false;
            var sedges=history.sedges;
            if(move.removed || !move.Valid() || move.Shrub && (!field || !KeepnutPair.Arrived) ||
                move.carrier==peer && HoldingRunner(history,peer,out _)) return false;

            bool known=sedges.TryGetValue(move.Donor,out var old);
            if(move.Placed && !known) return false;
            if(known && (old.caseId!=move.caseId || move.carrier!=-2 && old.revision!=move.revision)) return false;
            bool CanCarry() => field ? !field.hands.ContainsKey(peer) && !field.CaseBusy(peer) :
                sleep?.CaseBusy(peer)!=true && !Carrying(history,peer);
            bool Occupied(Site bed,Site donor)
            {
                if(field) return field.Beds(bed).TryGetValue(bed,out var other) && other!=donor;
                foreach(var plant in sedges.Values)
                    if(plant.Bed==bed && plant.Donor!=donor) return true;
                return false;
            }
            if(known && move.carrier==peer && old.carrier==peer)
            {
                // A hand action travels with the pilot, even far from the donor.
                if(old.Bed!=move.Bed) return false;
                if(move.loose!=old.loose)
                {
                    if(old.Sealed && old.reserveWh<=0) return false;
                    old.loose=move.loose;
                    old.reserveWh=old.loose?0:KeeperCase.CapacityWh;
                }
                else if(old.loose && !old.injured && move.injured)
                {
                    old.injured=true;
                    if(old.Shrub) old.size*=.6f;
                    else old.clipped=Mathf.Max(Stubble,old.clipped*.4f);
                }
                else return false;
                move=old;
            }
            else if(move.carrier==Change.Parked)
            {
                if(!known || !old.Sealed || old.carrier!=peer || move.spot.deck==KeeperCase.Spot.Bed) return false;
                foreach(var other in sedges.Values)
                    if(other.carrier==Change.Parked && OverlapsCase(move.spot,other.spot)) return false;
                old.spot=move.spot;
                old.carrier=Change.Parked;
                move=old;
            }
            else if(known && old.carrier==Change.Parked)
            {
                if(move.carrier!=peer || !CanCarry()) return false;
                move=old;
                move.carrier=peer;
                move.spot=default;
            }
            else if(field ? field.OnOil(move.Bed) : ServerOil(move.Bed)) return false;
            else if(move.carrier>=0)
            {
                if(move.carrier!=peer || !CanCarry()) return false;
                if(known)
                {
                    if(old.Bed!=move.Bed || old.carrier!=-2) return false;
                    move=old;
                    if(old.Shrub)
                    {
                        move.bitten=old.ShrubClock(now);
                        if(!field.Liftable(old,move.bitten)) return false;
                    }
                    else move.clipped=old.Blades(now);
                    move.carrier=peer;
                }
                else
                {
                    if(move.Bed!=move.Donor || Occupied(move.Bed,move.Donor) || sedges.Count>=MaxSedges) return false;
                    move.deficit=0;
                    move.caseId=FreePlantCase(history);
                    move.revision=0;
                    move.spot=default;
                    Patch patch=null;
                    int index=field?field.ShootAt(move.Bed,out patch):-1;
                    if(!field && !WildGrass(ref move)) return false;
                    if(patch!=null)
                    {
                        if(index<0 || patch.plants[index].harm.Dead || patch.plants[index].buried) return false;
                        ref var plant=ref patch.plants[index];
                        if(move.Shrub!=(plant.shrub!=0)) return false;
                        move.bloom=plant.bloom;
                        move.size=plant.adultScale;
                        move.line=plant.line;
                        move.clipped=plant.remaining;
                    }
                    else if(move.bloom && (!MeadowPair.Arrived ||
                        !Knotbloom.Family(SedgePoint(move.Donor,out _,out _)))) return false;
                    move.cuts=0;
                    move.bitten=0;
                    if(move.Shrub && !field.WildLift(ref move)) return false;
                    for(int i=0;field && !move.Shrub && i<field.occupied;i++)
                    {
                        ref var p=ref field.plots[i];
                        if(p.Here(0,move.seed) && p.root.kind==3 && (p.root.x,p.root.z,p.root.site)==move.Bed)
                            move.clipped=Mathf.Min(move.clipped,p.remaining);
                    }
                }
                move.loose=true;
                move.injured=false;
                move.reserveWh=0;
            }
            else if(move.carrier==-1)
            {
                if(!known || old.carrier!=peer || old.Sealed && old.reserveWh<=0 ||
                    Occupied(move.Bed,move.Donor)) return false;
                // Recheck the snapped bed on streamed ground before releasing the plug.
                SedgePoint(move.Bed,out double e,out double n);
                if(!old.Shrub && World==0 && OverlapsLooseStone(e,n,.16f)) return false;
                if(field)
                {
                    if(field.ShootAt(move.Bed,out var bed)>=0 && move.Bed!=old.Bed) return false;
                    if(peer!=0 && bed!=null && field.BedReading(move.Bed,out bool suitable)!=null) move.suitable=suitable;
                }
                else
                {
                    var candidate=move;
                    (candidate.x,candidate.z,candidate.site)=move.Bed;
                    if(move.Bed!=old.Bed && !sedges.ContainsKey(move.Bed) && WildGrass(ref candidate)) return false;
                    // A guest can see shade and rocks outside the analytic terrain.
                    move.suitable &= ServerSoil(move.Bed,now,false);
                }
                (old.bedX,old.bedZ,old.bedSite)=move.Bed;
                old.suitable=move.suitable;
                old.carrier=-1;
                old.loose=false;
                old.reserveWh=0;
                move=old;
            }
            else
            {
                if(!known || old.carrier!=-1 || old.Bed!=move.Bed) return false;
                move=old;
                move.carrier=-2;
            }
            move.keeper=move.Sealed?peer:0;
            move.suppliedW=0;
            move.revision++;
            move.composted=false;
            if(!move.bloom && !move.Shrub) move.bitten=0;
            move.time=now;
            if(field) field.PutSedge(move,live:true);
            else sedges[move.Donor]=move;
            return true;
        }

        bool SedgeSite(Patch patch,int a,float u,float v,double e,double n,bool shrub=false)
        {
            var site=(patch.x,patch.z,shrub?a+Change.ShrubTag:a);
            if(!Beds(site).TryGetValue(site,out var key)) return sedges.ContainsKey(site);
            var plug=sedges[key];
            if(plug.OffGround || shrub && !KeepnutPair.Arrived || Homes.Overgrown(world,e,n,shrub?1:3) ||
                !CachedFloor(e,n,out float y,out var normal)) return true;
            // Keep the saved bed occupied while a stone or a rebuilding tile hides it.
            if(!shrub && OverlapsLooseStone(e,n,.16f)) return true;
            if(plug.bloom && !MeadowPair.Arrived) return true;
            patch.flowers|=plug.bloom;
            var plant=PlugPlant(plug,a,u,v,e,n,y,normal);
            approaching[plant.Model]=true;
            patch.plants[patch.count++]=plant;
            return true;
        }

        static Specimen PlugPlant(Change plug,int a,float u,float v,double e,double n,float y,Vector3 normal)
        {
            var habitat=Habitat.Sample(e,n,y,normal);
            return new Specimen {
                rotation=Quaternion.FromToRotation(Vector3.up,normal)*Quaternion.AngleAxis(plug.Placed?plug.z:0,Vector3.up),
                site=a,line=plug.line,bloom=plug.bloom,
                shrub=plug.Shrub?(byte)(PlugModel(plug)-FirstKeepnut+1):(byte)0,lineageSite=plug.Lineage,thaw=1,
                felt=double.NegativeInfinity,until=double.NegativeInfinity,
                adultScale=plug.size,remaining=plug.clipped,water=habitat.Moisture,
                humus=.48f*habitat.Soil+.18f*habitat.Grass+.11f*habitat.Cracks,
                ground=y,root=new Vector3(u,y,v),transplanted=true
            };
        }

        // Does a wild tuft stand in this place, whole and in nobody's mouth? Blades are
        // drawn for a few metres around the eye only, so one place is grown for the
        // question, by the same rules. The spare patch behind the layer holds it.
        Patch probe;
        internal bool WildTuft(Site site,out float size)
        {
            size=0;
            if(!Foraging || world!=0 || !forest) return false;
            var layer=layers[3];
            probe??=new Patch{layer=layer,first=layer.patches.Length*layer.rows*layer.rows};
            Grow(probe,site.Item1,site.Item2,3,layer,site.Item3);
            if(probe.count==0 || probe.plants[0].transplanted || probe.plants[0].bloom) return false;
            SedgePoint(site,out double e,out double n);
            if(Plot(e,n)>=0) return false;
            size=probe.plants[0].adultScale;
            return true;
        }

        bool CanBrowse(int kind,int x,int z,int site)
        {
            if(kind!=3 || world!=0 || sedges.Count==0) return true;
            var at=(x,z,site);
            return sedgeBeds.TryGetValue(at,out var key)?!sedges[key].bloom && sedges[key].Rooted(game.EcologyTime):!sedges.ContainsKey(at);
        }

        // One fifth of a ripe crop per unit. Ten unreturned crops pale the
        // blades completely. Time alone never spends the root reserve.
        internal const int PaleAt=50;
        internal bool KnotRoots(Site bed)
        {
            if(!MeadowPair.Arrived || world!=0) return false;
            SedgePoint(bed,out double e,out double n);
            const double reach=BloomReach;
            for(int x=(int)Math.Floor((e-reach)/GrassSide);x<=Math.Floor((e+reach)/GrassSide);x++)
            for(int z=(int)Math.Floor((n-reach)/GrassSide);z<=Math.Floor((n+reach)/GrassSide);z++)
            {
                var patch=layers[3].At(x,z);
                if(patch.x!=x || patch.z!=z || !patch.flowers) continue;
                foreach(ref readonly var p in patch.plants[..patch.count])
                {
                    if(!p.bloom || p.buried || p.harm.Dead || p.scale<=0) continue;
                    if(p.transplanted && (!sedgeBeds.TryGetValue((x,z,p.site),out var donor) || !sedges[donor].Rooted(game.EcologyTime))) continue;
                    double dx=x*(double)GrassSide+p.root.x-e,dz=z*(double)GrassSide+p.root.z-n;
                    if(dx*dx+dz*dz<=reach*reach) return true;
                }
            }
            return false;
        }

        bool BiteSedge(int x,int z,int site,float remaining,float renewal,double when)
        {
            var at=(x,z,site);
            if(!sedgeBeds.TryGetValue(at,out var key)) return !sedges.ContainsKey(at);
            var plug=sedges[key];
            if(!Bite(ref plug,remaining,renewal,when,this,history)) return false;
            sedges[key]=plug;
            return true;
        }

        static bool Bite(ref Change plug,float remaining,float renewal,double when,FloraField field,FloraHistory history)
        {
            if(plug.bloom || !plug.Rooted(when) || when<plug.bitten || when==plug.bitten && remaining>=plug.clipped) return false;
            // One dose lasts for one recovery. A grazer takes several pulls.
            if(plug.Blades(when)>=.9f)
            {
                plug.composted=false;
                if(remaining<.9f)
                {
                    bool flowers=field?field.KnotRoots(plug.Bed):NearbyBloom(plug.Bed,plug.seed,when,history);
                    plug.deficit=Math.Min(PaleAt,plug.deficit+(flowers?1:5));
                }
            }
            plug.shoots=0;
            plug.clipped=remaining;
            plug.renewal=renewal;
            plug.bitten=when;
            return true;
        }

        const float OpenSky=.55f,DampSoil=.45f;
        internal static bool SedgeClimate(float sky,float moisture,float elevation,float celsius) =>
            sky>=OpenSky && moisture>=DampSoil && elevation>0 && celsius>0;

        string BedReading(Site site,out bool suitable,bool feeding=false)
        {
            SedgePoint(site,out double e,out double n);
            suitable=false;
            if(!CachedFloor(e,n,out float y,out var normal)) return null;
            var habitat=Habitat.Sample(e,n,y,normal);
            Span<Specimen> point=stackalloc Specimen[1];
            point[0]=default;
            Span<float> sky=stackalloc float[1];
            CrownLight(e,n,0,point,sky);
            bool sun=sky[0]>=OpenSky,damp=habitat.Moisture>=DampSoil,level=normal.y>=.82f;
            bool shrub=site.Item3>=Change.ShrubTag;
            bool soil=y>0 && (shrub?habitat.Soil>.45f && habitat.Zone.Celsius>4 && (habitat.Suitable(1) || habitat.Suitable(3)):
                habitat.Soil>=.25f && habitat.Suitable(3)) && !OverlapsRock(e,n,.16f);
            float warmth=feeding?WorldClimate.Celsius(0,e/Radius,n/Radius,y,y,game.EcologyTime):float.PositiveInfinity;
            suitable=level && soil && SedgeClimate(sky[0],habitat.Moisture,y,warmth);
            if(suitable) return "will root here";
            string faults="";
            if(warmth<=0) faults+=", too cold";
            if(!sun) faults+=", too shady";
            if(!damp) faults+=", too dry";
            if(!level) faults+=", too steep";
            if(!soil) faults+=", poor soil";
            return "will wilt here: "+faults.Substring(2);
        }

        internal string Reading(Site site) => BedReading(site,out _);

        (string name,string state,bool rest) liftReading;
        string liftHint;

        internal bool AimSedge(double east,double north,out Change move,out string prompt)
        {
            prompt=null;
            move=default;
            if(world!=0 || !Foraging || CaseBusy(Gardener)) return false;
            bool setting=CarriedSedge(Gardener,out var held);
            if(setting && held.Sealed && held.reserveWh<=0) return false;
            if(game.Drill.Barren(0,east,north))
            {
                if(setting) prompt=held.Name+"     Nothing grows on oil";
                return false;
            }
            // A shrub at the reticle takes precedence over grass at its foot.
            if(KeepnutPair.Arrived && (!setting || held.Shrub))
                move=AimPlug(east,north,setting,held,true);
            if(move.kind!=Change.Sedge && !held.Shrub)
                move=AimPlug(east,north,setting,held,false);
            if(move.kind!=Change.Sedge)
            {
                if(held.Shrub) prompt="Keepnut     Look for open ground nearby";
                return false;
            }
            if(move.Shrub && move.carrier>=0 &&
                !(move.caseId==0?WildLift(ref move):Liftable(move,sedges[move.Donor].ShrubClock(game.EcologyTime))))
            {
                prompt="Keepnut too large to lift     Choose one up to knee height";
                return false;
            }
            if(setting)
            {
                string reading=BedReading(move.Bed,out move.suitable);
                if(reading==null) return false;
                prompt=(held.loose?"E   Set ":"E   Open case and set ")+move.Name+"     It "+reading;
            }
            else if(move.carrier==-2) prompt="E   Press soil around "+move.Name;
            else
            {
                string state=null;
                bool rest=false;
                if(sedges.TryGetValue(move.Donor,out var plug))
                {
                    state=plug.composted?"     Composted":!plug.suitable?"     Wilting":plug.Rooted(game.EcologyTime)?"     Rooted":"     Taking root";
                    rest=plug.bloom && plug.CutsThisSeason(game.EcologyTime)>=2;
                }
                if(liftReading!=(move.Name,state,rest))
                {
                    liftReading=(move.Name,state,rest);
                    liftHint=$"Hold E   Lift {move.Name} with soil   {Expedition.Digging:0.0}s"+state+
                        (rest?"     Leave for Wickwings until next season":"");
                }
                prompt=liftHint;
            }
            move.time=game.EcologyTime;
            return true;
        }

        Change AimPlug(double east,double north,bool setting,Change held,bool shrub)
        {
            Change move=default;
            int rows=shrub?ShrubRows:GrassRows;
            double reach=shrub?(setting?2.25:.55):(setting?.42:.29);
            double best=reach*reach;
            double spacing=(shrub?ShrubSide:GrassSide)/(double)rows;
            int col=(int)Math.Floor(east/spacing),row=(int)Math.Floor(north/spacing);
            for(int j=row-2;j<=row+2;j++)
            for(int i=col-2;i<=col+2;i++)
            {
                int x=(int)Math.Floor(i/(double)rows),z=(int)Math.Floor(j/(double)rows);
                int a=i-x*rows+(j-z*rows)*rows+(shrub?Change.ShrubTag:0);
                var site=(x,z,a);
                SedgePoint(site,out double e,out double n);
                double d=(east-e)*(east-e)+(north-n)*(north-n);
                if(d>=best) continue;
                int index=ShootAt(site,out var patch);
                if(patch==null || game.Drill.Barren(0,e,n)) continue;
                if(setting)
                {
                    if(index>=0 || Beds(site).TryGetValue(site,out var key) && key!=held.Donor) continue;
                    if(!shrub && OverlapsLooseStone(e,n,.16f)) continue;
                    move=held;
                    (move.bedX,move.bedZ,move.bedSite)=site;
                    move.carrier=-1;
                }
                else
                {
                    if(index<0) continue;
                    ref var plant=ref patch.plants[index];
                    if(plant.harm.Dead || plant.buried || shrub!=(plant.shrub!=0)) continue;
                    if(Beds(site).TryGetValue(site,out var key))
                    {
                        move=sedges[key];
                        move.composted=false;
                        if(move.OffGround) continue;
                        move.carrier=move.carrier==-1?-2:Gardener;
                    }
                    else
                    {
                        if(sedges.Count>=MaxSedges || sedges.ContainsKey(site)) continue;
                        move=new Change {kind=Change.Sedge,seed=seed,x=x,z=z,site=a,bedX=x,bedZ=z,bedSite=a,
                            line=plant.line,bloom=plant.bloom,size=plant.adultScale,clipped=plant.remaining,carrier=Gardener,suitable=true};
                    }
                }
                best=d;
            }
            return move;
        }

        // One lattice cell per root. At 10 dry tonnes/ha/year and 24x farm
        // growth, even uninterrupted light earns only 8.7 g per cell per day.
        // The first ripe cut (.90 down to stubble) pays one 5 g bin unit.
        internal const int Bundle=1;
        const double CellArea=GrassSide*(double)GrassSide/(GrassRows*GrassRows);
        const double GramsPerDay=1000*24.0/365*CellArea;
        internal static float SedgeStock(float left,double light) =>
            Mathf.Min(1,left+(float)(light/86400*GramsPerDay/(5*Bundle)*(.9f-Stubble)));

        internal bool CanCut(in Change move)
        {
            if(move.Shrub || move.carrier<0 || !sedges.TryGetValue(move.Donor,out var plug) || plug.Bed!=move.Bed ||
                plug.bloom!=move.bloom || plug.seed!=seed || world!=0) return false;
            if(!plug.bloom) return Ripe(move.Bed,move.Donor,out _);
            double now=game.EcologyTime;
            if(!MeadowPair.Arrived || !plug.Rooted(now) || plug.CutsThisSeason(now)>=2 || plug.Blades(now)<.9f) return false;
            int index=ShootAt(plug.Bed,out var patch);
            // The guest can tend a bed beyond the host's streamed grass.
            if(patch==null) return Knotbloom.Leaves(FlowerDay(plug.bedX,plug.bedZ,now).Low)>0;
            if(index<0) return false;
            ref var flower=ref patch.plants[index];
            return flower.bloom && !flower.harm.Dead && !flower.buried && flower.warmth>0;
        }

        internal bool CanSpread(in Change move,out Change plug)
        {
            double now=game.EcologyTime;
            if(!sedges.TryGetValue(move.Donor,out plug) || move.Shrub || world!=0 || move.seed!=seed || plug.seed!=seed ||
                move.carrier<0 || plug.Bed!=move.Bed || plug.bloom || plug.composted || !plug.Rooted(now) ||
                plug.Blades(now)>=.9f || OnOil(plug.Bed)) return false;
            int index=ShootAt(plug.Bed,out var patch);
            if(index<0) return false;
            ref var plant=ref patch.plants[index];
            return !plant.harm.Dead && !plant.buried && BedReading(plug.Bed,out bool suitable,true)!=null && suitable;
        }

        internal bool Spread(in Change move,bool local,out Change plug)
        {
            if(!CanSpread(move,out plug) || local && !game.Pack.Store.Take(Inventory.Tool.Compost)) return false;
            double now=game.EcologyTime;
            Compost(ref plug,now);
            sedges[plug.Donor]=plug;
            if(local) game.CrewNotice("Spread 6 g of compost around Ribbon Sedge");
            return true;
        }

        static void Compost(ref Change plug,double now)
        {
            float crown=plug.Blades(now,visible:true);
            plug.clipped=plug.Blades(now);
            plug.shoots=(byte)Mathf.CeilToInt(63*Mathf.InverseLerp(plug.clipped,1,crown));
            plug.bitten=now;
            plug.composted=true;
            plug.deficit=Math.Max(0,plug.deficit-1);
        }

        static void CutFlower(ref Change plug,double now)
        {
            plug.cuts=(byte)(plug.CutsThisSeason(now)+1);
            plug.bitten=now;
            plug.clipped=1f/3;
        }

        internal bool Cut(in Change move,out Change cut)
        {
            cut=default;
            if(!CanCut(move)) return false;
            var plug=sedges[move.Donor];
            if(plug.bloom)
            {
                // Replicate the whole sod so a guest gets the seasonal count
                // even if the bed leaves view before the cut arrives.
                CutFlower(ref plug,game.EcologyTime);
                PutSedge(plug);
                cut=plug;
                return true;
            }
            cut=new Change {kind=3,seed=plug.seed,x=plug.bedX,z=plug.bedZ,site=plug.bedSite,
                clipped=Stubble,renewal=plug.renewal>0?plug.renewal:.5f,time=game.EcologyTime};
            return ApplyBrowse(cut,cut.time);
        }

        internal void MoveSedge(Change move)
        {
            if(game.Crew?.Get<CrewPlants>() is { } crew) crew.MoveSedge(move);
            else AcceptSedge(ref move,0);
        }

        internal bool InHand(out Change plug) => CarriedSedge(Gardener,out plug);
    }

    public sealed partial class Expedition
    {
        internal const float Digging=.6f;
        Change sedgeMove;
        RaycastHit sedgeHit;
        ReedAction reedAction;
        bool liftReed;

        // A plant with only a lift keeps its uninterrupted digging hold.
        // When tending is possible, lifting needs a deliberate wheel selection.
        enum PlantTask { None, Cut, Hay, Spread, Stalks, Set, UnsealAndSet, Park }
        PlantTask plantTask;
        internal bool PlantChoices => !Build.Active && Inventory.OnFoot(this) &&
            (focus==Use.Keeper && plantTask==PlantTask.Park || focus==Use.Sedge && plantTask!=PlantTask.None &&
                (plantTask!=PlantTask.Stalks || liftReed));

        internal Inventory.Tool PlantYield => plantTask switch
        {
            PlantTask.Cut or PlantTask.Stalks=>Inventory.Tool.Cuttings,
            PlantTask.Hay=>Inventory.Tool.Hay,
            PlantTask.Spread=>Inventory.Tool.Compost,
            _=>Inventory.Tool.None
        };

        internal string PlantVerb => plantTask switch
        {
            PlantTask.Cut=>"Cut dry sedge",
            PlantTask.Hay=>"Cut rich hay",
            PlantTask.Spread=>"Spread 6 g compost",
            PlantTask.Stalks=>"Cut dry stalks",
            PlantTask.Set=>"Set plant",
            PlantTask.UnsealAndSet=>"Open and set",
            _=>"Set down case"
        };
        internal string PlantOther => plantTask switch
        {
            PlantTask.Set=>"Seal in case",
            PlantTask.UnsealAndSet or PlantTask.Park=>"Take out",
            PlantTask.Stalks=>"Lift runner",
            _=>"Lift with soil"
        };

        (PlantTask task, Site donor, Site bed, int id, int revision, ReedAction reed) heldPlant;
        bool choosingPlant;

        bool PlantUse(Hands keys,bool click)
        {
            bool pending=keys.ActionPending || keys.ActionReleased;
            if(pending ? !choosingPlant : !PlantChoices)
            {
                choosingPlant=false;
                return ActionUse(keys,click);
            }
            var move=plantTask==PlantTask.Park?caseMove:sedgeMove;
            var target=(plantTask,move.Donor,move.Bed,move.caseId,move.revision,
                plantTask==PlantTask.Stalks?reedAction:ReedAction.None);
            if(!pending)
            {
                if(!keys.Down(Act.Use) || !keys.Held(Act.Use)) return click;
                heldPlant=target;
                choosingPlant=true;
                keys.BeginAction();
                return false;
            }
            if(!PlantChoices || heldPlant!=target)
            {
                keys.CancelAction();
                return false;
            }
            if(!keys.ActionReleased) return false;
            choosingPlant=false;
            if(keys.ActionChoice==1)
            {
                if(plantTask is PlantTask.Set or PlantTask.UnsealAndSet or PlantTask.Park)
                    TogglePlantCase(weather.GetComponent<FloraField>());
                else
                {
                    Tools.Touch.Begin(sedgeHit);
                    LiftPlant();
                }
            }
            return keys.ActionChoice==0;
        }

        bool AimSedge(RaycastHit hit)
        {
            if(!Outside || World!=0 || Pack.Held!=Inventory.Tool.None || Pack.Open || Home?.Carried!=null ||
                !GroundBed.Terrain(hit.collider)) return false;
            var point=Rotation*hit.point;
            var field=weather.GetComponent<FloraField>();
            double e=Latitude*Radius+point.x,n=SurfaceAngle*Radius+point.z;
            if(field.AimReed(e,n,
                out sedgeMove,out reedAction,out liftReed,out var reedHint))
            {
                sedgeHit=hit;
                if(FloraField.Harvest(reedAction)) plantTask=PlantTask.Stalks;
                Prompt=reedHint;
                return true;
            }
            if(field.AimNuts(e,n,out sedgeMove,out string nuts))
            {
                sedgeHit=hit;
                Prompt=nuts;
                return true;
            }
            if(!field.AimSedge(e,n,
                out sedgeMove,out string hint))
            {
                if(hint!=null) Prompt=hint;
                return false;
            }
            sedgeHit=hit;
            Prompt=hint;
            if(field.CanCut(sedgeMove))
            {
                plantTask=sedgeMove.bloom?PlantTask.Hay:PlantTask.Cut;
                Prompt="E   "+PlantVerb+(sedgeMove.bloom?", leave a third":"")+"     Rooted";
            }
            else if(Pack.Store.Holds(Inventory.Tool.Compost)>0 && field.CanSpread(sedgeMove,out _))
            {
                plantTask=PlantTask.Spread;
                Prompt="E   Spread 6 g of compost";
            }
            else if(sedgeMove.carrier==-1)
                plantTask=sedgeMove.loose?PlantTask.Set:PlantTask.UnsealAndSet;
            if(sedgeMove.carrier!=-2) field.MarkBed(sedgeMove.Bed,
                sedgeMove.carrier>=0?FloraField.BedMark.Lift:sedgeMove.suitable?FloraField.BedMark.Roots:FloraField.BedMark.Wilts);
            return true;
        }

        internal bool PlantInGlove => Pack.Held==Inventory.Tool.None && !Pack.Open &&
            weather && weather.TryGetComponent<FloraField>(out var field) && field.InHand(out _);

        void PlantCaseInput(Hands keys)
        {
            if(Seat!=Station.Walking || Exterior || ChangingSeat || Stowing || !PlantInGlove) return;
            var field=weather.GetComponent<FloraField>();
            if(!field.InHand(out var held)) return;
            if(focus==Use.Keeper && held.reserveWh>0 && !held.loose) plantTask=PlantTask.Park;
            if(Prompt.Length==0) Prompt=held.Name+(held.loose?" with soil":" in cold sleep");
            if(!held.loose && focus!=Use.Keeper) Prompt+="     "+KeeperCase.Status(held);
            if(!held.loose && held.reserveWh<=0) return;
            if(focus==Use.None && Target==null)
                Prompt+=held.loose?"     N   Seal in cold sleep case":"     N   Take out";
            if(keys.Down(Act.PlantCase) && !keys.Down(Act.Use) && !keys.Down(Act.Click) &&
                !keys.ActionPending && !keys.ActionReleased) TogglePlantCase(field);
        }

        void TogglePlantCase(FloraField field)
        {
            if(!field.InHand(out var held) || !held.loose && held.reserveWh<=0) return;
            held.loose=!held.loose;
            held.time=EcologyTime;
            field.MoveSedge(held);
        }

        int exposedPlant;
        float exposureSeconds;

        // Only the carrier samples the air at their glove. No elapsed world
        // time on load, warp or reconnect counts towards the warning.
        void ExposePlant(FloraField field,float dt)
        {
            if(!Keeping || !field.InHand(out var held) || !held.loose || held.injured)
            {
                exposedPlant=0;
                return;
            }
            var home=HomeRoom;
            bool vacuum=Outside ? home!=null ? home.Pressure<6 : InOrbit || AmbientPressure<6 :
                Atmosphere.Pressure(AirRoom)<6;
            bool frost=Outside ? (home?.Celsius??Elements.Open)<=0 : Atmosphere.Celsius(AirRoom)<=0;
            if(!vacuum && !frost) { exposedPlant=0; return; }
            if(exposedPlant!=held.caseId)
            {
                exposedPlant=held.caseId;
                exposureSeconds=0;
                Notify((vacuum?"Vacuum":"Frost")+" will wilt "+held.Name+".   Seal it or get inside",6);
            }
            exposureSeconds+=Mathf.Min(dt,.25f);
            if(exposureSeconds<15) return;
            exposureSeconds=14; // Retry only until the host confirms the injury.
            held.injured=true;
            held.time=EcologyTime;
            field.MoveSedge(held);
        }

        // How far the held key has loosened the roots, 0 when nobody digs.
        internal float Uprooting { get; private set; }
        float lastDig;
        (Site donor,Site bed,int revision) uprooted;
        bool liftingReed;
        float wiltTold=float.NegativeInfinity;

        void CutSedge()
        {
            var field=weather.GetComponent<FloraField>();
            var move=sedgeMove;
            if(move.kind==Change.Nuts) return;
            if(move.kind==Change.Reed)
            {
                var action=reedAction;
                if(!FloraField.Harvest(action)) return;
                Tools.Touch.Begin(sedgeHit);
                Tools.Touch.Then(()=>
                {
                    if(Pack.Store.Fits(Inventory.Tool.Cuttings)<FloraField.Bundle) { Notify("Pack full"); return; }
                    field.TendReed(move,action);
                });
                return;
            }
            bool spread=plantTask==PlantTask.Spread;
            if(spread && (Pack.Store.Holds(Inventory.Tool.Compost)==0 || !field.CanSpread(move,out _))) return;
            Tools.Touch.Begin(sedgeHit);
            Tools.Touch.Then(()=>
            {
                if(!spread && Pack.Store.Fits(move.Harvest)<FloraField.Bundle) { Notify("Pack full"); return; }
                if(Crew?.Get<CrewPlants>() is {} net) net.TendSedge(move,spread);
                else if(spread) field.Spread(move,true,out _);
                else if(field.Cut(move,out _)) Pack.Store.Put(move.Harvest,FloraField.Bundle,-1,Inventory.BeltSize);
            });
        }

        void HandleSedge()
        {
            if(plantTask is PlantTask.Cut or PlantTask.Hay or PlantTask.Spread or PlantTask.Stalks)
            {
                CutSedge();
                return;
            }
            var move=sedgeMove;
            if(move.kind==Change.Nuts)
            {
                Tools.Touch.Begin(sedgeHit);
                Tools.Touch.Then(()=>
                {
                    if(Pack.Store.Fits(Inventory.Tool.Keepnut)<Keepnut.Half(move.seed,(int)move.time))
                    { Notify("Pack full"); return; }
                    var field=weather.GetComponent<FloraField>();
                    if(Crew?.Get<CrewPlants>() is {} net) net.Pick(move);
                    else if(field.Pick(move,out int count)) field.BagNuts(count);
                });
                return;
            }
            if(move.kind==Change.Reed && !liftReed)
            {
                if(reedAction!=ReedAction.Set) return;
                Tools.Touch.Begin(sedgeHit);
                Tools.Touch.Then(()=>weather.GetComponent<FloraField>().TendReed(move,ReedAction.Set));
                return;
            }
            if(move.carrier>=0 || liftReed)
            {
                // Lifting takes a hold that began on this tuft.
                uprooted=(move.Donor,move.Bed,move.revision);
                liftingReed=move.kind==Change.Reed;
                Uprooting=.001f;
                Tools.Touch.Begin(sedgeHit);
                return;
            }
            if(move.carrier==-1 && !move.suitable && Time.time>wiltTold+25)
            {
                wiltTold=Time.time;
                Notify(move.Name+" "+weather.GetComponent<FloraField>().Reading(move.Bed)+".   E again to set it anyway",6);
                return;
            }
            // Quick presses must not run past the warning before it is read.
            if(move.carrier==-1 && !move.suitable && Time.time<wiltTold+1) return;
            if(move.carrier==-1) wiltTold=float.NegativeInfinity;
            Tools.Touch.Begin(sedgeHit);
            Tools.Touch.Then(()=>weather.GetComponent<FloraField>().MoveSedge(move));
        }

        // Consume a renewed press here so HandleSedge cannot start a second lift.
        bool Uproot(bool held,float dt)
        {
            if(Uprooting<=0) return false;
            if(focus!=Use.Sedge || PlantChoices || sedgeMove.kind!=(liftingReed?Change.Reed:Change.Sedge) ||
                (liftingReed?!liftReed:sedgeMove.carrier<0) || uprooted!=(sedgeMove.Donor,sedgeMove.Bed,sedgeMove.revision))
            {
                Uprooting=0;
                return false;
            }
            if(!held)
            {
                if(!Heliopause.Hands.CanResume(Uprooting*Digging,lastDig)) Uprooting=0;
                return false;
            }
            lastDig=Time.time;
            Uprooting+=dt/Digging;
            if(Uprooting>=1)
            {
                Uprooting=0;
                LiftPlant();
            }
            return true;
        }

        void LiftPlant()
        {
            var field=weather.GetComponent<FloraField>();
            if(sedgeMove.kind==Change.Reed) field.TendReed(sedgeMove,ReedAction.Lift);
            else field.MoveSedge(sedgeMove);
        }
    }
}
