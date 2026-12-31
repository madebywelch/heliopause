using System;
using UnityEngine;
using static UnityEngine.Mathf;

namespace Heliopause
{
    internal sealed partial class LifeFrost
    {
        // One bore on the shoulder of the shelf, between a standing boot and
        // the first grazer. Positions stay in the bell's east, up, north frame.
        const float BoreAngle=.43f, BoreHeight=2.65f, Week=7*24*3600;
        sealed class Longhand
        {
            internal readonly Vector4[] path=new Vector4[9];
            internal Vector3 boot,aim;
            internal double shuffle=double.NegativeInfinity,alarm=double.NegativeInfinity;
            internal double touched=double.NaN,gone,turnStart=double.NaN;
            internal float reach=-.16f,start,grip;
            internal bool chasing,meal,slapping,closed;
        }

        static Vector3 WallPoint(LifeLake.Mouth m,float angle,float radius,float level)
        {
            var p=Hemlings.Out(m,angle,radius);
            return new Vector3(p.x,level,p.y);
        }

        void Footfall(Longhand hand,LifeLake.Mouth m,Vector2 step,Tremor.Beat beat,Vector3 root,double now,float angle)
        {
            if(now-beat.Time>1) return;
            var at=new Vector3(step.x,0,step.y);
            float distance=(at-WallPoint(m,angle,RimePit.Radius,0)).magnitude;
            if(distance>beat.Reach) return;
            if(beat.Reach>=Tremor.Run || beat.Digging)
            {
                if(now-hand.alarm>.38)
                {
                    hand.start=hand.reach;
                    hand.slapping=hand.reach>.05f;
                    hand.alarm=beat.Time;
                }
                hand.shuffle=double.NegativeInfinity;
                return;
            }
            if(distance>2.5f || now-hand.alarm<5 || !double.IsNaN(hand.touched)) return;
            // The shared step carries horizontal coordinates. Fit the toe to
            // the same streamed floor that received the print.
            var top=root+turn*(at+Vector3.up*(RimePit.Roof-LifeLake.Hall-.25f));
            int hits=Physics.RaycastNonAlloc(top,turn*Vector3.down,wallHits,RimePit.Roof-RimePit.Bed,
                Physics.DefaultRaycastLayers,QueryTriggerInteraction.Ignore);
            float floor=float.NegativeInfinity;
            for(int i=0;i<hits;i++)
                if(wallHits[i].collider is MeshCollider c && c.sharedMesh && c.sharedMesh.name=="Dug ground")
                    floor=Max(floor,RimePit.Roof-.25f-wallHits[i].distance);
            at.y=floor+.16f;
            if((at-WallPoint(m,angle,RimePit.Radius,BoreHeight)).magnitude>2.35f) return;
            hand.boot=at;
            hand.shuffle=beat.Time;
        }

        // Lay the shaft on the rock. Peel the last part away to reach a boot.
        float Track(Longhand hand,Vector3 root,Vector3 bore,Quaternion pose)
        {
            var path=hand.path;
            var end=hand.aim;
            float lift=Max(0,RimePit.Radius-new Vector2(end.x,end.z).magnitude);
            float peel=Clamp01(lift/Max(.01f,(end-bore).magnitude));
            float length=0;
            Vector3 last=Vector3.zero;
            for(int i=1;i<path.Length;i++)
            {
                float t=i/(path.Length-1f);
                var p=Vector3.Lerp(bore,end,t);
                var way=new Vector3(p.x,0,p.z).normalized;
                float r=Wall(root+turn*Vector3.up*(p.y-LifeLake.Hall),way,out _);
                if(r>0)
                {
                    var wall=way*(r-.018f)+Vector3.up*p.y;
                    p=Vector3.Lerp(wall,p,hand.chasing?SmoothStep(0,1,InverseLerp(.8f-peel,1,t)):0);
                }
                var local=Quaternion.Inverse(pose)*(p-bore);
                length+=(local-last).magnitude;
                path[i]=new Vector4(local.x,local.y,local.z,length);
                last=local;
            }
            return length;
        }

