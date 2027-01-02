using System;
using System.Collections.Generic;
using Unity.Mathematics;
using UnityEngine;
using static Heliopause.OceanWorld;

namespace Heliopause
{
    // What the hands do with the earth mover, frame by frame.
    sealed partial class GroundTool
    {
        // A mound stands on ground that lies no deeper than this below its crest.
        const float Skirt=4;
        // Half width of a passage, and how far in front of the boots it is cut.
        const float Way=1, Ahead=2.3f;

        // One stroke in the making. It leads from the first point to the last,
        // and closes when the hand has left that line.
        sealed class Track
        {
            internal GroundKind kind;
            internal GroundForm form;
            internal Matter only;
            internal float radius, crest, since, pour;
            internal float foot;        // Of a mound, below its crest
            internal float lie;         // Rise over run where the hand is, of a ramp or a slope
            internal double3 from, good, now, pushed, origin;
            internal bool on;
            readonly List<double3> path=new();

            internal void Start(GroundKind kind,GroundForm form,float radius,float crest,double3 at,Matter only=Matter.Air)
            {
                this.only=only;
                (this.kind,this.form,this.radius,this.crest)=(kind,form,radius,crest);
                on=true;
                From(at);
            }

            internal void From(double3 at)
            {
                origin=from=good=now=at;
                pushed=double.MaxValue;
                foot=lie=pour=0;
                since=Time.time;
                path.Clear();
            }

            internal bool Is(GroundKind kind,GroundForm form,float radius) => on && this.kind==kind && this.form==form && Mathf.Abs(this.radius-radius)<.01f;
            // A level fill can cost more than the canister holds. Show its
            // brush and stream, but open the terrain only once the host pays.
            internal bool Preview => kind!=GroundKind.Fill || form!=GroundForm.Pad;
            internal float Length => (float)math.distance(from,now);

            // Rise advances the start of a mound before its first mesh lands.
            internal double3 Previous => pushed.x<1e300?pushed:origin;

            // Whether everything since the first point still lies on one line.
            internal bool Straight(float slack)
            {
                var way=now-from;
                double whole=math.lengthsq(way);
                foreach(var p in path)
                {
                    var q=p-from;
                    if(math.lengthsq(q-way*(whole>1e-8?math.saturate(math.dot(q,way)/whole):0))>slack*slack) return false;
                }
                path.Add(now);
                return true;
            }

            internal GroundChange Record(double3 to,uint time)
            {
                var run=(float3)(to-from);
                float far=math.length(run.xz);
                // A stationary level brush has no horizontal line to interpolate
                // along. Record the height reached, not the one it started at.
                var start=from;
                if(far<.015f && (kind==GroundKind.Dig && form==GroundForm.Plane || kind==GroundKind.Fill && form==GroundForm.Pad))
                {
                    start.y=to.y;
                    run.y=0;
                }
                return new(kind,form,start,run,kind==GroundKind.Fill && form!=GroundForm.Lump?foot/math.tan(GroundField.Heap):radius,
                    kind==GroundKind.Dig && (form==GroundForm.Ramp || form==GroundForm.Plane && lie!=0)?
                        GroundField.Slanted(far>(form==GroundForm.Ramp?.5f:.1f)?run.y/far:lie):crest,time,only:only);
            }
        }

        double3 Planet(Vector3 p)
        {
            var r=game.Rotation*p;
            return new double3(game.Latitude*OceanWorld.Radius+r.x,game.Local.Position.y+(double)r.y,game.SurfaceAngle*OceanWorld.Radius+r.z);
        }

        internal Vector3 Seen(double3 p) => Scene(p);
        // Every frame, also when the pilot is lost and Tick rests, so that no loop hangs.
        internal void Listen(float dt)
        {
            stream.Listen(this,dt);
            can.Tick(FillingOil && dipped==Time.frameCount,dt);
        }
        Vector3 Scene(double3 p) => Quaternion.Inverse(game.Rotation)*new Vector3((float)(p.x-game.Latitude*OceanWorld.Radius),
            (float)(p.y-game.Local.Position.y),(float)Math.IEEERemainder(p.z-game.SurfaceAngle*OceanWorld.Radius,2*Math.PI*OceanWorld.Radius));

        // The nearest ground along a line. Hulls, crates and pilots are none.
        bool Cast(Vector3 from,Vector3 way,float reach,out RaycastHit hit)
        {
            int n=Physics.RaycastNonAlloc(from,way,hits,reach,Physics.DefaultRaycastLayers,QueryTriggerInteraction.Ignore), best=-1;
            for(int i=0;i<n;i++)
                if((best<0 || hits[i].distance<hits[best].distance) && GroundBed.Terrain(hits[i].collider)) best=i;
            hit=best<0?default:hits[best];
            return best>=0;
        }

        // Ground height under a place, or nothing within reach of the brush.
        bool Bed(double3 at,float above,float below,out double y)
        {
            bool found=Cast(Scene(at+new double3(0,above,0)),Quaternion.Inverse(game.Rotation)*Vector3.down,above+below,out var hit);
            y=found?Planet(hit.point).y:0;
            return found;
        }

        // Where the last passage ended and how its floor lay there.
        double3 tail=double.MaxValue;
        float lay;
        bool aimed, bound, plane, fillRefused, blocked, bare;
        GroundChange? refusedDig;
        PadSurvey grading;
        double3? flag;
        Vector3 aim;                // Where the sight line meets the ground, in the scene
        double3 spotAt;             // The same place on the planet
        float3 up;                  // The way out of the ground there
        float distance, grade, rest;
        double3 level;              // A point of the plane that is being drawn
        float3 tilt;                // and its normal
        float hard;                 // Share of rock under the nozzle
        float4 stuff=new(1,0,0,0);  // What it is, for the stream and its sound
        float push, bite;

        bool ironFace;

        internal const float CoolTime=2, BasicLimit=8.5f;
        float cutSeconds, cooling;
        float CutLimit => game.Pack.HeldFit==ClawFit.Upgraded?12.75f:BasicLimit;
        internal float HeatGlow => cooling>0 ? Mathf.SmoothStep(0,1,cooling/CoolTime) :
            Mathf.SmoothStep(0,1,1-(CutLimit-cutSeconds)/1.5f);

        // Only a sustained round ground cut heats the lip of the nose. Keep the time
        // across brief gaps in terrain contact while the trigger stays down.
        void Heat(bool held,float dt)
        {
            if(cooling>0)
            {
                cooling=Mathf.Max(0,cooling-dt);
                if(cooling<.0001f) cooling=0;
                return;
            }
            if(!held || Levels || mining.Aimed || CuttingTree) cutSeconds=0;
            else if(Doing==Work.Take && !blocked)
            {
                cutSeconds+=dt;
                if(cutSeconds+.0001f<CutLimit) return;
                cutSeconds=0;
                cooling=CoolTime;
                stream.Vent();
            }
        }

        internal Vector3 Contact => aim;
        internal double3 CutPoint => Planet(aim);
        internal Vector3 Outward => Quaternion.Inverse(game.Rotation)*(Vector3)up;
        internal float Hard => hard;
        internal float4 Stuff => stuff;
        internal GroundStream Stream => stream;

        Work flowing;
        int flowed=-1;
        internal Work Flow => flowed==Time.frameCount && !game.InOrbit?flowing:Work.None;
        // For the others. Tick rests while the pilot is lost, and then nothing flows.
        // The level is where the canister is going, because each onlooker smooths it.
        internal CrewHose.Record Told
        {
            get
            {
                float level=Mathf.Clamp01(Held/Full);
                if(FillingOil && dipped==Time.frameCount && !game.InOrbit && !game.Paused)
                    return new CrewHose.Record { Oil=true,At=new Place(World,sip.x,sip.z,sip.y),Outward=game.Rotation*SipUp,Level=level };
                if(Flow==Work.None) return new CrewHose.Record { Level=level };
                double top=Planet(aim).y;
                return new CrewHose.Record { Doing=flowing,At=new Place(World,spotAt.x,spotAt.z,top),Outward=(Vector3)up,Brush=Brush,Level=level,
                    Drop=Mathf.Clamp((float)(top-spotAt.y),0,CrewHose.Record.Block),Load=stream.Load };
            }
        }

