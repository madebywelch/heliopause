using System;
using Unity.Mathematics;
using UnityEngine;

namespace Heliopause
{
    public static partial class GroundLedger
    {
        // Whether somebody has dug or poured within a few metres of a point, at
        // that depth. Asked on every frame, so the answer stays until either moves.
        [Unity.Scripting.LifecycleManagement.NoAutoStaticsCleanup] static (World world,int count,int3 key,bool near) worked;
        internal static bool Worked(double east,float height,double north)
        {
            var world=Current;
            if(world==null || world.ops.Count==0) return false;
            north=Math.IEEERemainder(north,2*Math.PI*OceanWorld.Radius);
            const int size=GroundField.Block;
            var key=new int3(Cell(east,size),Cell(height,size),Cell(north,size));
            if(worked.world==world && worked.count==world.changes && worked.key.Equals(key)) return worked.near;
            bool near=false;
            for(int i=-1;i<=1 && !near;i++)
            for(int j=-1;j<=1 && !near;j++)
            for(int k=-1;k<=1 && !near;k++) near=world.blocks.ContainsKey(key+new int3(i,j,k));
            worked=(world,world.changes,key,near);
            return near;
        }
    }

    // Walking on ground that somebody has dug. Its floor and walls are facets a
    // hand wide that change while he stands on them, and a capsule that rests on
    // facets trips, slides and bounces. So the body hangs over the floor: boots
    // feel for it all round and carry him at its mean height, and only what
    // stands higher than a step can touch him. Walls ease him aside before he
    // meets them. Everything is a move of so many metres, so 30 and 120 frames
    // a second walk the same way.
    internal sealed class SoilMotor
    {
        // Step is what the boots go over without a jump. At a walk they feel for the
        // floor half a pace ahead and behind, so a ledge is climbed as the slope that
        // leads through its edge.
        internal const float Step=.6f;
        const float Skin=.007f, Drop=.62f, Ring=.25f, Feel=.26f, Soft=.05f, Tuck=.18f, Hard=.03f;
        // Rise over run. Boots carry a walk to 40 degrees and a scramble to 51, as
        // steep as a bank of earth stands. At 54 they let go.
        const float Easy=.9f, Hold=1.2f, Lose=1.38f, Rest=1.15f;
        internal const float Lowest=1.2f;
        const int Points=8;
        static readonly Vector2[] Round=Circle();
        readonly Expedition game;
        readonly CharacterController capsule;
        readonly Transform body;
        // The slope that carries him, and the one that the faces under him have. Over
        // a ledge the first is steep, but he stands on level treads.
        Vector3 grade, bank, slide;
        // Metres a second that the slope lifts him right now.
        float climb;
        // How far the boots still are from the floor under the middle of the body.
        float rest, middle;
        bool known;
        // The highest step he takes.
        readonly float tread;
        Vector3 Up => body.up;
        float Radius => capsule.radius;
        float Height => capsule.height;

        // How much the ground rises for each metre, as a vector along the level.
        internal Vector3 Grade => grade;
        internal bool Slipping { get; private set; }
        // Which walls took something from the last move.
        Vector3 first, second;

        internal SoilMotor(CharacterController capsule)
        {
            this.capsule=capsule;
            tread=capsule.stepOffset;
            body=capsule.transform;
            game=capsule.GetComponent<Expedition>();
        }

        static Vector2[] Circle()
        {
            var round=new Vector2[Points];
            for(int i=0;i<Points;i++) round[i]=new(Mathf.Cos(i*2*Mathf.PI/Points),Mathf.Sin(i*2*Mathf.PI/Points));
            return round;
        }

        internal void Forget()
        {
            known=Slipping=false;
            grade=bank=slide=Vector3.zero;
            climb=rest=0;
        }

        static bool Ray(Vector3 from,Vector3 way,float length,out RaycastHit hit) =>
            Physics.Raycast(from,way,out hit,length,Physics.DefaultRaycastLayers,QueryTriggerInteraction.Ignore);

        // Only soil and rock. Treads, floors and hulls have their own ways, once the
        // step onto them is done.
        internal bool On()
        {
            var feet=body.position;
            if(!Ray(feet+Up*Step,-Up,Step+Drop,out var hit) || GroundBed.Terrain(hit.collider)) return true;
            // The next tread rises before the spring can catch up with the last.
            // Hand the stair to the capsule as soon as the boots reach its slope.
            return known && Mathf.Abs(rest)>.02f && !(Vector3.Dot(hit.normal,Up)<.999f && hit.collider.name=="Home shell");
        }

