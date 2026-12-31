using System;
using Unity.Mathematics;
using UnityEngine;
using static UnityEngine.Mathf;

namespace Heliopause
{
    public sealed partial class FloraField
    {
        // Read only the drift already settled by DrawDrift. The animals never
        // query trunks or cave ground, even on their first frame.
        internal Mesh Litter(out double3 bed,out float radius)
        {
            bed=driftBed;
            radius=driftRadius;
            return ShowDrifts?driftMesh:null;
        }

        internal void DrawLitter(Mesh mesh,Matrix4x4 pose) => Graphics.RenderMesh(farParams,mesh,0,pose);
    }

    public sealed partial class FaunaField
    {
        internal Leafturners leafturners;

        void DrawLeafturners(Vector3 camera)
        {
            var litter=flora.Litter(out var bed,out float radius);
            if(!litter) return;
            var centre=Relative(bed.x,bed.z,(float)bed.y);
            var eye=game.Rotation*camera;
            if((eye-centre).sqrMagnitude>25) return;
            leafturners??=new Leafturners(game);
            leafturners.Settle(litter,bed,radius);
            leafturners.IncludePlaced(FeedingKey(bed.x,bed.z)!=0);
            bool danger=walking && (leafturners.Step(pilot-centre,known[0].reach,game.Feet.Crouched) ||
                game.Cutter.Lit && leafturners.Beam(eye-centre,game.Rotation*game.eyes.transform.forward));
            for(int i=0;i<visitors && !danger;i++)
            {
                ref var guest=ref observers[i];
                if(!guest.walking) continue;
                var feet=guest.feet-centre;
                danger=leafturners.Step(feet,known[i+2].reach,guest.crouched);
                if(danger || feet.sqrMagnitude>16) continue;
                // Work lights are automatic. Reconstruct a visitor's aim from
                // the same stance and pitch as the suit, under the cave roof.
                var frame=game.Crew.Pilot(guest.peer);
                var deck=frame==null?null:game.Crew.Pilot(frame.Aboard);
                if(deck==null) continue;
                var look=deck.Frame.Rotation*frame.Frame.Facing*Quaternion.Euler(frame.Frame.Pitch,0,0);
                var head=feet+Vector3.up*(guest.crouched?1:1.6f);
                danger=leafturners.Beam(head,look*Vector3.forward) &&
                    (SunHeight<1 || GroundLedger.Cover(bed.x+head.x,(float)bed.y+head.y,bed.z+head.z)>.8f);
            }
            leafturners.Draw(flora,models,planes,centre,inverse,eye-centre,LifeClock.Now,danger);
        }
    }

    // One cohort in steady supply. Feeding and moults follow the world clock
    // even when nobody has this tube loaded. Only a recent alarm is transient.
    internal sealed class Leafturners
    {
        internal struct Place
        {
            internal Vector3 at;
            internal Quaternion turn;
            internal uint id;
            internal float offset;
            internal float previous;
            internal LeafturnerAudio.Motion motion;
        }

        internal readonly Place[] sites=new Place[40];
        int wild,total;
        internal bool Room => total>wild;
        internal void IncludePlaced(bool placed)
        {
            int count=placed?total:wild;
            if(count==Count) return;
            Count=count;
            if(scraps!=null) UnityEngine.Object.Destroy(scraps.mesh);
            scraps=null;
        }
        internal int Count {get;private set;}
        internal const float Period=24;
        readonly LeafturnerAudio audio;
        internal (int x,int z) drift;
        internal bool On(Mesh leaves) => leaves && source==leaves && Count>0;
        Mesh source;
        LeafturnerLitter scraps;
        double last,alarm;
        float hiding;

        internal Leafturners(Expedition game) => audio=new LeafturnerAudio(game);

        internal void Clear()
        {
            if(scraps!=null) UnityEngine.Object.Destroy(scraps.mesh);
            scraps=null;
            source=null;
            Count=wild=total=0;
            hiding=0;
            last=alarm=double.NegativeInfinity;
        }

        internal void Settle(Mesh leaves,double3 bed,float radius)
        {
            if(source==leaves) return;
            Clear();
            source=leaves;
            int wanted=RoundToInt(Lerp(5,20,InverseLerp(1.05f,1.4f,radius)));
            uint key=LifeHash.Of(unchecked((uint)FloorToInt((float)bed.x)),unchecked((uint)FloorToInt((float)bed.z)));
            // Use the ridge of each broad blade, where a crawler can brace
            // along the grain. Prefer the uppermost of overlapping leaves.
            var p=leaves.vertices;
            var uv=leaves.uv;
            // A second cohort can settle only on blades clear of wild sites.
            for(int pass=0;pass<2;pass++)
            {
                int start=Count;
                for(int i=1;i+3<p.Length;i++)
                {
                    // Blade emits left, rib, right across five segments.
                    if(uv[i].x!=0 || uv[i].y!=.4f || uv[i+3].y!=.6f) continue;
                    var front=p[i+3]-p[i];
                    var up=Vector3.Cross(front,p[i-1]-p[i+1]).normalized;
                    if(up.y<0) up=-up;
                    if(up.y<.6f) continue;
                    var at=(p[i]+p[i+3])*.5f;
                    int slot=Count,lowest=start;
                    for(int j=0;j<Count;j++)
                    {
                        if((sites[j].at-at).sqrMagnitude<.075f*.075f) { slot=j; break; }
                        if(j>=start && sites[j].at.y<sites[lowest].at.y) lowest=j;
                    }
                    if(slot<start) continue;
                    if(slot==start+wanted) slot=lowest;
                    if(slot<Count && sites[slot].at.y>=at.y) continue;
                    if(slot==Count) Count++;
                    sites[slot]=new Place{at=at,turn=Quaternion.LookRotation(front,up),id=LifeHash.Of(key,(uint)i)};
                }
                for(int i=start;i<Count;i++)
                    sites[i].offset=Period*(i-start+.6f*LifeHash.Unit(key,(uint)i))/(Count-start);
                if(pass==0) wild=Count;
            }
            total=Count;
            Count=wild;
            drift=LifeLedger.Drift(bed.x,bed.z);
        }