        static readonly Unity.Profiling.ProfilerMarker Cost=new("Heliopause.EarthMover");
        float oilTime;
        int dipped=-1;
        internal bool FillOilOffered { get; private set; }
        internal bool FellOffered { get; private set; }
        internal bool FillingOil { get; private set; }
        // Where the intake of the canister lies in the oil.
        double3 sip;
        internal Vector3 Sip => Scene(sip);
        internal Vector3 SipUp { get; private set; }

        bool Dip(Hands hands,float dt)
        {
            var pack=game.Pack;
            if(pack.Held!=Inventory.Tool.Canister || game.Tools.Current!=Inventory.Tool.Canister ||
                !game.Outside || !Inventory.OnFoot(game) || pack.Open || game.Paused || game.InOrbit ||
                game.Exterior || game.Walk?.Floating==true || hands==null) return false;
            int slot=pack.CanisterSlot;
            if(slot<0) return false;
            ref var can=ref pack.Store.Slots[slot];
            var eye=game.eyes.transform;
            if(!Physics.Raycast(eye.position,eye.forward,out var hit,6,Physics.DefaultRaycastLayers,QueryTriggerInteraction.Ignore)
                || !GroundBed.Terrain(hit.collider) || hit.collider.name=="Fractured basalt") return false;
            var point=sip=Planet(hit.point);
            SipUp=hit.normal;
            var drill=game.Drill;
            var vent=drill.Seep(World,point.x,point.z);
            if(!Drilling.Wet(vent) || (game.Rotation*hit.normal).y<=.78f)
            {
                if(can.Charge<ItemStack.OilCapacity && vent.z>0 && vent.x*vent.x+vent.y*vent.y<36)
                    TreePrompt="Aim further in";
                return false;
            }
            if(hit.distance>2.5f)
            {
                if(can.Charge<ItemStack.OilCapacity) TreePrompt="Approach the seep";
                return false;
            }
            if(can.Charge>=ItemStack.OilCapacity)
            {
                TreePrompt="Canister full";
                return false;
            }
            FillOilOffered=true;
            TreePrompt=hands.OnPad?"Hold Click   Fill canister":"Hold Left click   Fill canister";
            if(!hands.Held(Act.Click)) return false;
            // Half-litre strokes keep pack revisions and crew reports off the frame clock.
            oilTime+=dt;
            var asked=game.Crew is { Active:true, IsHost:false } crew?crew.Get<CrewWells>():null;
            if(asked!=null)
            {
                if(asked.Refusal is string why) Hint(why);
                // What he holds while an answer is on its way goes into the next request.
                oilTime=Mathf.Min(oilTime,CrewWells.Most*.1f);
            }
            int strokes=(int)(oilTime*10+1e-3f);
            if(strokes<(asked!=null?2:1)) return true;
            if(asked!=null)
            {
                if(asked.Fill(slot,strokes,point.x,point.z)) oilTime=Mathf.Max(0,oilTime-strokes*.1f);
                return asked.Dipping!=0;
            }
            oilTime=Mathf.Max(0,oilTime-strokes*.1f);
            if(drill.Store.Fill(drill.Vent(World,point.x,point.z),strokes*Drilling.Dip,ref can)==0) return false;
            pack.Store.Revision++;
            if(can.Charge<ItemStack.OilCapacity) return true;
            FillOilOffered=false;
            TreePrompt="Canister full";
            return false;
        }

        internal void Tick(Hands hands,float dt)
        {
            using var _=Cost.Auto();
            TreePrompt=null;
            FillOilOffered=FellOffered=false;
            FillingOil=!(Tripod?.PourTime>0) && Dip(hands,dt);
            dipped=Time.frameCount;
            if(!FillingOil) oilTime=0;
            GroundJudge.Tick();
            if(Tripod!=null)
            {
                if(!Tripod.Remote && !Tripod.InPack)
                {
                    Tripod.Dispose();
                    Tripod=null;
                }
                else
                {
                    Tripod.Tick(dt);
                    Tripod.Draw();
                }
            }
            stream.Ready();
            // Consume the published step before Hand queues another on this frame.
            stream.Surface(this);
            if(world!=World)
            {
                world=World;
                cutting=null;
                Forget();
            }
            PumpTick(hands,dt);
            bool free=Free;
            if(!free) cutting=null;
            if(!free) { plane=bound=false; grading=null; Close(dig); Close(fill); }
            Doing=Work.None;
            blocked=bare=oreTooClose=false;
            // The first sight line needs a whole plot. Spread its lattice
            // samples over the walk up to the cut, before the hose is out.
            if(free || game.Outside && Inventory.OnFoot(game) && !game.InOrbit && !game.Paused && game.Walk?.Floating!=true)
            {
                var feet=game.Rotation*game.transform.position;
                GroundLedger.Warm(game.Latitude*OceanWorld.Radius+feet.x,game.SurfaceAngle*OceanWorld.Radius+feet.z);
            }
            aimed=mining.Aimed=false;
            bool heldDig=free && hands?.Held(Act.Dig)==true;
            if(!heldDig || Levels || surveyed!=World) uncovering=Matter.Air;
            if(!heldDig)
            {
                tried.Clear();
                refusedDig=null;
                locked=mining.Spent=mining.Active=false;
                advance=false;
                bends.Clear();
                sweep=0;
            }
            if(free)
            {
                Settings(hands,dt);
                FloraTrunk tree=null;
                if(locked)
                {
                    aimed=!Levels && FollowOre(game.eyes.transform);
                    ironFace=aimed && mining.Ore==Matter.Iron;
                }
                else Look(dt,heldDig,hands?.Held(Act.Pour)==true && !heldDig,out tree);
                mining.Spent=locked && !mining.Aimed;
                bool take=heldDig && cooling<=0, give=!heldDig && hands?.Held(Act.Pour)==true;
                // Release the beam immediately. Only the unfinished chip stays, and
                // only while the ordinary sight line still reaches the same face.
                if(!locked && mining.Progress>0 && (give || !mining.Aimed || mining.Ore!=chipOre ||
                    (mining.Point-Scene(anchor)).sqrMagnitude>.14f*.14f ||
                    !Hands.CanResume(mining.Progress*Beat,lastChip))) mining.Progress=0;
                if(mining.Aimed && !heldDig && !give) TreePrompt="Hold click   Dig";
                if(CutTree(tree,take,hands,dt)) take=false;
                if(!take || blocked) { plane=bound=false; grading=null; }
                if(!take) hollowed=false;
                if(!take && !give || blocked)
                {
                    Close(dig);
                    Close(fill);
                    // The host answers a guest only when it judges the stroke, so he cannot wait for it.
                    if(!take && !give && (GroundLog.Guest || owed.Count==0)) fillRefused=false;
                }
                else if(give) Give(dt);
                else if(locked) Mine(dt);
                else if(game.AtEarth && Hollow(dt)) { }
                else if(Levels && (bound || !plane && Passage(hands))) Bore(dt);
                else if(Levels) Even(dt);
                else Mine(dt);
                if(Doing==Work.None && (take || give) && !aimed && !mining.Spent)
                {
                    if(take && oreTooClose) Hint("Too close. Step back to dig");
                    else Hint(bare?"Solid rock. Aim at the soil beside it":blocked?"The tool is blocked":"Too far away");
                }
            }
            Heat(heldDig,dt);
            if(Doing!=Work.Take || !mining.Aimed) mining.Active=false;
            if(mining.Active)
            {
                lastChip=Time.time;
                chipOre=mining.Ore;
            }
            else if(!free || heldDig) mining.Progress=0;
            if(!free || hands?.Held(Act.Dig)!=true && hands?.Held(Act.Pour)!=true) GroundLog.Network?.LetGo();
            Hand();
            Lift(dt);
            float held=Held;
            seen=Mathf.Lerp(seen,Mathf.Clamp(held,0,Full),1-Mathf.Exp(-6*dt));
            Mark(free,hands);
            Lamp(free);
            // A full canister still lets the pilot excavate, but takes no more soil.
            var contact=blocked || Doing==Work.Take && mining.Aimed ? Work.None : Doing;
            bool spill=contact==Work.Take && hopper>=Full;
            flowing=spill?Work.None:contact;
            flowed=Time.frameCount;
            var eye=game.eyes.transform;
            var nozzle=game.Tools.Nozzle;
            stream.Tick(new GroundStream.Source { Doing=contact,Spill=spill,IronFace=ironFace,Contact=aim,Outward=Outward,Brush=Brush,Level=Level,Stuff=stuff,
                Mouth=nozzle?nozzle.position:eye.position+eye.forward*.6f-eye.up*.25f,Way=nozzle?nozzle.forward:eye.forward },this,blocked,dt);
        }

