using UnityEngine;
using static Heliopause.OceanWorld;

namespace Heliopause
{
    public sealed partial class FaunaField
    {
        // A lead animal can see a new patch beyond muzzle search distance.
        // Do not reserve a plant until someone can actually approach it.
        internal bool TryPasture(int index,out Vector2 direction)
        {
            ref readonly var a=ref animals[index];
            direction=default;
            if(!flora || !flora.Foraging || !flora.FindFood(in a.pose,a.ground,a.slope,
                double.PositiveInfinity,0,out var target,wideSearch:true)) return false;
            direction=target.Offset(in a.pose);
            return true;
        }

        // Sheep find a patch again by its looks (Edwards 1997), swamp wallabies a
        // seedling by the odour of its leaves (Bedoya-Perez 2014). The distances are ours.
        const float TuftSeen=45,TuftSmelt=60,TuftNear=12,TuftLeash=75;

        // A lone tuft on turned earth is worth leaving the round for. Whoever of the
        // herd notices it and is hungry goes, one to a tuft. Nothing calls them.
        void Tempt(Band band)
        {
            if(world!=0 || Night || band.march || band.pool!=Pool.None || band.ring>0 || !flora || !flora.Foraging) return;
            foreach(var (site,donor) in flora.sedgeBeds)
            {
                if(!flora.Ripe(site,donor,out var root)) continue;
                if(DistanceSq(root.east-band.x,root.north-band.z)>TuftLeash*TuftLeash || !TryFloor(root.east,root.north,out root.ground)) continue;
                bool guarded=Guarded(in root,band);
                int chosen=-1;
                float nearest=float.PositiveInfinity;
                for(int i=band.first;i>=0;i=links[i])
                {
                    ref var a=ref animals[i];
                    if(a.forage.Seeks(in root))
                    {
                        if(guarded && !a.pose.Feeding) a.forage.Reject();
                        chosen=-1;
                        break;
                    }
                    if(guarded) continue;
                    float d=root.Offset(in a.pose).magnitude;
                    if(d>=nearest || !Tempted(in a,in root,d)) continue;
                    (chosen,nearest)=(i,d);
                }
                if(chosen<0) continue;
                ref var goes=ref animals[chosen];
                if(goes.mind.act!=FaunaAct.Graze) Begin(ref goes,FaunaAct.Graze);
                goes.forage.Choose(flora,in root,goes.pose.Id);
            }
        }

        // Food beside a person is left alone, however still he keeps. Down in the grass
        // he may stay at a third of the distance, as with everything they fear.
        bool Guarded(in Forage.Root root,Band band)
        {
            float leave=.6f*FaunaTemper.Of(animals[band.lead].pose.Species).Leave*Fear(animals[band.lead].pose.Trust);
            for(int c=0;c<cueCount;c++)
            {
                if(cues[c].Kind is not (FaunaCueKind.Person or FaunaCueKind.Trike)) continue;
                float near=leave*(bearers[c].low?.4f:1);
                if(DistanceSq(cues[c].East-root.east,cues[c].North-root.north)<near*near) return true;
            }
            return false;
        }

        bool Tempted(in Animal a,in Forage.Root root,float d)
        {
            ref readonly var p=ref a.pose;
            ref readonly var m=ref a.member;
            if(p.Age==FaunaAge.Juvenile || a.forage.Drawn || p.Feeding || !m.hungry || m.Rest>0 || m.escape>0 || m.recovery>0 || m.alertDelay>0 ||
                a.mind.suspicion>=Stare || a.mind.partner!=0 || a.mind.yield>0 || FaunaRules.Rule(a.mind.act).Hold==2 || Fawn(in p)>=0) return false;
            var to=root.Offset(in p);
            if(d<Mathf.Lerp(TuftNear,TuftSmelt,Downwind(to,d))) return true;
            if(d>=TuftSeen*FaunaSight.See(in p,to,0)) return false;
            return InView(in a,new FaunaCue{Kind=FaunaCueKind.Tool,East=root.east,North=root.north,Height=root.ground+.4f},d);
        }
    }

    public sealed partial class FloraField
    {
        // A planted tuft is known by its record, so it can be eaten where the
        // player is too far away for single blades to stand.
        const float Eaten=Stubble+.02f;
        bool Planted(in Forage.Root root,out CrewPlants.Change plug)
        {
            plug=default;
            return world==0 && root.kind==3 && sedgeBeds.TryGetValue((root.x,root.z,root.site),out var key) && sedges.TryGetValue(key,out plug);
        }

        // Rooted, and grown again since the last bite.
        internal bool Ripe((int x,int z,int site) bed,(int,int,int) donor,out Forage.Root root)
        {
            root=default;
            if(!sedges.TryGetValue(donor,out var plug) || plug.bloom || plug.seed!=seed || !plug.Rooted(game.EcologyTime) || plug.Blades(game.EcologyTime)<.9f) return false;
            root=new Forage.Root {kind=3,x=bed.x,z=bed.z,site=bed.site,index=-1,name=lines[plug.line].SpeciesName};
            SedgePoint(bed,out root.east,out root.north);
            return true;
        }

        // Several slow pulls, down to the stubble that it grows from again.
        float CropPlanted(ref Browse plot,in CrewPlants.Change plug,float dt)
        {
            const float duration=9;
            double now=game.EcologyTime;
            float before=plug.Blades(now);
            float left=Mathf.Max(Stubble,before-dt*(1-Stubble)/duration);
            int shoot=ShootAt(plug.Bed,out var patch);
            float renewal=shoot>=0?patch.plants[shoot].ecology.Regrowth:plug.renewal>0?plug.renewal:.5f;
            if(!BiteSedge(plug.bedX,plug.bedZ,plug.bedSite,left,renewal,now)) return 0;
            if(shoot>=0)
            {
                patch.plants[shoot].remaining=left;
                Resize(ref patch.plants[shoot],3);
            }
            (plot.remaining,plot.clipped,plot.clippedAt,plot.renewal,plot.changed)=(left,left,now,renewal,true);
            if(left<=Eaten)
            {
                plot.owner=0;
                CompletedMeals++;
            }
            return Mathf.Clamp((before-left)*duration/(1-Stubble),0,dt);
        }

        // Do plants stand in full here? Farther out there is only turf to crop.
        internal bool Resident(double e,double n)
        {
            if(!Foraging) return false;
            float range=layers[3].far*.92f;
            double x=e-browseX,z=n-browseZ;
            return x*x+z*z<range*range;
        }
    }
}