        // The mean height of the floor under both boots, over the feet, and how it
        // lies. A single stone or crack moves it by an eighth of its size. Ahead is how
        // much farther it feels along the way.
        bool Floor(Vector3 feet,float above,float below,Vector3 ahead,out float height,out Vector3 slope,out Vector3 face)
        {
            height=0;
            slope=face=Vector3.zero;
            var from=feet+Up*above;
            float more=ahead.magnitude, longer=Ring+more;
            var way=more>.001f ? ahead/more : body.forward;
            var aside=Vector3.Cross(Up,way);
            Vector3 Lies(in RaycastHit at) => -Vector3.ProjectOnPlane(at.normal,Up)/Mathf.Max(.4f,Vector3.Dot(at.normal,Up));
            bool centre=Ray(from,-Up,above+below,out var hit);
            Span<float> at=stackalloc float[Points];
            float sum=0;
            int found=0;
            if(centre) face=Lies(hit);
            for(int i=0;i<Points;i++)
            {
                var to=aside*(Round[i].x*Ring)+way*(Round[i].y*longer);
                float far=to.magnitude;
                at[i]=float.NaN;
                // A point beyond a wall would find the floor of somewhere else.
                if(Ray(from,to/far,far,out var wall)) { if(Vector3.Dot(wall.normal,Up)<.5f) continue; }
                if(!Ray(from+to,-Up,above+below,out var ground)) continue;
                at[i]=above-ground.distance;
                sum+=at[i];
                face+=Lies(ground);
                found++;
            }
            if(!centre && found<4) return false;
            face/=found+(centre ? 1 : 0);
            float rise=0;
            middle=centre ? above-hit.distance : sum/found;
            for(int i=0;i<Points;i++)
            {
                // What is missing lies level. Nothing counts as steeper than a bank.
                float h=float.IsNaN(at[i]) ? middle : Mathf.Clamp(at[i],middle-longer*1.6f,middle+longer*1.6f);
                rise+=h;
                slope+=aside*(Round[i].x*h*2/(Points*Ring))+way*(Round[i].y*h*2/(Points*longer));
            }
            float own=Mathf.Lerp(.3f,.1f,more/Feel);
            height=own*middle+(1-own)*rise/Points;
            return true;
        }

        // Body height that fits under the roof here and where the next quarter of
        // a second leads.
        internal float Room(Vector3 speed,float standing,bool soft,float least)
        {
            const float low=.86f, spare=.05f;
            float wide=soft ? .19f : Radius-.02f;
            var from=body.position+Up*low;
            float room=standing, lift=0;
            var way=speed.sqrMagnitude>.01f ? speed.normalized : Vector3.zero;
            float apart=Mathf.Clamp(.09f*speed.magnitude,.16f,.45f), rise=Vector3.Dot(grade,way);
            // A stair goes under its lintel by one tread after the other, and the boots
            // leave a tread only at its edge.
            const float Tread=.3f;
            if(!soft) rise=way!=Vector3.zero ? Flight(from,way,low) : 0;
            // The controller tries every step with the body lifted by a tread, so on a
            // stair the head needs that much more, or a lintel stops him dead.
            if(!soft && Mathf.Abs(rise)>.2f) lift=tread;
            // What stands in the way is no roof. He bows only where a bowed body gets through, or he
            // would curtsy to every cupboard and leaning pane he walks against. Along a wall he
            // goes where it leads him. A stair has treads in the way.
            if(!soft && lift==0 && way!=Vector3.zero && Barred(way,.6f,least,out var wall))
            {
                var along=Vector3.ProjectOnPlane(way,Vector3.ProjectOnPlane(wall.normal,Up).normalized);
                float share=along.magnitude;
                const float slides=.5f;
                way=share>.3f && !Barred(along/share,slides,least,out _) ? along/share : Vector3.zero;
                apart=Mathf.Min(apart*share,slides/3);
            }
            for(int i=0;i<4;i++)
            {
                if(i>0 && (way==Vector3.zero || Physics.SphereCast(from,.12f,way,out _,apart*i,Physics.DefaultRaycastLayers,QueryTriggerInteraction.Ignore))) break;
                // Going up or down the roof does the same.
                var at=from+way*(apart*i)+Up*Mathf.Clamp(rise*(soft ? apart*i : Mathf.Max(0,apart*i-Tread)),-.5f,.4f);
                // What only grazes his shoulder is a plate on the wall. Then the middle of him counts.
                bool Roof(float round,out RaycastHit hit) => Physics.SphereCast(at-Up*round,round,Up,out hit,standing-low+spare+lift,Physics.DefaultRaycastLayers,QueryTriggerInteraction.Ignore);
                if(Roof(wide,out var roof) && (soft || Vector3.Dot(roof.normal,Up)<-.5f || Roof(.6f*wide,out roof)))
                {
                    // A kerb can look like a stair down. Stop at a shelf ahead that
                    // even a crouched body cannot pass, before allowing for a tread.
                    float clearance=low+roof.distance;
                    if(!soft && i>0 && clearance<Lowest) break;
                    room=Mathf.Min(room,clearance-spare-lift);
                }
            }
            Stoops=!soft && lift==0 && room<standing;
            room=Mathf.Max(least,room);
            return room;
        }