        // With what is still on its way through the hose.
        float Held
        {
            get
            {
                float sum=hopper+moved;
                foreach(var one in owed) sum+=one.volume;
                return sum;
            }
        }

        internal void Interrupted()
        {
            // Drop previews, but keep the contact and block for each receipt.
            Forget(keepStrokes:true);
            if(world>=0) GroundLedger.Show(world,shown);
        }

        // Only the missing tail of the old line is lost. New strokes
        // may already be waiting behind it when this message arrives.
        internal void ResumeStrokes(uint seen,uint interrupted) =>
            owed.RemoveAll(one=>one.request>seen && one.request<=interrupted);

        void Forget(bool keepStrokes=false)
        {
            locked=false;
            if(!keepStrokes) cutSeconds=cooling=0;
            tried.Clear();
            refusedDig=null;
            surveyed=-1;
            mining.Active=mining.Spent=false;
            advance=false;
            mining.Progress=0;
            dig.on=fill.on=false;
            bite=0;
            tail=double.MaxValue;
            asked.Clear();
            if(!keepStrokes) { owed.Clear(); receiptContact=null; }
            shown.Clear();
            moved=0;
        }

        void Settings(Hands hands,float dt)
        {
            if(hands==null) return;
            float wheel=hands.ToolScroll;
            spun=Mathf.Abs(wheel)<.01f?Mathf.MoveTowards(spun,0,dt*2):spun+Mathf.Clamp(wheel,-1,1);
            int step=(hands.Down(Act.Wider)?1:0)-(hands.Down(Act.Narrower)?1:0);
            if(Mathf.Abs(spun)>=.9f) { step+=spun>0?1:-1; spun=0; }
            if(step!=0) Brush=Mathf.Round(Mathf.Clamp(Brush+.1f*step,Least,Most)*10)*.1f;
            if(!hands.Down(Act.Even)) return;
            Levels=!Levels;
            plane=bound=false;
            grading=null;
            Close(dig);
            Close(fill);
            game.SwitchSound(Levels);
        }

        // Looking down can put the wearer's controller between eye, nozzle
        // and cut. As in ClearSpan, keep every other obstacle behind it.
        bool ToolRay(Vector3 from,Vector3 way,float reach,out RaycastHit hit)
        {
            if(!Physics.Raycast(from,way,out hit,reach,Physics.DefaultRaycastLayers,QueryTriggerInteraction.Ignore)) return false;
            if(!pilot) pilot=game.GetComponent<CharacterController>();
            if(hit.collider!=pilot) return true;
            int n=Physics.RaycastNonAlloc(from,way,hits,reach,Physics.DefaultRaycastLayers,QueryTriggerInteraction.Ignore);
            var candidates=hits;
            if(n==hits.Length)
            {
                candidates=Physics.RaycastAll(from,way,reach,Physics.DefaultRaycastLayers,QueryTriggerInteraction.Ignore);
                n=candidates.Length;
            }
            int best=-1;
            for(int i=0;i<n;i++)
                if(candidates[i].collider!=pilot && (best<0 || candidates[i].distance<candidates[best].distance)) best=i;
            hit=best<0?default:candidates[best];
            return best>=0;
        }

        bool Obstacle(Vector3 from,Vector3 to) =>
            ToolRay(from,to-from,Vector3.Distance(from,to),out var hit) && !GroundBed.Terrain(hit.collider);

        internal string TreePrompt { get; private set; }
        bool treeStroke;
        (int x,int z)? cutting;
        const float FellTime=1.5f;
        float cutTime,lastCut,lastChip;
        Matter chipOre;
        internal float TreeProgress => cutting.HasValue ? cutTime/FellTime : 0;
        internal float DigProgress => cutting.HasValue ? TreeProgress : mining.Progress;
        int cutFrame;
        // Progress outlives a brief release, the cut itself does not.
        internal bool CuttingTree => cutting.HasValue && cutFrame==Time.frameCount;

        // A cut belongs to one root, even across a brief release. Sweeping a dig past a trunk
        // cannot start a cut, and a falling tree cannot uncover a new dig.
        bool CutTree(FloraTrunk tree,bool take,Hands hands,float dt)
        {
            if(!take)
            {
                if(!tree || cutting!=(tree.x,tree.z) || !Hands.CanResume(cutTime,lastCut)) cutting=null;
                if(hands!=null)
                {
                    treeStroke=false;
                    FellOffered=tree;
                    if(tree) TreePrompt="Hold click   Fell this tree";
                }
                return false;
            }
            if(!treeStroke)
            {
                if(!tree || !hands.Down(Act.Dig)) return false;
                treeStroke=true;
                if(cutting!=(tree.x,tree.z)) cutTime=0;
                cutting=(tree.x,tree.z);
            }
            else if(!tree || cutting!=(tree.x,tree.z) || cutFrame!=Time.frameCount-1)
            {
                cutting=null;
                return true;
            }
            cutFrame=Time.frameCount;
            lastCut=Time.time;
            cutTime+=dt;
            if(cutTime>=FellTime)
            {
                cutting=null;
                var away=tree.transform.parent.InverseTransformDirection(tree.transform.position-game.eyes.transform.position);
                away.y=0;
                // Push low on the trunk so the butt slides clear of the site.
                if(away.sqrMagnitude>.001f) tree.field.Fell(tree,away.normalized,5.5f,.45f);
            }
            return true;
        }

        static bool ClearTo(Vector3 from,Vector3 to,Collider tree) =>
            !Physics.Linecast(from,to,out var hit,Physics.DefaultRaycastLayers,QueryTriggerInteraction.Ignore) || hit.collider==tree;

        // Use Look's clear, in-range contact. For buried ore the first bite
        // must cover the marked column, even when the floor has moved.
        internal bool CanDigAt(double east,double north) =>
            aimed && !Levels && !mining.Aimed && !mining.Spent &&
            (Scene(spotAt)-Scene(new double3(east,spotAt.y,north))).sqrMagnitude<=Brush*Brush;

        internal bool BeyondReach(double east,double north)
        {
            var mark=Scene(new double3(east,OceanWorld.Height(east,north),north));
            return (mark-game.eyes.transform.position).sqrMagnitude>Range*Range;
        }

