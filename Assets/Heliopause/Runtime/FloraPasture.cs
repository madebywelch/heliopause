using System;
using System.Collections.Generic;
using UnityEngine;
using static Heliopause.OceanWorld;
using Change=Heliopause.CrewPlants.Change;
using Site=System.ValueTuple<int,int,int>;

namespace Heliopause
{
    public sealed partial class FloraField
    {
        internal const int MaxSedges=1024, RootSeconds=30;
        internal readonly Dictionary<Site,Change> sedges=new();
        internal readonly Dictionary<Site,Site> sedgeBeds=new();
        readonly Dictionary<int,Site> hands=new();
        int Gardener => game.Crew?.Active==true?game.Crew.LocalPeer:0;

        internal static uint SedgePoint(Site site,out double e,out double n)
        {
            var (x,z,a)=site;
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
            if(world==0 && layers[3].At(x,z) is Patch patch && patch.x==x && patch.z==z) patch.refill=true;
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
                DisturbSedge(plant.Donor);
                DisturbSedge(plant.Bed);
            }
            sedges.Clear();
            hands.Clear();
            sedgeBeds.Clear();
        }

        internal void PutSedge(Change plug,bool live=false)
        {
            if(sedges.TryGetValue(plug.Donor,out var old))
            {
                if(old.carrier==plug.carrier && old.Bed==plug.Bed) live=false;
                if(old.carrier>=0) hands.Remove(old.carrier);
                sedgeBeds.Remove(old.Bed);
                DisturbSedge(old.Bed);
            }
            else DisturbSedge(plug.Donor);
            sedges[plug.Donor]=plug;
            sedgeBeds[plug.Bed]=plug.Donor;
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
            patch=layers[3].At(x,z);
            if(world!=0 || patch.x!=x || patch.z!=z) { patch=null; return -1; }
            for(int i=0;i<patch.count;i++) if(patch.plants[i].site==a) return i;
            return -1;
        }

        // The host serialises lift, set and press. A distant pilot can be
        // outside its streamed turf, but never override an existing move.
        internal bool AcceptSedge(ref Change move,int peer)
        {
            if(!move.Valid() || move.seed!=Seed(0)) return false;
            double now=game.EcologyTime;
            bool known=sedges.TryGetValue(move.Donor,out var old);
            if(move.carrier>=0)
            {
                if(peer!=move.carrier || hands.ContainsKey(peer)) return false;
                if(known)
                {
                    if(old.Bed!=move.Bed || old.carrier!=-2) return false;
                    move=old;
                    move.clipped=old.Blades(now);
                    move.carrier=peer;
                }
                else
                {
                    if(move.Bed!=move.Donor || sedgeBeds.ContainsKey(move.Bed) || sedges.Count>=MaxSedges) return false;
                    int index=ShootAt(move.Bed,out var patch);
                    if(patch!=null)
                    {
                        if(index<0) return false;
                        ref var plant=ref patch.plants[index];
                        move.size=plant.adultScale;
                        move.line=plant.line;
                        move.clipped=plant.remaining;
                    }
                    for(int i=0;i<occupied;i++)
                    {
                        ref var p=ref plots[i];
                        if(p.Here(0,move.seed) && p.root.kind==3 && (p.root.x,p.root.z,p.root.site)==move.Bed)
                            move.clipped=Mathf.Min(move.clipped,p.remaining);
                    }
                }
            }
            else if(move.carrier==-1)
            {
                if(!known || old.carrier!=peer || sedgeBeds.TryGetValue(move.Bed,out var other) && other!=move.Donor ||
                    ShootAt(move.Bed,out var bed)>=0 && move.Bed!=old.Bed) return false;
                if(peer!=0 && bed!=null && BedReading(move.Bed,out bool suitable)!=null) move.suitable=suitable;
                (old.bedX,old.bedZ,old.bedSite)=move.Bed;
                old.suitable=move.suitable;
                old.carrier=-1;
                move=old;
            }
            else
            {
                if(!known || old.carrier!=-1 || old.Bed!=move.Bed) return false;
                move=old;
                move.carrier=-2;
            }
            move.bitten=0;
            move.time=now;
            PutSedge(move,live:true);
            return true;
        }

        bool SedgeSite(Patch patch,int a,float u,float v,double e,double n)
        {
            var site=(patch.x,patch.z,a);
            if(!sedgeBeds.TryGetValue(site,out var key)) return sedges.ContainsKey(site);
            var plug=sedges[key];
            if(plug.carrier>=0 || !CachedFloor(e,n,out float y,out var normal)) return true;
            var habitat=Habitat.Sample(e,n,y,normal);
            approaching[plug.line]=true;
            patch.plants[patch.count++]=new Specimen {
                rotation=Quaternion.FromToRotation(Vector3.up,normal),site=a,line=plug.line,lineageSite=SedgePoint(key,out _,out _),thaw=1,
                felt=double.NegativeInfinity,until=double.NegativeInfinity,
                adultScale=plug.size,remaining=plug.clipped,water=habitat.Moisture,
                humus=.48f*habitat.Soil+.18f*habitat.Grass+.11f*habitat.Cracks,
                ground=y,root=new Vector3(u,y,v),transplanted=true
            };
            return true;
        }