        bool Barred(Vector3 way,float far,float least,out RaycastHit wall)
        {
            float slim=Radius-.06f;
            return Physics.CapsuleCast(body.position+Up*(tread+slim),body.position+Up*(least-slim),slim,way,out wall,far,Physics.DefaultRaycastLayers,QueryTriggerInteraction.Ignore);
        }

        // He stoops on a level floor. There a body that is lifted for a step meets the roof again.
        internal bool Stoops { get; private set; }

        // How a stair rises for each metre ahead. A wall is none, a ledge before a wall is none
        // either, and a table or a locker goes up by more than anybody can step.
        float Flight(Vector3 from,Vector3 way,float low)
        {
            const float reach=.5f, stand=.8f;
            float last=0;
            for(int i=1;i<=3;i++)
            {
                if(!Ray(from+way*(.05f+.15f*i),-Up,low+.6f,out var step)) return 0;
                float high=low-step.distance;
                if(Mathf.Abs(high-last)>tread+.06f) return 0;
                last=high;
            }
            var along=way*stand+Up*(last*stand/reach);
            return Ray(from,along.normalized,along.magnitude,out _) ? 0 : last/reach;
        }

        // What a slope leaves of the pace. Forty degrees up is slow and steady.
        internal float Pace(Vector3 way)
        {
            if(way==Vector3.zero) return 1;
            return Pace(Vector3.Dot(.6f*grade+.4f*bank,way.normalized));
        }

        internal static float Pace(float rise)
        {
            return rise>0 ? 1/(1+.35f*rise+1.05f*rise*rise) : 1/(1+.45f*rise*rise);
        }

        // Speed that went into a wall is gone, and the rest stays.
        internal Vector3 Kept(Vector3 speed)
        {
            foreach(var wall in (ReadOnlySpan<Vector3>)stackalloc[]{first,second})
            {
                float into=-Vector3.Dot(speed,wall);
                if(wall==Vector3.zero || into<=0) continue;
                float pace=speed.magnitude;
                speed+=wall*into;
                if(speed.sqrMagnitude>1e-6f) speed*=Glance(into/pace,speed.magnitude/pace);
            }
            return speed;
        }

        // Whoever meets a wall at a sharp angle turns along it with the pace he had.
        static float Glance(float into,float along) => Mathf.Lerp(1/Mathf.Max(.1f,along),1,Mathf.SmoothStep(0,1,Mathf.InverseLerp(.35f,.8f,into)));

        // A capsule already touching an overhang can miss the bank on its
        // next sweep. Stop at the bank while the boot rays still have a floor.
        // Leave room to step up, to walk under a roof and to back out.
        bool IntoBank(Vector3 start,Vector3 end)
        {
            var p=game.Rotation*end;
            double east=game.Latitude*OceanWorld.Radius, north=game.SurfaceAngle*OceanWorld.Radius;
            float y=game.Local.Position.y+p.y;
            var was=game.Rotation*start;
            // A lip can catch the helmet while there is air at the boots.
            float head=y+Height-.2f;
            if(GroundLedger.Gap(east+p.x,head,north+p.z) is float room && room<.12f &&
                room<(GroundLedger.Gap(east+was.x,head,north+was.z) ?? .12f)) return true;
            if(GroundLedger.Gap(east+p.x,y+.05f,north+p.z) is not float gap || gap>=0 ||
                GroundLedger.Gap(east+p.x,y+Step,north+p.z) is not <0) return false;
            return gap<(GroundLedger.Gap(east+was.x,y+.05f,north+was.z) ?? 0);
        }