        // Five lines instead of one, or a single facet would turn the nozzle.
        void Look(float dt,bool heldDig,bool handsPour,out FloraTrunk tree)
        {
            tree=null;
            var eye=game.eyes.transform;
            // Bed and Lift need the terrain behind other colliders. The hand
            // needs an open sight line and an unblocked path from the tool.
            bool hitSomething=ToolRay(eye.position,eye.forward,Range,out var hit);
            blocked=hitSomething && !GroundBed.Terrain(hit.collider);
            var nozzle=game.Tools.Nozzle;
            if(blocked && hit.distance<=3 && nozzle && hit.collider.TryGetComponent<FloraTrunk>(out var trunk) &&
                trunk.field.CanCut(trunk) && ClearTo(eye.position,nozzle.position,hit.collider) && ClearTo(nozzle.position,hit.point,hit.collider))
                tree=trunk;
            if(!blocked && !Levels)
            {
                var ore=hitSomething?Face(hit,out centre,out surfaceBlock):Matter.Air;
                if(ore>=Matter.Quartz)
                {
                    if(Route(eye,hit,out var bend)) Target(hit,ore,bend);
                    // A sharp inside corner can pinch the returning lump at
                    // the crosshair. Try the exposed face beside it first.
                    else blocked=!TargetEdge(eye,heldDig,ref hit,ore);
                }
                else if(!handsPour && (MarkedBlock(eye,ref hit) || TargetEdge(eye,heldDig,ref hit))) hitSomething=true;
                else if(game.weather.Islands.NearBlock(eye.position,eye.forward,out var near))
                {
                    // An unreachable off-axis block cannot veto a clear soil cut.
                    ore=Face(near,out centre,out surfaceBlock);
                    if(ore>=Matter.Quartz && Route(eye,near,out var bend))
                    {
                        hitSomething=true;
                        hit=near;
                        Target(hit,ore,bend);
                    }
                }
            }
            if(hitSomething && !blocked && !mining.Aimed && nozzle)
                blocked=Obstacle(eye.position,nozzle.position) || Obstacle(nozzle.position,hit.point);
            // A great rock is no part of the ground: nothing comes out of it, and the
            // ledger that keeps poured earth knows only air there.
            bare=hitSomething && !blocked && !mining.Aimed && game.weather.Islands.Crags.Owns(hit.collider);
            blocked|=bare;
            aimed=hitSomething && !blocked;
            // Shards puts the visible ore in UV0. The stroke and its yield still
            // belong to the foot of the block, which can be covered in soil.
            ironFace=aimed && GroundStream.Iron(hit);
            if(!aimed) { mining.Active=false; return; }
            var sum=hit.normal;
            float wide=Mathf.Clamp(Brush*.6f,.15f,.7f);
            for(int i=0;i<4;i++)
            {
                var off=(i<2?eye.right:eye.up)*((i&1)==0?wide:-wide);
                if(Cast(eye.position+off,eye.forward,hit.distance+2*Brush,out var side) && side.distance>hit.distance-2*Brush) sum+=side.normal;
            }
            var way=(float3)(game.Rotation*sum.normalized);
            var place=Planet(hit.point);
            // A block that stands out of the ground is the tip of a vein, and the tool takes it from the
            // foot: the ground under it gives the ore, and the block comes down with it.
            if(mining.Aimed || ironFace || Levels || handsPour)
            {
                var within=place+(double3)(float3)(game.Rotation*eye.forward)*.2;
                float foot=GroundLedger.Floor(within.x,(float)within.y,within.z,GroundLedger.Top(within.x,within.z,IntactHeight(within.x,within.z)));
                if(place.y-foot is >.12 and <4)
                {
                    place.y=foot;
                    way=new float3(0,1,0);
                }
            }
            up=math.normalizesafe(math.distance(place,spotAt)>Brush+.6f?way:math.lerp(up,way,1-Mathf.Exp(-11*dt)),new float3(0,1,0));
            spotAt=place;
            aim=hit.point;
            distance=hit.distance;
            FaceLayer=GroundLedger.LayerAt(World,place.x,place.y-.1,place.z,Layers);
            hard=Mathf.MoveTowards(hard,FaceLayer==Layer.Soil?0:1,dt*4);
            stuff=math.lerp(stuff,GroundLedger.Stuff(World,place.x,place.y-.1,place.z),1-Mathf.Exp(-9*dt));
        }

        // Bring the middle of the brush over the place that the pilot aims at and
        // press it on. A stroke that moves on digs less deep.
        static void Press(ref double3 now,double3 at,float3 outward,float reach,float speed,float most,float wide,float dt)
        {
            var off=(float3)(now-at);
            float along=math.dot(off,outward);
            var aside=off-outward*along;
            float depth=math.clamp(reach-along,0,most);
            depth=math.clamp(depth+speed*dt-depth*math.min(1,math.length(aside)/(1.2f*wide)),0,most);
            now=at+outward*(reach-depth)+aside*Mathf.Exp(-22*dt);
        }

        // Metres that the ground gives way in a second. Rock takes longer.
        float Speed(float radius) => Mathf.Lerp(.95f,.34f,hard)*Mathf.Sqrt(.8f/radius)*(game.Goods.Flight.Behind?.3f:1);

        // Test the same rounded stroke and sliding bank as the owner, even
        // between terrain previews. A new aim can start on the very next frame.
        bool SupportsFloor(double3 end)
        {
            if(refusedDig==null && (Homes.Ledger?.Sites.Count??0)==0) return false;
            var cut=dig.Record(end,0);
            if(refusedDig is GroundChange refused && refused.Same(cut)) return true;
            return cut.On(World) && Homes.Ledger?.Undercuts(World,GroundLedger.Shape(World,cut))==true;
        }

        void Take(float dt)
        {
            Close(fill);
            if(!aimed) { Close(dig); return; }
            var way=(float3)(game.Rotation*game.eyes.transform.forward);
            var contact=Planet(aim);
            // A tap sweeps a round cutter from the visible face. A held cut
            // continues from its centre, even while the collider catches up.
            var offset=(float3)(contact-dig.now);
            if(!dig.Is(GroundKind.Dig,GroundForm.Round,Brush) || dig.only!=Matter.Soil ||
                math.length(offset)>1.5f*Brush+.3f)
            {
                Close(dig);
                // In solid rock start with the rim against the face. Otherwise
                // repeated taps would each remove a full brush for free.
                bool solid=FaceLayer is Layer.Firm or Layer.Dense;
                if(solid) contact-=way*Brush;
                dig.Start(GroundKind.Dig,GroundForm.Round,Brush,0,contact,Matter.Soil);
                if(SupportsFloor(solid?contact:contact+way*Lead))
                {
                    dig.on=false;
                    blocked=true;
                    Hint(GroundJudge.FloorRefusal);
                    return;
                }
                if(!solid)
                {
                    dig.now=dig.good=contact+way*Lead;
                    moved+=math.PI*Brush*Brush*(2*Brush/3+Lead)*GroundJudge.Bulk;
                }
            }
            Doing=Work.Take;
            float speed=CutSpeed*(game.Goods.Flight.Behind?.3f:1);
            // Steering and the split into straight strokes must sample at the same
            // rate. Between samples show the partial bite from the last good point.
            const float interval=1f/30;
            while(dt>1e-7f)
            {
                float step=Mathf.Min(interval-bite,dt);
                bite+=step;
                dt-=step;
                var delta=(float3)(contact-dig.good);
                float along=math.dot(delta,way);
                var sideways=delta-way*along;
                // Keep the centre on the sight line. Never run through a face
                // that has yet to be exposed, or snap back to an old mesh.
                float advance=math.clamp(speed*bite,0,math.max(0,along+Lead));
                var next=dig.good+way*advance+sideways*(1-Mathf.Exp(-22*bite));
                if(SupportsFloor(next))
                {
                    // Finish only the safe part. A floor placed during the
                    // stroke can also invalidate the previous preview.
                    bite=0;
                    if(SupportsFloor(dig.now))
                    {
                        dig.on=false;
                        moved=0;
                        Send();
                    }
                    else Close(dig);
                    Doing=Work.None;
                    blocked=true;
                    Hint(GroundJudge.FloorRefusal);
                    return;
                }
                dig.now=next;
                moved+=2.2f*Brush*Brush*speed*step*GroundJudge.Bulk;
                if(bite<interval-1e-7f) break;
                Follow(dig,.03f+.05f*Brush);
                bite=0;
            }
        }

