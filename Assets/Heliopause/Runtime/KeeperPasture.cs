using System;
using System.IO;
using UnityEngine;
using static Heliopause.OceanWorld;

namespace Heliopause
{
    // A single adult uses the first seat of the shared claim. Its wild
    // generation can turn over without changing the body left in the meadow.
    [Serializable]
    internal struct PastureHart
    {
        public PairClaim claim;
        public uint seed,herd;
        public int x,z,site;
        public float heading,scale,grams;
        public bool male;
        internal (int,int,int) Bed => (x,z,site);
        internal bool ValidBed => (uint)site<FloraField.GrassRows*FloraField.GrassRows &&
            Place.Valid(0,x*(double)FloraField.GrassSide,z*(double)FloraField.GrassSide,12);
        internal bool Valid => ValidBed && claim.first!=0 && claim.Matches(claim.first,0) && scale is >0 and <3 &&
            float.IsFinite(heading) && grams is >=0 and <5000;

        internal bool Take(PairHistory field,CrewSession crew,int peer)
        {
            if(field.hart.claim.Held) return false;
            claim=PairClaim.Take(claim.first,0,crew,peer);
            if(!Valid) return false;
            field.hart=this;
            return true;
        }

        internal const int Bytes=PairClaim.Bytes+33;
        internal byte[] Packet()
        {
            using var bytes=new MemoryStream();
            using var w=new BinaryWriter(bytes);
            claim.Write(w);
            w.Write(seed); w.Write(herd);
            w.Write(x); w.Write(z); w.Write(site);
            w.Write(heading); w.Write(scale); w.Write(grams); w.Write(male);
            return bytes.ToArray();
        }

        internal static PastureHart Read(BinaryReader r) => new() {
            claim=PairClaim.Read(r),seed=r.ReadUInt32(),herd=r.ReadUInt32(),
            x=r.ReadInt32(),z=r.ReadInt32(),site=r.ReadInt32(),
            heading=r.ReadSingle(),scale=r.ReadSingle(),grams=r.ReadSingle(),male=r.ReadBoolean()
        };
    }

    public sealed partial class FaunaField
    {
        const int Pasture=-3;
        internal const float HartTrust=.35f; // One quiet visit earns .4.
        Animal hart;
        string hartNeed;
        internal FaunaContact PastureAnimal => hart.pose;
        bool Claimed(uint id) => world==0 && flora && flora.pairs.hart.seed==seed && flora.pairs.hart.claim.first==id && id!=0;

        static string HartWait(in FaunaContact p)
        {
            if(p.Age is FaunaAge.Juvenile or FaunaAge.Adolescent || p.Dependents!=0) return "Reedhart     Stays with family";
            if(p.Trust<HartTrust) return "Reedhart     Stay quietly near the herd to earn trust";
            if(p.Running || p.Speed>.3f || p.Alarm>.45f) return "Reedhart     Wait for it to settle";
            return null;
        }

        static bool AimHart(in FaunaContact p,Ray ray,Vector3 feet,bool scene)
        {
            var chest=p.Position+p.Normal*((.88f-.57f*p.Rest)*p.Scale);
            float along=Vector3.Dot(chest-ray.origin,ray.direction);
            return along>0 && along<=Expedition.HandReach && (feet-p.Position).sqrMagnitude<36 && (ray.GetPoint(along)-chest).sqrMagnitude<.4f &&
                (!scene || !Physics.Linecast(ray.origin,chest,Physics.DefaultRaycastLayers,QueryTriggerInteraction.Ignore));
        }

        // The listener has no deck or colliders. Work in metres from the
        // requested root, using the same chest and reach as the loaded scene.
        internal static bool RemoteHart(CrewWildlife.Sample sample,Ray ray,Vector3 feet,double e,double n,bool latch,ref PastureHart home)
        {
            var p=sample.pose;
            if(HartWait(p)!=null) return false;
            if(latch && (!FaunaPopulation.Profile(0,ref p,LifeClock.Now) || p.Id!=sample.pose.Id)) return false;
            var to=new Vector2((float)(e-p.East),(float)Math.IEEERemainder(n-p.North,2*Math.PI*RadiusOf(0)));
            if(to.sqrMagnitude is <.25f or >=25) return false;
            p.Position=new Vector3(-to.x,sample.ground,-to.y);
            p.Normal=Lean(sample.slope,p.Species);
            if(!AimHart(p,ray,feet,false)) return false;
            var face=to.normalized;
            var reach=face*(Forage.Reach(p.Species)*p.Scale);
            double x=e-reach.x,z=n-reach.y;
            if(latch && (!TryLand(0,x,z,out float y,out var slope) || !TryLand(0,e,n,out float root,out _) ||
                !Forage.Level(reach,root-y,slope) || OverlapsRock(0,x,z,Mathf.Max(1.1f,1.55f*p.Scale)))) return false;
            home.seed=Seed(0);
            home.herd=p.Herd;
            home.heading=Mathf.Atan2(face.x,face.y);
            home.scale=p.Scale;
            home.male=p.Male;
            home.claim.first=p.Id;
            return true;
        }