        internal CollisionFlags Move(Vector3 step,float dy,bool supported,float gravity,float dt)
        {
            var flags=CollisionFlags.None;
            var feet=body.position-Up*Skin;
            first=second=Vector3.zero;
            if(supported) Steep(ref step,gravity,dt);
            else { slide=Vector3.zero; Slipping=false; }
            float lift=supported ? Step : Tuck;
            var start=feet;
            feet+=Aside(feet,lift,dt);
            var from=feet;
            if(Slide(ref feet,step,lift)) flags|=CollisionFlags.Sides;
            if(feet!=start && IntoBank(start,feet))
            {
                first=(start-feet).normalized;
                feet=from=start;
                flags|=CollisionFlags.Sides;
            }
            float went=(feet-from).magnitude;
            if(supported)
            {
                var ahead=went>.0001f ? (feet-from)*(Feel/went*Mathf.InverseLerp(.3f,2.2f,went/dt)) : Vector3.zero;
                if(Floor(feet,Step,Drop,ahead,out float height,out var slope,out var face))
                {
                    float follow=known ? 1-Mathf.Exp(-(went/.12f+dt/.1f)) : 1;
                    grade=Vector3.Lerp(grade,slope,follow);
                    bank=Vector3.Lerp(bank,face,follow);
                    known=true;
                    // The body goes with the slope and takes in lumps as knees do, a damped
                    // spring without a jolt. The faster he is, the stiffer they are. A floor
                    // that is poured or cut away under him moves him as gently as a lift.
                    float along=Vector3.Dot(grade,feet-from), lifts=along/dt, stiff=10+2.5f*went/dt, left=Mathf.Exp(-stiff*dt);
                    float off=along-height, drift=climb-lifts, k=drift+stiff*off;
                    float raised=height+(off+k*dt)*left;
                    feet+=Up*raised;
                    rest=middle-raised;
                    climb=lifts+(drift-stiff*k*dt)*left;
                    flags|=CollisionFlags.Below;
                }
                else feet+=Up*dy;
            }
            else if(dy>0)
            {
                climb=0;
                float reach=Height-Radius;
                if(Physics.SphereCast(feet+Up*reach,Radius-Hard,Up,out var roof,dy+Hard,Physics.DefaultRaycastLayers,QueryTriggerInteraction.Ignore) &&
                    Vector3.Dot(roof.normal,Up)<-.3f)
                {
                    dy=Mathf.Max(0,roof.distance-Hard);
                    flags|=CollisionFlags.Above;
                }
                feet+=Up*dy;
            }
            else if(Floor(feet,.3f,-dy+.002f,Vector3.zero,out float ground,out var lie,out var under) && ground>=dy-.002f)
            {
                feet+=Up*Mathf.Clamp(ground,dy,.03f);
                grade=lie;
                bank=under;
                climb=0;
                known=true;
                flags|=CollisionFlags.Below;
            }
            else
            {
                known=false;
                feet+=Up*dy;
            }
            body.position=feet+Up*Skin;
            return flags;
        }

        // The eyes lead the body, especially when crouching. Check the final
        // pose after sway and landing lag. First find headroom above the chest,
        // then let the pilot lean forward only as far as the near plane fits.
        internal void ClearView(Camera eyes)
        {
            var eye=eyes.transform;
            float near=eyes.nearClipPlane;
            float half=near*Mathf.Tan(eyes.fieldOfView*Mathf.Deg2Rad*.5f);
            float radius=Mathf.Max(.13f,Mathf.Sqrt(near*near+half*half*(1+eyes.aspect*eyes.aspect)));
            var chest=body.position+Up*.8f;
            // A save can start against the wall. A sweep from inside misses
            // that face, so start lower if the chest is already touching it.
            if(Physics.CheckSphere(chest,radius,Physics.DefaultRaycastLayers,QueryTriggerInteraction.Ignore))
                chest-=Up*.25f;
            var offset=eye.position-chest;
            float rise=Vector3.Dot(offset,Up);
            var lean=offset-Up*rise;
            Vector3 Reach(Vector3 from,Vector3 way,float length)
            {
                if(length>0 && Physics.SphereCast(from,radius,way,out var hit,length+Skin,
                    Physics.DefaultRaycastLayers,QueryTriggerInteraction.Ignore))
                    length=Mathf.Max(0,hit.distance-Skin);
                return from+way*length;
            }
            var head=Reach(chest,Up,rise);
            eye.position=Reach(head,lean.normalized,lean.magnitude);
        }