        void Give(float dt)
        {
            Close(dig);
            if(fillRefused)
            {
                // The crest in hand stands on earth that nobody paid for. Take
                // it away and wait for a new press, which starts on the ground.
                if(!fill.on) return;
                fill.on=false;
                moved=0;
                Send();
                return;
            }
            if(!aimed) { Close(fill); return; }
            float held=Held;
            if(held<=.01f)
            {
                Close(fill);
                // An estimate can run out before the host settles the bill.
                if(hopper<=.01f && owed.Count==0) Hint("The canister is empty");
                return;
            }
            Doing=Work.Give;
            bool mound=up.y>.5f;
            var way=mound?new float3(0,-1,0):-up;
            float reach=mound?0:Brush;
            var form=mound?GroundForm.Round:GroundForm.Lump;
            var start=spotAt+way*reach;
            if(!fill.on || fill.kind!=GroundKind.Fill || fill.form!=form || math.distance(fill.now,start)>2*Brush+.8f)
            {
                Close(fill);
                fill.Start(GroundKind.Fill,form,Brush,Brush,start);
            }
            // Rise pins the crest until the brush pulls clear. Only a full
            // sample advances that anchor, even when we preview half a step.
            const float interval=1f/30;
            float flow=3+2*Brush;
            while(dt>1e-7f)
            {
                // A mound rises over its whole foot, so a large one grows slowly.
                float foot=fill.foot/math.tan(GroundField.Heap), broad=mound?math.max(.35f,foot*(foot+2*Brush)):Brush*Brush;
                float speed=Mathf.Clamp(flow/(math.PI*broad),.05f,1.1f);
                float step=Mathf.Min(interval-fill.pour,dt);
                var before=fill.now;
                fill.now=fill.good;
                Press(ref fill.now,spotAt,way,reach,speed,.35f*Brush+.12f,Brush,fill.pour+step);
                // The pilot is lifted, unless something is over his head or in the way.
                if(Crushed(mound)) { blocked=true; fill.now=before; return; }
                float spent=Mathf.Min(held,Mathf.Min(flow,math.PI*broad*speed)*step);
                moved-=spent;
                held-=spent;
                fill.pour+=step;
                dt-=step;
                if(fill.pour<interval-1e-7f)
                {
                    if(mound) Rise(fill,false);
                    break;
                }
                FollowPour(fill);
                if(held<=.01f) break;
            }
        }

        // A mound that grows in one place stays one mound with a higher crest.
        static void Rise(Track t,bool advance)
        {
            if(math.distance(t.now.xz,t.from.xz)>=.3f*t.crest) return;
            t.now=new double3(t.from.x,math.max(t.now.y,t.from.y),t.from.z);
            if(advance) t.from=t.good=t.now;
        }

        void FollowPour(Track t)
        {
            t.pour=0;
            if(t.form==GroundForm.Lump) { Follow(t,.03f+.05f*Brush); return; }
            Rise(t,true);
            Follow(t,.05f+.05f*t.crest);
        }

        bool Crushed(bool mound)
        {
            var feet=Planet(game.transform.position);
            double2 off=fill.now.xz-feet.xz;
            if(math.length(off)>Brush+(mound?1.2f:.45f) || fill.now.y<feet.y-1 || fill.now.y-(mound?0:Brush)>feet.y+1.9) return false;
            if(!mound) return true;
            var eye=game.eyes.transform;
            return Physics.SphereCast(eye.position-game.transform.up*.2f,.2f,game.transform.up,out _,.45f,Physics.DefaultRaycastLayers,QueryTriggerInteraction.Ignore);
        }

        // ---------------------------------------------------------- a passage

        float Lead => .35f*Brush;

        // Choose once per Level pull. A survey or an existing plane keeps
        // its mark even when the pilot starts walking.
        bool Passage(Hands hands) => aimed && hands?.Walk.z>.35f && game.Build?.Grade==null &&
            (up.y<.55f && distance<4.6f || (game.Rotation*game.eyes.transform.forward).y<-Mathf.Sin(13*Mathf.Deg2Rad));

        float3 Heading()
        {
            var way=(float3)(game.Rotation*game.eyes.transform.forward);
            way.y=0;
            return math.normalizesafe(way,new float3(0,0,1));
        }

        internal enum Profile { Today, Basalt, Deep }
        internal enum Layer { Soil, Broken, Firm, Dense }
        Profile layers;
        internal Profile Layers
        {
            get => layers;
            set
            {
                layers=value;
                Shader.SetGlobalFloat("_CutProfile",(float)value);
            }
        }
        internal Layer FaceLayer { get; private set; }

        // Measured from the intact surface. Thicker cover shelters a deeper
        // weathered zone. Bare cliffs have lost the soil altogether.
        internal static Layer LayerBelow(Profile profile,float depth,float soil,float steep)
        {
            float cover=soil*math.smoothstep(.55f,.75f,steep);
            float rock=depth-cover;
            if(rock<0) return Layer.Soil;
            float weather=math.saturate(cover/2);
            if(profile==Profile.Today || rock<1+weather) return Layer.Broken;
            if(profile==Profile.Deep && rock>=4+2*weather) return Layer.Dense;
            return Layer.Firm;
        }

        // Held round cuts in metres per second. Keep the original short
        // transition at the soil boundary for the baseline comparison.
        internal static float Rate(Layer layer,float hardness,bool upgraded)
        {
            float speed=layer switch
            {
                Layer.Firm=>.82f,
                Layer.Dense=>.20f,
                _=>Mathf.Lerp(2.6f,1.45f,hardness)
            };
            return speed*(upgraded?1.25f:1);
        }

        // Metres of passage in a second, and how fast the pilot follows.
        internal float CutSpeed => Rate(FaceLayer,hard,game.Pack.HeldFit==ClawFit.Upgraded);
        float Opening => Mathf.Lerp(2.6f,1.45f,hard);
        internal float Pace => Opening*.82f;

        void Bore(float dt)
        {
            Close(fill);
            Doing=Work.Bore;
            var feet=Planet(game.transform.position);
            var way=Heading();
            float along=(float)math.dot(dig.now-feet,way);
            if(!bound || !dig.Is(GroundKind.Dig,GroundForm.Ramp,Way) || math.distance(dig.now,feet)>4.5)
            {
                Close(dig);
                bound=true;
                var at=Onward(feet,way);
                along=(float)math.dot(at-feet,way);
                dig.Start(GroundKind.Dig,GroundForm.Ramp,Way,0,at,Matter.Soil);
            }
            float speed=Opening, step=Mathf.Clamp(Ahead-along,0,speed*dt);
            var middle=feet+way*along;
            var aside=(float3)(dig.now-middle);
            aside=new float3(aside.x,0,aside.z);
            aside-=way*math.dot(aside,way);
            dig.now+=way*step-aside*(1-Mathf.Exp(-3*dt*(step>0?1:0)));
            // The floor bends by so much with every metre, however fast he nods. Over
            // floor that is open already it comes down to it and leaves no hump.
            float down=-Mathf.Asin(Mathf.Clamp((game.Rotation*game.eyes.transform.forward).y,-1,1))*Mathf.Rad2Deg;
            float wanted=Mathf.Tan(Mathf.Sign(down)*Mathf.Clamp(Mathf.Abs(down)-13,0,29)*Mathf.Deg2Rad);
            grade=Mathf.MoveTowards(grade,wanted,Bend*step);
            dig.now.y-=grade*step;
            if(step>0 && Bed(dig.now,.3f,.6f,out double y) && dig.now.y-y>.04) dig.now.y-=math.min(dig.now.y-y-.02,.35*step);
            dig.lie=-grade;
            (tail,lay)=(dig.now,grade);
            if(step<=0) Doing=Work.None;
            moved+=4.4f*step*(aimed && distance<5?1:0)*GroundJudge.Bulk;
            Follow(dig,.035f);
        }

        // The deck of a wreck leans and a passage does not, so nobody fits from one into the
        // other. From an open hatch the tool cuts a round hollow in which a body can stand
        // whichever way is up. It grows out of the doorway like any other stroke.
        bool hollowed;
        bool Hollow(float dt)
        {
            if(hollowed) return false;
            var (sill,end)=game.Hollow;
            var last=Planet(end);
            if(!dig.Is(GroundKind.Dig,GroundForm.Round,Expedition.HollowRadius))
            {
                if(!aimed || game.FindHollow(out _)) return false;
                Close(dig);
                Close(fill);
                dig.Start(GroundKind.Dig,GroundForm.Round,Expedition.HollowRadius,0,Planet(sill));
            }
            Doing=Work.Bore;
            var left=(float3)(last-dig.now);
            float far=math.length(left), step=Mathf.Min(far,Opening*dt);
            if(far>1e-4f) dig.now+=(double3)(left/far*step);
            moved+=math.PI*Expedition.HollowRadius*Expedition.HollowRadius*step*GroundJudge.Bulk;
            Follow(dig,.05f);
            if(far-step>.01f) return true;
            Close(dig);
            hollowed=true;
            return true;
        }