        bool AtHart(Ray ray,Vector3 feet,int peer,out PastureHart home,out string hint)
        {
            home=default;
            hint=null;
            if(world!=0 || !flora || !flora.Foraging || flora.CarriedSedge(peer,out _) ||
                flora.CarriedSedge(0,out _) || flora.Sleepers.InHand) return false;
            if(flora.pairs.hart.claim.Held)
            {
                if(hart.pose.Id==0 || !AimHart(hart.pose,ray,feet,true)) return false;
                hint="Kept Reedhart     "+hartNeed;
                return true;
            }
            for(int i=0;i<Count;i++)
            {
                ref readonly var p=ref animals[i].pose;
                if(p.Species!=FaunaKinds.Reedhart || !AimHart(p,ray,feet,true)) continue;
                hint=HartWait(p);
                if(hint==null)
                {
                    hint="Reedhart     Plant sedge within 5 m";
                    float nearest=25;
                    foreach(var (site,key) in flora.sedgeBeds)
                    {
                        if(!flora.sedges.TryGetValue(key,out var plug) || plug.bloom || plug.seed!=seed || plug.carrier!=-2 || !plug.suitable) continue;
                        FloraField.SedgePoint(site,out double e,out double n);
                        var to=To(in p,e,n);
                        if(to.sqrMagnitude>=nearest || to.sqrMagnitude<.25f) continue;
                        var face=to.normalized;
                        var reach=face*(Forage.Reach(p.Species)*p.Scale);
                        if(!Support(e-reach.x,n-reach.y,out float y,out var slope) || !TryFloor(e,n,out float root) ||
                            !Forage.Level(reach,root-y,slope) || Blocked(e-reach.x,n-reach.y,y,p.Scale)) continue;
                        var step=to-reach;
                        if(step.sqrMagnitude>1 && !Passage(in p,step*.5f,float.MaxValue)) continue;
                        if(!plug.Rooted(game.EcologyTime))
                        {
                            if(home.claim.first==0) hint="Reedhart     Sedge taking root";
                            continue;
                        }
                        nearest=to.sqrMagnitude;
                        home=new PastureHart{seed=seed,herd=p.Herd,heading=Mathf.Atan2(face.x,face.y),scale=p.Scale,male=p.Male};
                        (home.x,home.z,home.site)=site;
                        home.claim.first=p.Id;
                        hint="Hold E   Claim Reedhart here";
                    }
                }
                return true;
            }
            return false;
        }

        void KeepHart(PastureHart home,int peer)
        {
            if(home.Take(flora.pairs,game.Crew,peer)) game.Crew?.Get<CrewSleep>()?.ReportHart();
        }

        // Keep the last wild stance through the handoff. After a trip away
        // the animal is already at the tuft, with no elapsed meals to settle.
        void LeaveHerd(int wild)
        {
            ref readonly var a=ref animals[wild];
            hart=new Animal{feet=new Feet(),pose=a.pose,heading=a.heading};
            hart.pose.Scuffs=hart.feet.offsets;
            hart.pose.Trust=1;
            hart.pose.Alert=hart.pose.Focus=Vector2.zero;
            hart.pose.Watching=hart.pose.Running=false;
            hart.pose.Alarm=0;
            Remove(wild);
        }