        internal bool Step(Vector3 feet,float speed,bool low)
        {
            if(speed<.18f) return false;
            float reach=low?.38f:1.05f;
            for(int i=0;i<Count;i++) if((feet-sites[i].at).sqrMagnitude<reach*reach) return true;
            return false;
        }

        internal bool Beam(Vector3 eye,Vector3 aim)
        {
            for(int i=0;i<Count;i++)
            {
                var ray=sites[i].at-eye;
                float d=ray.magnitude;
                if(d<.3f || d>2.2f || Vector3.Dot(aim,ray)<.974f*d) continue;
                if(Vector3.Dot(sites[i].turn*Vector3.forward,-ray)>-.25f*d) return true;
            }
            return false;
        }

        internal void Draw(FloraField flora,FaunaModels models,Plane[] planes,Vector3 centre,Quaternion inverse,Vector3 eye,double now,bool danger)
        {
            if(Count==0) return;
            bool shells=LifeLedger.HasShells(drift,now);
            bool rebuild=scraps==null || scraps.shells!=shells;
            if(rebuild)
            {
                if(scraps!=null) UnityEngine.Object.Destroy(scraps.mesh);
                scraps=new LeafturnerLitter(sites,Count,shells);
            }
            double elapsed=now-last;
            last=now;
            bool continuous=elapsed>=0 && elapsed<.5;
            if(!continuous) { alarm=double.NegativeInfinity; hiding=0; }
            bool flee=danger && now>alarm && hiding<.5f;
            if(danger) alarm=now+2.5;
            float before=hiding;
            hiding=MoveTowards(hiding,now<alarm?1:0,continuous?(float)elapsed*(now<alarm?3.4f:.42f):1);
            float size=FaunaModels.Build(FaunaKinds.Leafturner).Size;
            float closest=float.MaxValue;
            Vector3 call=default;
            const float walk=3,back=walk+LeafturnerMotion.Lifting;
            for(int i=0;i<Count;i++)
            {
                ref var site=ref sites[i];
                float distance=(site.at-eye).sqrMagnitude;
                var at=inverse*(centre+site.at);
                if(distance<closest) { closest=distance; call=at; }
                float t=(float)((now+site.offset)%Period);
                float age=t-walk;
                float was=site.previous-walk;
                site.previous=t;
                if(continuous && before==0 && hiding==0)
                {
                    if(was<5.3f && age>=5.3f) audio.Fall(at);
                    if(shells && i%3==0 && was<7 && age>=7) audio.Shells(at);
                }
                float lift=SmoothStep(0,1,(age-1.5f)/1.2f)*SmoothStep(1,0,(age-5.3f)/1.1f);
                float bite=SmoothStep(0,1,(age-2.7f)/2.6f);
                if(age is >=1.5f and <=9 || was is >=1.5f and <=9 || !continuous || rebuild)
                    scraps.Bend(i,in site,lift*(1-hiding),bite,age);
                if(distance>3.5f*3.5f) continue;
                var turn=inverse*site.turn;
                float path=Min(0,Min(t-walk,back-t));
                float along=Lerp(Max(-walk,path)*LeafturnerMotion.Pace,-.037f,hiding);
                bool moving=before!=hiding || t<walk || t>=back && t<back+walk;
                bool working=age>=0 && t<back && hiding==0;
                var a=new FaunaContact {
                    Species=FaunaKinds.Leafturner,Id=site.id,Scale=size,FullScale=size,Maturity=1,Vitality=1,
                    Position=at+turn*new Vector3(0,.00025f,along),Normal=turn*Vector3.up,Forward=turn*Vector3.forward,
                    Speed=moving?LeafturnerMotion.Pace:0,Phase=2*PI*along/(LeafturnerMotion.Stride*size),
                    Alarm=hiding,Act=working?FaunaAct.Shove:FaunaAct.Free,ActAge=working?age:0
                };
                // Prime silently after a gap. Off-camera neighbours still sound.
                site.motion.Tick(continuous && before==0?audio:null,in a);
                if(hiding<1 && GeometryUtility.TestPlanesAABB(planes,new Bounds(at,Vector3.one*.11f)))
                    models.Draw(in a,true);
            }
            if(flee && continuous) audio.Scurry(call);
            if(before<.65f && hiding>=.65f && continuous) audio.Fall(call);
            scraps.Apply();
            flora.DrawLitter(scraps.mesh,Matrix4x4.TRS(inverse*centre,inverse,Vector3.one));
        }
    }
}