        // Where a passage goes on: from the end of the last one, if that is just in
        // front of him, and otherwise along the floor that he stands on.
        double3 Onward(double3 feet,float3 way)
        {
            var on=tail-feet;
            float ahead=(float)math.dot(on.xz,way.xz);
            if(ahead>-.2f && ahead<Ahead+1.2f && math.length(on.xz-way.xz*ahead)<.8f && Math.Abs(on.y)<1.6)
            {
                grade=lay;
                return tail;
            }
            // Its round end just touches the wall.
            bool wall=aimed && up.y<.55f;
            float gap=wall?math.length((float3)(spotAt-feet)*new float3(1,0,1)):Ahead+Way, start=wall?Mathf.Clamp(gap-Way+.02f,.1f,Ahead):.6f;
            float n=0, sum=0, rise=0, square=0, both=0, last=0;
            for(float d=0;d<Mathf.Min(gap-.3f,Ahead);d+=.15f)
            {
                if(!Bed(feet+(double3)way*d+new double3(0,last,0),.7f,.7f,out double y) || Math.Abs(y-feet.y-last)>.3) break;
                last=(float)(y-feet.y);
                n++;
                sum+=d;
                rise+=last;
                square+=d*d;
                both+=d*last;
            }
            float slope=n>5?Mathf.Clamp((n*both-sum*rise)/(n*square-sum*sum),-Steep,Steep):0;
            grade=-slope;
            return feet+(double3)way*start+new double3(0,slope*start+(wall?0:.02),0);
        }
        // Rise over run of the steepest floor, and how fast one bends for each metre.
        const float Steep=.55f, Bend=.25f;

        // ------------------------------------------------------------- level

        double Plane(double3 at) => level.y-(tilt.x*(at.x-level.x)+tilt.z*(at.z-level.z))/tilt.y;

        void Even(float dt)
        {
            if(!aimed && !plane) { Close(dig); Close(fill); return; }
            if(!plane)
            {
                plane=true;
                level=spotAt;
                grading=game.Build?.Grade;
                flag=null;
                var view=game.eyes.transform;
                if(grading!=null && grading.Hit(game.Home,new Ray(view.position,view.forward),distance,out var mark))
                {
                    level=Planet(mark);
                    flag=level;
                    level.y-=PadSurvey.Flag;
                }
                if(grading!=null && grading.Inside(level.x,level.z) && math.abs(level.y-grading.Level)<2.8)
                {
                    level.y=grading.Level;
                    tilt=new float3(0,1,0);
                }
                else
                {
                    grading=null;
                    level=spotAt;
                    // About level counts as level. A slope is kept as a slope, and a floor
                    // of steps is the slope that leads over them.
                    tilt=up.y>.99f || up.y<.75f?new float3(0,1,0):up;
                    Stair();
                }
            }
            // The brush goes along the plane, not along the bumps on it.
            var eye=Planet(game.eyes.transform.position);
            var way=(float3)(game.Rotation*game.eyes.transform.forward);
            double3 at=spotAt;
            float slope=math.dot(way,tilt);
            float far=slope<-.05f?(float)(math.dot(level-eye,(double3)tilt)/slope):-1;
            if(far is >.3f and <Range+1) at=eye+(double3)way*far;
            else if(!aimed) { Close(dig); Close(fill); return; }
            // A hold stays on its own mark as the survey updates. Moving
            // the sight off it resumes ordinary freehand grading.
            if(grading!=null && flag is double3 pin)
            {
                var delta=(float3)(pin-eye);
                if(math.distance(eye,level)<=Range && math.dot(way,delta)>0 && math.lengthsq(math.cross(way,delta))<PadSurvey.Sight*PadSurvey.Sight) at=level;
                else flag=null;
            }
            if(grading!=null && (grading!=game.Build?.Grade || grading.Booked || !grading.Inside(at.x,at.z)))
            {
                Close(dig);
                Close(fill);
                return;
            }
            at.y=Plane(at);
            Doing=Work.Level;
            aim=Scene(at);
            float high=0, low=0;
            for(int i=0;i<13;i++)
            {
                math.sincos(i*math.PI/6*(i>6?2:1)*1.0f,out float s,out float c);
                float r=i==0?0:Brush*(i>6?.95f:.55f);
                var p=at+new double3(c*r,0,s*r);
                p.y=Plane(p);
                if(!Bed(p,2.8f,3,out double y)) continue;
                high=math.max(high,(float)(y-p.y));
                low=math.min(low,(float)(y-p.y));
            }
            Shave(at,high,dt);
            Pack(at,low,dt);
        }

        // Two ledges one after the other in front of him that both lead the same way.
        void Stair()
        {
            var feet=Planet(game.transform.position);
            var way=Heading();
            float last=0, n=0, sum=0, rise=0, square=0, both=0;
            int ups=0, downs=0, was=0;
            for(float d=0;d<6.5f;d+=.15f)
            {
                if(!Bed(feet+(double3)way*d+new double3(0,last,0),.9f,.9f,out double y)) break;
                float now=(float)(y-feet.y), step=d>0?now-last:0;
                int side=Mathf.Abs(step)>.13f?(int)Mathf.Sign(step):0;
                if(side!=was) { if(side>0) ups++; if(side<0) downs++; }
                was=side;
                last=now;
                n++;
                sum+=d;
                rise+=now;
                square+=d*d;
                both+=d*now;
            }
            if(Mathf.Max(ups,downs)<2 || Mathf.Min(ups,downs)>0) return;
            float slope=(n*both-sum*rise)/(n*square-sum*sum), foot=(rise-slope*sum)/n;
            if(Mathf.Abs(slope)>.8f) return;
            tilt=math.normalize(new float3(-way.x*slope,1,-way.z*slope));
            // A little lower, since taking needs nothing in the canister.
            level=feet+new double3(0,foot-.12f,0);
        }

        void Shave(double3 at,float high,float dt)
        {
            if(high<.025f && !dig.on) return;
            if(!dig.Is(GroundKind.Dig,GroundForm.Plane,Brush))
            {
                Close(dig);
                dig.Start(GroundKind.Dig,GroundForm.Plane,Brush,0,at+new double3(0,high,0));
            }
            // On a slope the stroke leads down it from its first moment, or its round
            // brush would cut a level step.
            float fall=math.length(tilt.xz)/tilt.y;
            if(fall>.02f && dig.Length<.15f)
            {
                var down=tilt.xz/math.length(tilt.xz)*.2f;
                dig.from=dig.now-new double3(down.x,-.2*fall,down.y);
                dig.good=dig.now;
                dig.lie=-fall;
            }
            float above=(float)(dig.now.y-Plane(dig.now)), depth=math.clamp(high-above,0,.35f), speed=Speed(Brush);
            float moves=(float)math.distance(at.xz,dig.now.xz);
            depth=math.clamp(depth+speed*dt-depth*math.min(1,moves/(1.2f*Brush)),0,.35f);
            above=math.max(0,high-depth);
            dig.now=at+new double3(0,above,0);
            if(high>.03f) moved+=1.6f*Brush*Brush*speed*dt;
            Follow(dig,.05f);
            if(high<.025f && math.distance(dig.now.xz,dig.from.xz)>1.5*Brush) Close(dig);
        }

        void Pack(double3 at,float low,float dt)
        {
            // A refusal restores the balance while the button may still
            // be down. Do not quietly spend it on another, shorter stroke.
            if(fillRefused) return;
            float held=Held;
            if(low>-.03f && !fill.on || held<=.01f) { Close(fill); return; }
            if(!fill.Is(GroundKind.Fill,GroundForm.Pad,fill.radius) || Mathf.Abs(fill.crest-Brush)>.01f)
            {
                Close(fill);
                fill.Start(GroundKind.Fill,GroundForm.Pad,Brush,Brush,at+new double3(0,low,0));
            }
            float below=(float)(fill.now.y-Plane(fill.now)), speed=.9f*Mathf.Sqrt(.8f/Brush);
            float rise=math.clamp(below-low,0,.3f), moves=(float)math.distance(at.xz,fill.now.xz);
            rise=math.clamp(rise+speed*dt-rise*math.min(1,moves/(1.2f*Brush)),0,.3f);
            below=math.min(0,low+rise);
            fill.now=at+new double3(0,below,0);
            if(low<-.04f) moved-=Mathf.Min(held,1.8f*Brush*Brush*speed*dt);
            Follow(fill,.05f);
            if(low>-.03f && math.distance(fill.now.xz,fill.from.xz)>1.5*Brush) Close(fill);
        }