        bool CanBrowse(int kind,int x,int z,int site)
        {
            if(kind!=3 || world!=0 || sedges.Count==0) return true;
            var at=(x,z,site);
            return sedgeBeds.TryGetValue(at,out var key)?sedges[key].Rooted(game.EcologyTime):!sedges.ContainsKey(at);
        }

        bool BiteSedge(int x,int z,int site,float remaining,float renewal,double when)
        {
            var at=(x,z,site);
            if(!sedgeBeds.TryGetValue(at,out var key)) return !sedges.ContainsKey(at);
            var plug=sedges[key];
            if(!plug.Rooted(when) || when<plug.bitten || when==plug.bitten && remaining>=plug.clipped) return false;
            plug.clipped=remaining;
            plug.renewal=renewal;
            plug.bitten=when;
            sedges[key]=plug;
            return true;
        }

        string BedReading(Site site,out bool suitable)
        {
            SedgePoint(site,out double e,out double n);
            suitable=false;
            if(!CachedFloor(e,n,out float y,out var normal)) return null;
            var habitat=Habitat.Sample(e,n,y,normal);
            Span<Specimen> point=stackalloc Specimen[1];
            point[0]=default;
            Span<float> sky=stackalloc float[1];
            CrownLight(e,n,0,point,sky);
            bool sun=sky[0]>=.55f,damp=habitat.Moisture>=.45f,level=normal.y>=.82f;
            bool soil=y>0 && habitat.Soil>=.25f && habitat.Suitable(3) && !OverlapsRock(e,n,.16f);
            suitable=sun && damp && level && soil;
            return (sun?"Sun":"Shade")+", "+(damp?"damp":"dry")+", "+(level?"gentle":"steep")+
                ", "+(soil?"good soil":"poor soil")+(suitable?"   Will root":"   Will wilt");
        }

        internal bool AimSedge(double east,double north,out Change move,out string prompt)
        {
            prompt=null;
            move=default;
            if(world!=0 || !Foraging) return false;
            bool setting=CarriedSedge(Gardener,out var held);
            double best=setting?.42*.42:.29*.29;
            const double spacing=GrassSide/(double)GrassRows;
            int col=(int)Math.Floor(east/spacing),row=(int)Math.Floor(north/spacing);
            for(int j=row-2;j<=row+2;j++)
            for(int i=col-2;i<=col+2;i++)
            {
                int x=(int)Math.Floor(i/(double)GrassRows),z=(int)Math.Floor(j/(double)GrassRows);
                int a=i-x*GrassRows+(j-z*GrassRows)*GrassRows;
                var site=(x,z,a);
                SedgePoint(site,out double e,out double n);
                double d=(east-e)*(east-e)+(north-n)*(north-n);
                if(d>=best) continue;
                int index=ShootAt(site,out var patch);
                if(patch==null) continue;
                if(setting)
                {
                    if(index>=0 || sedgeBeds.TryGetValue(site,out var key) && key!=held.Donor) continue;
                    move=held;
                    (move.bedX,move.bedZ,move.bedSite)=site;
                    move.carrier=-1;
                }
                else
                {
                    if(index<0) continue;
                    ref var plant=ref patch.plants[index];
                    if(plant.harm.Dead || plant.buried) continue;
                    if(sedgeBeds.TryGetValue(site,out var key))
                    {
                        move=sedges[key];
                        if(move.carrier>=0) continue;
                        move.carrier=move.carrier==-1?-2:Gardener;
                    }
                    else
                    {
                        if(sedges.Count>=MaxSedges || sedges.ContainsKey(site)) continue;
                        move=new Change {kind=Change.Sedge,seed=seed,x=x,z=z,site=a,bedX=x,bedZ=z,bedSite=a,
                            line=plant.line,size=plant.adultScale,clipped=plant.remaining,carrier=Gardener,suitable=true};
                    }
                }
                best=d;
            }
            if(move.kind!=Change.Sedge) return false;
            if(setting)
            {
                string reading=BedReading(move.Bed,out move.suitable);
                if(reading==null) return false;
                prompt="E   Set Ribbon Sedge     "+reading;
            }
            else if(move.carrier==-2) prompt="E   Press soil around Ribbon Sedge";
            else
            {
                prompt="E   Lift Ribbon Sedge with roots";
                if(sedges.TryGetValue(move.Donor,out var plug))
                    prompt+=!plug.suitable?"     Wilting":plug.Rooted(game.EcologyTime)?"     Rooted":"     Taking root";
            }
            move.time=game.EcologyTime;
            return true;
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
        Change sedgeMove;
        RaycastHit sedgeHit;

        bool AimSedge(RaycastHit hit)
        {
            if(!Outside || World!=0 || Pack.Held!=Inventory.Tool.None || Pack.Open || Home?.Carried!=null ||
                !GroundBed.Terrain(hit.collider)) return false;
            var point=Rotation*hit.point;
            if(!weather.GetComponent<FloraField>().AimSedge(Latitude*Radius+point.x,SurfaceAngle*Radius+point.z,
                out sedgeMove,out string hint)) return false;
            sedgeHit=hit;
            Prompt=hint;
            return true;
        }

        void HandleSedge()
        {
            var move=sedgeMove;
            Tools.Touch.Begin(sedgeHit);
            Tools.Touch.Then(()=>weather.GetComponent<FloraField>().MoveSedge(move));
        }
    }
}