        // A bank that nobody could stand on. He slides down it and can still jump
        // off. What a person can stand on never moves him.
        void Steep(ref Vector3 step,float gravity,float dt)
        {
            float steep=Mathf.Min(grade.magnitude,1.1f*bank.magnitude);
            Slipping=known && steep>(Slipping ? Rest : Lose);
            if(steep>Easy && known)
            {
                var up=grade.normalized;
                float into=Vector3.Dot(step,up);
                if(into>0) step-=up*(into*Mathf.InverseLerp(Hold,Lose,steep));
                // Every step on a bank gives a little, so a runner drifts back to its foot.
                step-=up*(.4f*step.magnitude*Mathf.InverseLerp(Easy,Lose,steep));
            }
            if(Slipping)
            {
                float cos=1/Mathf.Sqrt(1+steep*steep);
                slide=Vector3.ClampMagnitude(slide-grade.normalized*(gravity*cos*(steep-.6f)*cos*dt),3.5f);
                step+=slide*dt;
            }
            else slide=Vector3.MoveTowards(slide,Vector3.zero,8*dt);
        }

        // A hand's breadth from the wall the body gives way, and the more the
        // nearer. Also frees him where the wall has moved into him.
        Vector3 Aside(Vector3 feet,float lift,float dt)
        {
            var push=Vector3.zero;
            float reach=Radius+Soft, high=Height-.22f, low=lift+.12f;
            for(int k=0;k<3;k++)
            {
                var from=feet+Up*Mathf.Lerp(low,high,k*.5f);
                for(int i=0;i<Points;i++)
                {
                    var way=body.right*Round[i].x+body.forward*Round[i].y;
                    if(!Ray(from,way,reach,out var wall)) continue;
                    var face=Vector3.ProjectOnPlane(wall.normal,Up);
                    if(face.sqrMagnitude<.16f) continue;
                    face.Normalize();
                    push+=face*((reach-wall.distance)*Mathf.Max(0,-Vector3.Dot(way,face)));
                }
            }
            push=Vector3.ClampMagnitude(push*(1-Mathf.Exp(-7*dt)),1.6f*dt);
            return push.sqrMagnitude<1e-10f || Ray(feet+Up*.9f,push.normalized,push.magnitude+Radius*.6f,out _) ? Vector3.zero : push;
        }

        // Along walls and round corners. Every face counts as upright here, since
        // the floor carries him and a wall that leans must not lift or press him.
        bool Slide(ref Vector3 feet,Vector3 step,float lift)
        {
            bool met=false;
            float radius=Radius-Hard;
            var start=feet;
            for(int i=0;i<4 && step.sqrMagnitude>1e-10f;i++)
            {
                float length=step.magnitude;
                var way=step/length;
                if(!Physics.CapsuleCast(feet+Up*(lift+radius),feet+Up*(Height-radius),radius,way,out var wall,length+Skin,
                    Physics.DefaultRaycastLayers,QueryTriggerInteraction.Ignore)) { feet+=step; break; }
                float free=Mathf.Clamp(wall.distance-Skin,0,length);
                feet+=way*free;
                step=way*(length-free);
                var face=Vector3.ProjectOnPlane(wall.normal,Up);
                face=face.sqrMagnitude>.02f ? face.normalized : -way;
                float into=-Vector3.Dot(way,face);
                if(into<=.001f) { feet+=step; break; }
                met=true;
                if(first==Vector3.zero) first=face; else second=face;
                var along=way+face*into;
                step=along*((length-free)*Glance(into,along.magnitude));
                // Between two walls that close in there is no way on.
                if(second!=Vector3.zero && Vector3.Dot(step,first)<-1e-5f) break;
            }
            // A capsule that starts in a wall does not feel it. The middle of the
            // body never goes through one.
            var gone=feet-start;
            if(gone.sqrMagnitude>1e-10f && Ray(start+Up*Mathf.Lerp(lift,Height,.4f),gone.normalized,gone.magnitude+.08f,out var solid) &&
                Vector3.Dot(solid.normal,Up)<.6f)
            {
                feet=start+gone.normalized*Mathf.Max(0,solid.distance-.09f);
                met=true;
                if(first==Vector3.zero) first=Vector3.ProjectOnPlane(solid.normal,Up).normalized;
            }
            return met;
        }
    }
}