        // ----------------------------------------------------------- strokes

        void Follow(Track t,float slack)
        {
            if(t.Straight(slack) && t.Length<Stretch && Time.time-t.since<Patience) { t.good=t.now; return; }
            var now=t.now;
            if(math.distance(t.good,t.from)<1e-3 && t.kind==GroundKind.Dig) t.good=now;
            t.now=t.good;
            var end=t.good;
            float lie=t.lie;
            Hand(t);
            t.on=true;
            t.From(end);
            t.lie=lie;
            t.now=t.good=now;
        }

        void Close(Track t)
        {
            if(!t.on) return;
            if(t==dig && bite>0)
            {
                Follow(dig,.03f+.05f*dig.radius);
                bite=0;
            }
            if(t.pour>0) FollowPour(t);
            Hand(t);
        }

        // How far a mound has to reach down to stand on the ground around it.
        void Root(Track t)
        {
            if(t.kind!=GroundKind.Fill || t.form==GroundForm.Lump) return;
            float tan=math.tan(GroundField.Heap), deepest=.05f;
            var crest=t.now;
            for(int i=0;i<8;i++)
            {
                math.sincos(i*math.PI/4,out float s,out float c);
                for(float r=t.crest*.6f;r<9;r+=.45f)
                {
                    var p=crest+new double3(c*r,0,s*r);
                    float face=tan*(t.form==GroundForm.Pad?math.max(0,r-t.crest):math.sqrt(r*r+t.crest*t.crest)-t.crest);
                    if(!Bed(p,.6f,Skirt,out double y)) { deepest=Skirt; break; }
                    float gap=(float)(crest.y-y);
                    deepest=math.max(deepest,math.min(gap,face+.1f));
                    if(gap<=face || face>Skirt) break;
                }
            }
            // The same foot along the whole stroke, below the lower of its ends.
            deepest+=math.max(0,(float)math.abs(t.now.y-t.from.y));
            t.foot=math.max(t.foot,math.min(Skirt,deepest));
        }

        // The stroke is done. Its owner writes it down and says what it gave.
        bool Hand(Track t)
        {
            if(math.distance(t.now,t.pushed)>1e-4) Root(t);
            var change=t.Record(t.now,Clock(game));
            t.on=false;
            if(!change.On(World)) { moved=0; return false; }
            bool guest=GroundLog.Guest;
            if(guest && !GroundLedger.Submit(change))
            {
                moved=0;
                Send(); // Remove the unfinished preview but keep earlier requests.
                return false;
            }
            if(t.Preview && !change.Block)
            {
                asked.Add((change,Time.time));
                stream.Moved(t.Previous,t.now,change);
            }
            owed.Add((moved,change,change.Filter>=Matter.Quartz?anchor:t.now,guest?GroundLog.Network.Submitted:0));
            moved=0;
            Send();
            if(guest) return true;
            var kind=change.Kind;
            GroundJudge.Ask(World,change,got=>
            {
                Bank(ref hopper,got);
                var trail=game.Crew?.GroundAccounts?.Trail;
                int before=trail==null?0:game.Goods.Flight.Queued;
                Answer(got,kind);
                // Count only lumps that fitted the flight queue, including crumbs.
                trail?.Credit(got,game.Goods.Flight.Queued-before,game.Goods);
            // Nor may a stroke stay that was asked for on top of a refused one.
            },()=>fillRefused?0:hopper);
            return true;
        }

        // Show the ground what the hand has done, as often as it can follow.
        void Hand()
        {
            push+=Time.deltaTime;
            if(!dig.on && !fill.on && asked.Count==0) return;
            for(int i=asked.Count-1;i>=0;i--)
                if(GroundLog.Guest && Time.time-asked[i].since>4) GroundLedger.Drop(World,asked[i].change);
            if(DugGround.Busy && push<.3f) return;
            bool stale=dig.on && math.distance(dig.now,dig.pushed)>.008 || fill.on && math.distance(fill.now,fill.pushed)>.008;
            if(!stale) return;
            if(fill.on && math.distance(fill.now,fill.pushed)>.008) Root(fill);
            Send();
        }

        void Send()
        {
            push=0;
            // What has become a record, or came to nothing, is no longer ours.
            asked.RemoveAll(one => shown.Exists(s => s.Same(one.change)) && !GroundLedger.Shows(World,one.change));
            shown.Clear();
            foreach(var one in asked) shown.Add(one.change);
            for(int i=0;i<2;i++)
            {
                var track=i==0?dig:fill;
                if(!track.on) continue;
                var change=track.Record(track.now,0);
                if(!change.On(World)) continue;
                if(Veto(World,change) is string reason)
                {
                    blocked=true;
                    Hint(reason);
                    if(track==dig) bite=0;
                    track.pour=0;
                    track.now=track.good=track.pushed.x<1e300?track.pushed:track.from;
                    continue;
                }
                if(track.Preview) shown.Add(change);
                stream.Moved(track.Previous,track.now,change);
                track.pushed=track.now;
            }
            GroundLedger.Show(World,shown);
        }

        // ------------------------------------------------- the pilot himself

        // Ground that comes up under his boots takes him along.
        void Lift(float dt)
        {
            if(!game.Outside || !Inventory.OnFoot(game) || game.Paused || game.Feet.Hoisting || game.Walk?.Floating==true || GroundLedger.Count+GroundLedger.Shown(World)==0) return;
            var body=game.transform;
            if(!Cast(body.position+body.up*1.1f,-body.up,1.1f,out var hit)) return;
            float under=1.1f-hit.distance;
            // Boots on dug ground feel for it themselves, and over an edge they are
            // on their way up while it is still higher than they are.
            if(under<(game.Feet.OnSoil?.5f:.03f) || Vector3.Dot(hit.normal,body.up)<.4f) return;
            motor=motor?motor:game.GetComponent<CharacterController>();
            var rise=body.up*Mathf.Min(under,Mathf.Max(3*dt,under*.35f));
            if(motor.enabled) motor.Move(rise); else body.position+=rise;
        }
        CharacterController motor;

        // ------------------------------------------------------------- light

        static readonly int MarkAt=Shader.PropertyToID("_DigMark"), MarkUp=Shader.PropertyToID("_DigMarkUp"),
            MarkWay=Shader.PropertyToID("_DigMarkWay"), MarkTint=Shader.PropertyToID("_DigMarkTint");
        static readonly Color taking=new(1,.80f,.46f), giving=new(.42f,.86f,1), even=new(.62f,1,.66f);
        internal Color Tint => Shade(Levels?Work.Level:Doing);
        internal static Color Shade(Work doing) => doing==Work.Level?even:doing==Work.Give?giving:taking;
        float shine;