        void Hunt(Hem h,LifeLake lake,LifeLake.Mouth m,LifeLake.Breath tide,Vector3 root,float water,float above,double now,float dt,bool fresh,
            Longhand hand,float angle,int prey,uint key)
        {
            var way=WallPoint(m,angle,1,0);
            var axis=root+turn*Vector3.up*(BoreHeight-LifeLake.Hall);
            float radius=Wall(axis,way,out var normal);
            if(radius<=0 || h.herd.Count==0) return;
            var bore=way*radius+Vector3.up*BoreHeight;
            var hole=axis+turn*(way*radius);
            Target(key,hole,.18f);
            uint identity=key==0?m.Seed:key;
            float age=(float)(now-tide.Start);
            hand.closed=!tide.Out(m.Set) && tide.Draught>=.28f;
            var face=Quaternion.FromToRotation(Vector3.up,turn*normal);
            var disc=Matrix4x4.TRS(hole+turn*normal*.021f,face,new Vector3(.016f,1,.016f));
            Graphics.RenderMesh(new RenderParams(hand.closed?rim:ice){layer=FloraField.Scenery},this.water,0,disc);

            if(fresh || hand.turnStart!=tide.Start)
            {
                hand.turnStart=tide.Start;
                hand.chasing=hand.slapping=false;
                hand.touched=double.NaN;
                hand.reach=-.16f;
                hand.grip=0;
                // First outgoing tide after this bore's weekly feeding time.
                double due=tide.Start-(tide.Start+identity%(int)Week)%Week;
                hand.meal=false;
                if(due>=0 && tide.Out(m.Set) && tide.Start-due<20*3600)
                {
                    var feeding=lake.Tide(due);
                    if(feeding.Out(m.Set)) feeding=lake.Tide(feeding.Turn+1);
                    hand.meal=Abs((float)(feeding.Turn-tide.Start))<.05f;
                    lake.Tide(now);
                }
                hand.gone=0;
            }
            float since=(float)(now-hand.alarm);
            if(hand.slapping && since>=.32f)
            {
                if(since<1) Slap(hole);
                hand.slapping=false;
            }
            if(hand.closed || age>=7200 || since<5)
            {
                hand.touched=double.NaN;
                hand.reach=LonghandMotion.Snap(hand.start,since);
                if(hand.closed || age>=7200 || hand.reach<=0)
                {
                    hand.chasing=false;
                    return;
                }
            }
            else
            {
                if(now-hand.shuffle<1 && double.IsNaN(hand.touched))
                {
                    hand.chasing=true;
                    if(hand.reach<=0) hand.aim=hand.boot;
                }
                if(hand.chasing) hand.aim=Vector3.MoveTowards(hand.aim,hand.boot,.08f*dt);
                else
                {
                    var seat=h.herd.Seat(prey,now,water,above,out _);
                    hand.aim=WallPoint(m,seat.x/RimePit.Radius,RimePit.Radius,seat.y-m.Height+LifeLake.Hall);
                }
            }
            var along=Vector3.ProjectOnPlane(hand.aim-bore,way);
            if(along.sqrMagnitude<.00001f) along=Vector3.down;
            var pose=Quaternion.LookRotation(along,-way);
            float length=Track(hand,root,bore,pose);
            if(since>=5)
            {
                if(hand.chasing)
                {
                    // A strike marks the sole centre. Stop at the leather,
                    // one boot radius short, so the web stays outside.
                    float target=Clamp(length-.08f,0,2.5f);
                    if(hand.reach>=target && hand.aim==hand.boot && double.IsNaN(hand.touched)) hand.touched=now;
                    float taste=(float)(now-hand.touched);
                    bool release=taste>=3;
                    hand.grip=MoveTowards(hand.grip,release || double.IsNaN(hand.touched)?0:1,dt*2);
                    hand.reach=MoveTowards(hand.reach,release?-.16f:target,.08f*dt);
                    if(release && hand.reach<=-.16f)
                    {
                        hand.chasing=false;
                        hand.touched=double.NaN;
                    }
                }
                else
                {
                    // One sweep every two minutes. Usually the hem is just
                    // beyond the pads. Only the feeding sweep closes on it.
                    float cycle=age%120;
                    bool take=hand.meal && age>=3600 && age<3720;
                    float target=Min(2.5f,length-(take?0:.12f));
                    float sweep=Min(target,LonghandMotion.Slide(Min(cycle,76-cycle)));
                    hand.reach=fresh?sweep:MoveTowards(hand.reach,sweep,.08f*dt);
                    hand.grip=take?SmoothStep(0,1,cycle-34):0;
                    if(take && cycle>=35 && cycle<42 && hand.reach>=length-.01f && length<=2.5f)
                        hand.gone=tide.Turn;
                }
            }
            if(hand.reach<=0) return;
            if(key!=0)
                for(int i=1;i<hand.path.Length;i++)
                {
                    Vector4 a=hand.path[i-1],b=hand.path[i];
                    if(a.w>=hand.reach) break;
                    float end=InverseLerp(a.w,b.w,hand.reach);
                    int steps=Max(1,CeilToInt((b.w-a.w)*end/.06f));
                    for(int j=1;j<=steps;j++)
                        Target(key,hole+turn*(pose*Vector3.Lerp(a,b,end*j/steps)),.11f);
                }
            models.Draw(new FaunaContact {
                Species=FaunaKinds.Longhand,Herd=identity,Id=identity,Scale=1,Maturity=1,Vitality=1,
                Position=hole,Normal=turn*-way,Up=turn*-way,Forward=turn*along,Travel=Vector2.up,
                Phase=hand.reach,Graze=hand.grip,ActAge=age,Arm=hand.path
            },true);
            workers++;
        }

        AudioSource slap;
        AudioLowPassFilter slapFilter;
        void Slap(Vector3 hole)
        {
            float gain=HearthSound.Gain(game,hole,12,out float cutoff);
            if(gain<=0) return;
            if(!slap)
            {
                var go=new GameObject("Longhand slap");
                go.transform.SetParent(game.weather.transform,false);
                slap=go.AddComponent<AudioSource>();
                (slap.playOnAwake,slap.spatialBlend,slap.dopplerLevel)=(false,1,0);
                (slap.rolloffMode,slap.minDistance,slap.maxDistance)=(AudioRolloffMode.Linear,2,12);
                slap.clip=Resources.Load<AudioClip>("Fauna/TreadWet1");
                slapFilter=go.AddComponent<AudioLowPassFilter>();
            }
            if(!slap.clip) return;
            slap.transform.position=hole;
            slapFilter.cutoffFrequency=cutoff;
            // Skip the hoof strike. The wet impact peaks in energy 60 ms later, at snap end.
            slap.timeSamples=RoundToInt(.182f*slap.clip.frequency);
            slap.volume=gain*.58f;
            slap.pitch=1.3f;
            slap.Play();
        }
    }
}