        void PastureStep(float dt,bool draw,in FaunaBeat pulse)
        {
            if(!flora) return;
            ref var home=ref flora.pairs.hart;
            if(!Claimed(home.claim.first)) { hart=default; return; }
            FloraField.SedgePoint(home.Bed,out double e,out double n);
            n=LifeLand.Nearest(n,eyeZ);
            var face=Bearing(home.heading);
            var reach=face*(Forage.Reach(FaunaKinds.Reedhart)*home.scale);
            double x=e-reach.x,z=n-reach.y;
            if(DistanceSq(x-eyeX,z-eyeZ)>Range*Range || !TryFloor(x,z,out float y)) { hart=default; return; }
            if(hart.pose.Id!=home.claim.first)
            {
                hart=new Animal{feet=new Feet(),heading=home.heading,pose=new FaunaContact{
                    Species=FaunaKinds.Reedhart,Id=home.claim.first,Herd=home.herd,Age=FaunaAge.Adult,
                    East=x,North=z,Scale=home.scale,Maturity=1,Male=home.male,Trust=1,Travel=Vector2.up,Direction=face}};
                hart.pose.Scuffs=hart.feet.offsets;
                hart.pose.Gaze.Facing=face;
            }
            ref var p=ref hart.pose;
            float previous=hart.heading;
            hart.heading=Mathf.MoveTowardsAngle(previous*Mathf.Rad2Deg,home.heading*Mathf.Rad2Deg,90*dt)*Mathf.Deg2Rad;
            p.Direction=Bearing(hart.heading);
            p.TurnRate=dt>0?Mathf.DeltaAngle(previous*Mathf.Rad2Deg,hart.heading*Mathf.Rad2Deg)*Mathf.Deg2Rad/dt:0;
            p.Turn=p.TurnRate/1.75f;
            p.North=LifeLand.Nearest(p.North,z);
            var offset=To(in p,x,z);
            bool turning=Vector2.Dot(p.Direction,face)<.999f;
            bool walking=turning || offset.sqrMagnitude>.0001f;
            p.Speed=0;
            if(walking)
            {
                float step=turning || p.Rest>0?0:Mathf.Min(dt,offset.magnitude);
                p.Speed=dt>0?step/dt:0;
                p.Travel=Vector2.Dot(offset,face)<0?Vector2.down:Vector2.up;
                p.Reverse=Mathf.Max(0,-p.Travel.y);
                var move=offset.normalized*step;
                x=p.East+move.x;
                z=p.North+move.y;
                if(!TryFloor(x,z,out y)) return;
            }
            (p.East,p.North,hart.ground)=(x,z,y);
            if(!Support(x,z,out _,out hart.slope)) hart.slope=Vector3.up;
            var up=Lean(hart.slope,p.Species);
            var forward=Vector3.ProjectOnPlane(new Vector3(p.Direction.x,0,p.Direction.y),up).normalized;
            p.Position=inverse*Relative(x,z,y);
            p.Normal=inverse*up;
            p.Up=inverse*Vector3.up;
            p.Forward=inverse*forward;
            if(dt>0)
            {
                bool local=game.Crew?.Get<CrewDung>()?.Local!=false;
                bool feeding=false;
                var root=new Forage.Root{kind=3,x=home.x,z=home.z,site=home.site,index=-1,east=e,north=n,name="Ribbon Sedge"};
                hartNeed="Needs planted sedge";
                if(walking) hartNeed="Settling in";
                else if(flora.Foraging && flora.sedgeBeds.TryGetValue(home.Bed,out var key) && flora.sedges.TryGetValue(key,out var plug) && !plug.bloom)
                {
                    hartNeed=plug.suitable?"Waiting for sedge to grow":"Needs healthy sedge";
                    if(plug.Rooted(game.EcologyTime) && flora.Resident(x,z) && TryFloor(e,n,out root.ground) &&
                        Forage.Level(reach,root.ground-y,hart.slope) && flora.Standing(in root))
                    {
                        feeding=local?flora.Claim(in root,p.Id):plug.Blades(game.EcologyTime)>=.9f || game.EcologyTime-plug.bitten<1;
                        if(feeding) hartNeed=p.Rest>0?"Getting up to eat":"Eating ribbon sedge";
                    }
                }
                p.Rest=Mathf.MoveTowards(p.Rest,!walking && !feeding && p.Graze==0?1:0,dt*.55f);
                p.Feeding=feeding && p.Rest==0;
                p.Plant=p.Feeding?reach:Vector2.zero;
                p.FeedingOn=p.Feeding?root.name:null;
                p.Graze=Mathf.MoveTowards(p.Graze,p.Feeding?1:0,dt*1.4f);
                var act=walking?FaunaAct.Walk:p.Feeding?FaunaAct.Graze:FaunaAct.Lie;
                p.ActAge=p.Act==act?p.ActAge+dt:0;
                p.Act=act;
                p.AdvanceStride(dt);
                FaunaSight.Advance(ref p,hart.heading,Night,in pulse);
                PlantFeet(ref hart,up,forward,dt);
                if(local)
                {
                    float meal=p.Feeding && p.Graze>=.8f && p.Gaze.Bow>=.7f?flora.Crop(in root,p.Id,dt):0;
                    hart.forageGrams=home.grams;
                    Digest(ref hart,meal,dt);
                    home.grams=hart.forageGrams;
                }
            }
            if(draw && GeometryUtility.TestPlanesAABB(planes,new Bounds(p.Position+p.Normal*.87f,Vector3.one*4)))
                models.Draw(in p,(p.Position-game.eyes.transform.position).sqrMagnitude<54*54);
        }
    }
}