        // A thin light on the ground shows what will go or come. The ground's own
        // shader draws it, so it lies on every bump.
        void Mark(bool free,Hands hands)
        {
            bool on=free && (aimed || plane) && !(mining.Aimed && Doing!=Work.Give || mining.Spent);
            shine=Mathf.MoveTowards(shine,on?Doing==Work.None?1:.55f:0,Time.deltaTime*6);
            var tint=Tint;
            Shader.SetGlobalVector(MarkTint,new Vector4(tint.r,tint.g,tint.b,shine));
            if(!on) return;
            var above=Quaternion.Inverse(game.Rotation)*Vector3.up;
            bool passage=Levels && (bound || !plane && Passage(hands));
            if(passage)
            {
                var way=Quaternion.Inverse(game.Rotation)*(Vector3)Heading();
                var feet=game.transform.position;
                if(bound) feet+=above*(float)(dig.now.y-Planet(feet).y);
                Shader.SetGlobalVector(MarkAt,new Vector4(feet.x,feet.y,feet.z,Way));
                Shader.SetGlobalVector(MarkWay,new Vector4(way.x,way.y,way.z,bound?(float)math.dot(dig.now-Planet(feet),Heading())+.5f*Way:.3f));
            }
            else
            {
                Shader.SetGlobalVector(MarkAt,new Vector4(aim.x,aim.y,aim.z,Brush));
                var normal=plane?Quaternion.Inverse(game.Rotation)*(Vector3)tilt:game.eyes.transform.forward;
                bool round=!Levels && Doing!=Work.Give && !ironFace;
                float projection=round?-Lead:!plane && ironFace?distance:0;
                Shader.SetGlobalVector(MarkWay,new Vector4(normal.x,normal.y,normal.z,projection));
            }
            Shader.SetGlobalVector(MarkUp,new Vector4(above.x,above.y,above.z,passage?1:Levels?2:-distance));
        }

        float dark, asking, adapted;
        bool inTube, belowLip;
        Light bounce;

        // The sun height is local to the ground. The renderer uses scene axes.
        internal bool NightCut(RaycastHit face) => GroundLedger.Count>0 &&
            game.Sun.Direction.y<.02f && CutFace(face);

        bool CutFace(RaycastHit face)
        {
            if(!GroundBed.Terrain(face.collider)) return false;
            var point=Planet(face.point);
            return GroundLedger.Open(point.x,point.z) && point.y<IntactHeight(point.x,point.z)-.15;
        }

        // The lamp on the tool comes on by itself where the sky no longer reaches,
        // and at night.
        void Lamp(bool free)
        {
            bool afoot=game.Outside && !game.InOrbit && game.Seat==Expedition.Station.Walking;
            if(Time.time>asking)
            {
                // In a cut the bank can fill the view before the eyes pass under a roof.
                var feet=Planet(game.transform.position);
                bool cut=afoot && GroundLedger.Open(feet.x,feet.z);
                asking=Time.time+(cut?.08f:.25f);
                belowLip=cut && IntactHeight(feet.x,feet.z)-feet.y>.6;
                var p=Planet(game.eyes.transform.position);
                bool cave=afoot && (GroundLedger.Cover(p.x,(float)p.y,p.z)>.8f ||
                    LifeLake.InBell(p.x,(float)p.y,p.z,out var field) && p.y<field.pit.low+RimePit.Roof);
                inTube=false;
                if(afoot && GroundLedger.Current is { } world)
                    foreach(var passage in world.tubes)
                    {
                        ref var tube=ref passage.tube;
                        if(tube.Smooth(tube.Local(p.x,(float)p.y,p.z))>=0) continue;
                        inTube=true;
                        break;
                    }
                bool night=(free || inTube) && game.Sun.Direction.y<.02f;
                dark=belowLip || cave || night?1:0;
            }
            rest=Mathf.MoveTowards(rest,afoot?dark:0,Time.deltaTime*3);
            bool adapting=afoot && inTube && dark>0;
            adapted=Mathf.MoveTowards(adapted,adapting?1:0,Time.deltaTime*(adapting?.35f:2));
            if(!spot)
            {
                if(rest<=0) return;
                spot=new GameObject("Work light").AddComponent<Light>();
                spot.type=LightType.Spot;
                spot.range=28;
                spot.spotAngle=138;
                spot.innerSpotAngle=26;
                spot.color=new Color(1,.93f,.82f);
                // What the walls throw back, so that nothing beside the beam is lost.
                bounce=new GameObject("Light from the walls").AddComponent<Light>();
                bounce.type=LightType.Point;
                bounce.range=9;
                bounce.color=new Color(1,.88f,.72f);
                bounce.transform.SetParent(spot.transform,false);
            }
            if(spot.enabled!=rest>0) spot.enabled=bounce.enabled=rest>0;
            if(!spot.enabled) return;
            var eye=game.eyes.transform;
            var nozzle=free || inTube || game.Tools?.Current==Inventory.Tool.Grip?game.Tools?.Nozzle:null;
            // Keep the walking beam behind the near face even when pressed against it.
            const float setback=.35f;
            var walking=eye.TransformPoint(0,.08f,-setback);
            var source=nozzle?nozzle.position+eye.forward*.05f+eye.up*.05f:walking;
            // Scan and Look have no digging target. Measure the wall just for
            // the lamp so changing modes keeps the same falloff on a close face.
            float wall=float.PositiveInfinity;
            if(free && aimed) wall=distance;
            else if((inTube || !free && nozzle) && ToolRay(eye.position,eye.forward,3.3f,out var hit))
                wall=hit.distance;
            // The wide cave beam must start beyond the hands even when no
            // nozzle is active. Stop short of the rock at arm's length.
            if(inTube)
            {
                float depth=Vector3.Dot(source-eye.position,eye.forward);
                float ahead=Mathf.Min(Mathf.Max(depth,.75f),wall-.1f);
                source+=eye.forward*(ahead-depth);
            }
            float near=Mathf.InverseLerp(.7f,3.3f,wall);
            // In daylight the beam can graze the lip at almost zero range.
            // Keep a low fill until the eyes drop past the sunlit surface.
            if(!nozzle && !inTube && game.Sun.Direction.y>.02f)
            {
                var head=Planet(eye.position);
                if(GroundLedger.Open(head.x,head.z))
                {
                    float depth=IntactHeight(head.x,head.z)-(float)head.y;
                    near=Mathf.Min(near,Mathf.InverseLerp(-.15f,.35f,depth));
                }
            }
            // From the rim the same wall is several metres away. Compensate
            // for falloff only on a night cut, keeping the arm's length setting.
            float power=30+90*adapted*near;
            bool flood=belowLip && !inTube;
            if(!inTube && game.Sun.Direction.y<.02f && GroundLedger.Count>0 &&
                Physics.Raycast(eye.position,eye.forward,out var face,6,Physics.DefaultRaycastLayers,QueryTriggerInteraction.Ignore) &&
                CutFace(face))
            {
                flood=true;
                // Pull the cone back before the nozzle crosses the face.
                source=Vector3.Lerp(walking,source,Mathf.InverseLerp(.5f,1.5f,face.distance));
                power*=Mathf.Clamp(face.distance*face.distance/2.25f,1,4);
            }
            float fade=rest*Mathf.Lerp(.08f,1,near*near);
            float target=power*fade;
            float intensity=Mathf.Lerp(spot.intensity,target,1-Mathf.Exp(-9*Time.deltaTime));
            var bounceOffset=new Vector3(-.25f,.35f,-.45f);
            if(!inTube && game.Tools.Current==Inventory.Tool.Lamp)
            {
                // Never carry the full walking intensity back onto the grip,
                // even for the first frame after switching the hand lamp on.
                if(game.Pack.LampOn)
                    intensity=1.5f*fade;
                else
                {
                    // Start the walking cone beyond the fingers. At a close
                    // bank pull it back and match the old inverse-square falloff
                    // at the aim point. Keep the reflected light behind the hand.
                    float range=ToolRay(eye.position,eye.forward,spot.range,out var bank)?bank.distance:spot.range;
                    float advance=Mathf.Min(.6f,.65f*range);
                    bounceOffset+=new Vector3(0,.08f,-setback-advance);
                    source=eye.position+eye.forward*advance;
                    float ratio=(range-advance)/(range+setback);
                    intensity=target*ratio*ratio;
                }
            }
            // Light the bank up to the lip without raising the peak at the cut.
            float inner=flood?86:26;
            if(spot.innerSpotAngle!=inner) spot.innerSpotAngle=inner;
            spot.transform.SetPositionAndRotation(source,eye.rotation);
            spot.intensity=intensity;
            // Keep the reflected light behind the hands as the cave beam moves forward.
            if(inTube) bounce.transform.position=walking+eye.TransformVector(bounceOffset);
            else bounce.transform.localPosition=bounceOffset;
            bounce.intensity=(.9f+2*adapted)*rest;
        }
    }
}
