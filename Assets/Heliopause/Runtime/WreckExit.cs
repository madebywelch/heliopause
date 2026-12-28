using UnityEngine;

namespace Heliopause
{
    // Ways out of a ship that lies in the ground, and back into it. The hatch is
    // always one of them: soil against it can be dug away, a gap can be squeezed
    // through, and a line covers a drop or a wall that no staircase fits.
    public sealed partial class Expedition
    {
        // The line from the hatch ends where a climber finds footing. That is
        // further out over a deep hole. Zero until it has been measured.
        const float ShortLine=9;
        float line;
        int lineCrash, lineStrokes;
        Vector3 HatchSill => Model ? Hull.Side.Sill : new(2.45f,.05f,-3.32f);
        Vector3 HatchHead => HatchSill+Vector3.up*1.9f;

        // The soil covers the opening when it stands above its lower edge, which
        // depends on how the ship lies.
        internal float HatchCover
        {
            get
            {
                if(!Local.Embedded) return 0;
                float sill=Local.SoilOver(Rotation,HatchSill), head=Local.SoilOver(Rotation,HatchHead);
                return Mathf.Min(sill,head)>-.9f ? Mathf.Max(sill,head) : 0;
            }
        }

        // The eyes of somebody aboard are below the level of the ground, where no rain
        // and no snow falls past an open door.
        internal bool Below => !Outside && !Exterior && Local.Embedded && Local.SoilOver(Rotation,eyes.transform.position)>0;

        // During a change of down the eyes still follow the old deck for
        // a moment. Keep the near plane above the visible bank outside the
        // hull. Inside a cabin or a dug tunnel the surface can be overhead.
        internal Vector3 ClearBank(Vector3 eye)
        {
            if(!Local.Embedded || Crew.Visiting || !Beyond(eye)) return eye;
            float lift=Local.SoilSeen(Rotation,eye)+.10f;
            if(lift<=0) return eye;
            var world=Rotation*eye;
            if(GroundLedger.Gap(Latitude*OceanWorld.Radius+world.x,Local.Position.y+world.y,
                SurfaceAngle*OceanWorld.Radius+world.z) is >0) return eye;
            return eye+Feet.LocalUp*lift;
        }

        // What the pilot of a buried ship can do, for as long as the ground holds her.
        internal string Stuck
        {
            get
            {
                if(!Local.Embedded || Seat!=Station.Helm || Lost || Crew.Visiting) return "";
                if(Jacking && Local.Jacked) return $"The legs push her up    /    The ground gives way {100*Local.Given:0}%";
                if(damage.FrameFailed) return "Buried, and the frame is broken    /    Brace it at the hatch with F first";
                if(!DriveReady) return $"Buried {100*Local.Buried:0}%    /    I   Start the engine    /    then hold Space to pull free";
                if(EngineSpool<.6f && Local.Given<=0) return "The engine is coming up    /    Hold Space to pull free";
                string rock=Local.Given is >0 and <1 ? "    /    Rock her with Q and E" : "";
                string harder=Boosting ? "" : PowerPercent<BoostReserve ? "" : Mass.AccelerationScale<.8f ? "    /    Heavy ship. Shift pulls harder, less cargo helps" : "    /    Shift pulls harder";
                if(Local.Breakout<=0 && Local.Given<=0) return $"Buried {100*Local.Buried:0}%    /    Hold Space to pull free{harder}";
                return (Local.Given<1 ? $"The ground gives way {100*Local.Given:0}%" : "Coming free")+(Holding ? "" : "    /    Keep holding")+rock+harder;
            }
        }

        // A steep hold can leave a pilot standing under the lip with no way
        // to get upright on the deck. Reach through the open gate and pull
        // onto the nearest clear bit of the hold. Never pull through a closed leaf.
        bool byRamp;
        bool ReachHold(Ray ray)
        {
            if(!Outside || !Local.Embedded || CargoRamp is not { Walkable:true } gate || Feet.OnRungs) return false;
            var sill=gate.Sill;
            var near=transform.position-sill;
            if(near.z>.25f || near.sqrMagnitude>16 || Mathf.Abs(near.x)>gate.Portal.x+1.1f ||
                near.y<-.3f || near.y>gate.Portal.y+.2f || (Rotation*Vector3.up).y>.82f) return false;
            var gap=sill+Vector3.up*(gate.Portal.y*.45f);
            // A post may obscure the opening at eye level. The chest still
            // needs a clear line to the opening before the pilot can duck under.
            if(Vector3.Dot(ray.direction,(gap-ray.origin).normalized)<.45f || Local.SoilOver(Rotation,gap)>0 ||
                Physics.Linecast(transform.position+Feet.LocalUp*.65f,gap,Physics.DefaultRaycastLayers,QueryTriggerInteraction.Ignore)) return false;
            focus=Use.ClimbIn;
            Prompt="E   Climb aboard through the hold";
            return true;
        }

        void PullIntoHold()
        {
            var gate=CargoRamp;
            var sill=gate.Sill;
            float half=gate.Portal.x-motor.radius-.1f;
            for(int k=0;k<9;k++)
            {
                float x=Mathf.Clamp(transform.position.x,-half,half)*(1-(k%3)*.5f);
                var at=sill+new Vector3(x,.7f,.68f+k/3*.45f);
                if(!Physics.Raycast(at,Vector3.down,out var deck,1.1f,Physics.DefaultRaycastLayers,QueryTriggerInteraction.Ignore) ||
                    deck.normal.y<.7f || GroundBed.Terrain(deck.collider)) continue;
                var feet=deck.point+Vector3.up*.04f;
                var gap=sill+new Vector3(x,gate.Portal.y*.45f,-motor.radius);
                if(Beyond(feet) || Local.SoilOver(Rotation,gap)>0 ||
                    Physics.CheckCapsule(feet+Vector3.up*motor.radius,feet+Vector3.up*(Feet.StandingHeight-motor.radius),
                        motor.radius,Physics.DefaultRaycastLayers,QueryTriggerInteraction.Ignore)) continue;
                Squeeze(feet,true,gap);
                return;
            }
            Notify("No room inside the hold. Try the crew hatch");
        }

        bool AimWreck(Ray ray)
        {
            byRamp=false;
            if(!(Local.Embedded || steps.Stranded) || Hovering || Crew.Visiting) return false;
            if(ReachHold(ray)) return byRamp=true;
            float cover=HatchCover;
            if(Outside)
            {
                if(steps.Ready && !steps.Fallback || !NearHatch()) return false;
                focus=cover>Passable ? Use.Dig : Use.ClimbIn;
                Prompt=cover>Passable ? $"E   Dig     {cover:0.0} m of {Cover} over the hatch" :
                    HatchCrowded ? "E   Squeeze in through the gap" : "E   Climb aboard";
                return true;
            }
            // Earth that came in through the doorway may lie before the door, and it
            // stands in the frame when the door is open.
            var frame=steps.HatchBounds;
            frame.Expand(new Vector3(.8f,.1f,.1f));
            if(!Physics.Raycast(ray,out var hit,2.45f,Physics.DefaultRaycastLayers,QueryTriggerInteraction.Ignore) ||
                hit.collider!=seal && !(GroundBed.Terrain(hit.collider) && (seal.Raycast(ray,out _,2.45f) || frame.Contains(hit.point)))) return false;
            if(steps.Ready && !steps.Fallback && cover<=Passable) return false;
            focus=cover>Passable ? Use.Dig : Use.ClimbOut;
            Prompt=cover>Passable ? $"E   Dig     {cover:0.0} m of {Cover} holds the hatch shut" :
                HatchCrowded ? "E   Squeeze out through the gap" : "E   Climb out";
            if(NeedsService) Prompt+="      F   "+damage.PatchAction;
            return true;
        }

        // The steps and the ramp are ladders while they are out. Beside a shut
        // hatch a swimmer climbs in by hand.
        bool AimLadder()
        {
            if(!Afloat || !Outside || Feet.OnRungs) return false;
            // The rungs under an open door are climbed like any others.
            if(steps.Laddered && HatchRequested && !Fall.Afoot) return false;
            if(Fall.AtDoor(out _))
            {
                focus=Use.Return;
                Prompt="E   Climb aboard";
                return true;
            }
            if(HatchRequested && Feet.Water<=.05f) return false;
            var gap=transform.position-HatchSill;
            if((Model ? gap.x*Hull.Entry.Out : gap.x)<-2 || new Vector2(gap.x,gap.z).sqrMagnitude>4.5f*4.5f) return false;
            // A press opens the door of a ship with a ladder, which then comes down.
            focus=steps.Laddered && !Crew.Visiting ? Use.Hatch : Use.ClimbIn;
            Prompt=focus==Use.Hatch ? "E   Open hatch" : "E   Climb aboard";
            return true;
        }

        // Earth that a pilot can still get past.
        const float Passable=.25f;
        string Cover => OceanWorld.World==3 ? "snow" : GroundMatter.Sandy(OceanWorld.World,Latitude*OceanWorld.Radius,SurfaceAngle*OceanWorld.Radius) ? "sand" : "earth";
        bool HatchCrowded => Mathf.Max(Local.SoilOver(Rotation,HatchSill),Local.SoilOver(Rotation,HatchHead))>-.3f;

        // Anyone standing on the ground beside the wreck can reach the line.
        bool NearHatch()
        {
            var gap=Rotation*(transform.position-HatchSill);
            float away=new Vector2(gap.x,gap.z).magnitude;
            // Beside a ship that lies free, only from where the line hangs.
            if(!Local.Embedded) return away<4.5f;
            if(away<ShortLine || away>40) return away<ShortLine;
            if(line==0 || lineStrokes!=GroundLog.Order.Count || lineCrash!=Local.Crashes) Measure(FindFooting(out var feet)?feet:HatchSill);
            return away<line;
        }

        void Measure(Vector3 feet)
        {
            var run=Rotation*(feet-HatchSill);
            line=Mathf.Max(ShortLine,new Vector2(run.x,run.z).magnitude+4);
            lineStrokes=GroundLog.Order.Count;
            lineCrash=Local.Crashes;
        }

        // The earth goes in three scoops, and the hatch gives with the last one.
        const int Scoops=3;
        const float Scoop=.34f;
        float digging, deep;
        internal bool DiggingOut => digging>0;
        int dug;

        void DigOut()
        {
            deep=HatchCover;
            if(!Local.DigOut(Rotation,HatchSill,Hull.Side.Out,deep,1f/Scoops))
            {
                Notify(CargoRamp!=null ? "Solid ground holds the hatch. Try the stern ramp" : "Solid ground holds the hatch. Pull the ship free");
                return;
            }
            dug=0;
            digging=Scoops*Scoop;
            scooped=eyes.transform.rotation;
            Scooped();
        }
        Quaternion scooped;

        void Scooped()
        {
            dug++;
            sounds.Scrape(1);
            weather.Crash.Crumble(this,HatchMiddle+Hull.Side.Out*.7f,10);
        }

        Vector3 HatchMiddle => .5f*(HatchSill+HatchHead);

        // The first person is thrown forward with each scoop and draws it back.
        void Dig(float dt)
        {
            digging=Mathf.Max(0,digging-dt);
            float gone=Scoops*Scoop-digging,stroke=Mathf.Repeat(gone/Scoop,1);
            if(dug<Scoops && gone>=dug*Scoop)
            {
                Local.DigOut(Rotation,HatchSill,Hull.Side.Out,deep,1f/Scoops);
                Scooped();
            }
            float reach=Mathf.Sin(Mathf.PI*stroke)*Mathf.Min(1,digging/.15f);
            var way=(HatchMiddle-eyes.transform.position).normalized;
            eyes.transform.SetPositionAndRotation(transform.TransformPoint(new Vector3(0,Height,.11f))+way*(.16f*reach)-transform.up*(.10f*reach),
                scooped*Quaternion.Euler(6*reach,0,(dug%2==0?3:-3)*reach));
            if(digging>0) return;
            sounds.Hatch(true);
            Notify(HatchCover>Passable ? $"{HatchCover:0.0} m of {Cover} still lies on the hatch" : "The hatch is clear enough to squeeze through");
        }

        // The way through the hatch, from where the pilot stands to where he will.
        struct WayThrough
        {
            internal Vector3 eye,feet,gap,end;
            internal Quaternion look,turn,facing;
            internal float yaw,pitch,time,span;
            internal int pulls;
            internal bool stern,roof,line;
        }
        WayThrough passage;
        bool Passing => passage.span>0;

        // The door slides out of the way first. A long line or a deep hole takes longer.
        const float DoorSlide=.3f;

        void Squeeze(Vector3 feet,bool into,Vector3? stern=null)
        {
            if(!stern.HasValue)
            {
                doorsLocked=false;
                RequestHatch(true);
            }
            // When only the stair is out of reach, follow the line through
            // the clear doorway. A buried doorway may need a different gap.
            bool hanging=!stern.HasValue && !Local.Embedded;
            var door=Hull.Entry;
            var gap=hanging ? new Vector3(door.Out*door.Seal,Height-.12f,door.Z) : stern ?? HatchMiddle;
            if(hanging) boarding=into;
            // Through whatever the earth has left open.
            float least=float.PositiveInfinity;
            for(int i=0;!hanging && !stern.HasValue && i<9;i++)
            {
                var p=HatchSill+new Vector3(-.9f*Hull.Side.Out.x,.45f+.5f*(i/3),.4f*(i%3-1));
                float over=Local.SoilOver(Rotation,p)+.3f*(p-HatchMiddle).magnitude;
                if(over<least) { least=over; gap=p; }
            }
            var up=into ? Vector3.up : Quaternion.Inverse(Rotation)*Vector3.up;
            float heading=stern.HasValue ? 0 : (Quaternion.Inverse(into ? Quaternion.identity : GravityMotor.Level(up))*Quaternion.LookRotation(
                Vector3.ProjectOnPlane(into ? -Hull.Side.Out : feet-HatchSill,up))).eulerAngles.y;
            float distance=(feet-transform.position).magnitude;
            passage=new WayThrough { line=hanging, stern=stern.HasValue, eye=eyes.transform.position, look=eyes.transform.rotation, feet=transform.position, turn=transform.rotation, gap=gap,
                end=feet, yaw=heading, pitch=into ? 4 : -4, span=hanging ? Mathf.Max(.85f,.5f*distance) : Mathf.Clamp(.68f+.06f*distance,.8f,1.9f),
                facing=(into ? Quaternion.identity : GravityMotor.Level(up))*Quaternion.Euler(0,heading,0) };
            Feet.Reset();
            motor.enabled=false;
            if(suit) suit.gameObject.SetActive(false);
        }

        void Pass(float dt)
        {
            ref var p=ref passage;
            if(p.line && open && slide<.98f) return;
            p.time+=dt;
            float delay=p.stern || p.roof || p.line ? 0 : DoorSlide;
            float u=Mathf.Clamp01((p.time-delay)/p.span);
            // Hand over hand, in three pulls.
            float s=Mathf.Clamp01(Mathf.SmoothStep(0,1,u)-.012f*Mathf.Sin(6*Mathf.PI*u));
            if(p.pulls<3 && u>.05f+.3f*p.pulls)
            {
                p.pulls++;
                sounds.Scrape(p.roof ? .2f : .7f);
                if(!p.stern && !p.roof && HatchCrowded) weather.Crash.Crumble(this,p.gap+Hull.Side.Out*.8f,5);
            }
            var through=p.roof ? (p.end.y>p.feet.y ? Vector3.up : Vector3.down) : p.stern ? Vector3.forward : (p.end.x>p.feet.x ? Vector3.right : Vector3.left);
            Vector3 Way(Vector3 from,Vector3 by,Vector3 to)
            {
                float k=s<.5f ? 2*s : 2*s-1,near=Mathf.Min((by-from).magnitude,(to-by).magnitude);
                var pull=through*near;
                return s<.5f ? Hermite(from,Vector3.zero,by,pull,k) : Hermite(by,pull,to,Vector3.zero,k);
            }
            var top=p.end+p.facing*new Vector3(0,Height,.11f);
            var sill=p.line ? new Vector3(p.gap.x,.04f,p.gap.z) : p.gap-Vector3.up*.55f;
            transform.SetPositionAndRotation(Way(p.feet,sill,p.end),Quaternion.Slerp(p.turn,p.facing,s));
            var ahead=p.roof ? p.facing : Quaternion.LookRotation(through-.15f*Vector3.up,Vector3.up);
            var final=p.facing*Quaternion.Euler(p.pitch,0,0);
            var look=Quaternion.Slerp(Quaternion.Slerp(p.look,ahead,Mathf.SmoothStep(0,1,p.time/(delay+.6f*p.span))),final,Mathf.SmoothStep(0,1,2*s-1));
            float effort=Mathf.Sin(Mathf.PI*u);
            eyes.transform.SetPositionAndRotation(ClearBank(Way(p.eye,p.gap,top)),look*Quaternion.Euler(2*effort*Mathf.Sin(6*Mathf.PI*u),0,5*effort*Mathf.Sin(3*Mathf.PI*u)));
            if(u<1) return;
            (yaw,pitch)=(p.yaw,p.pitch);
            p.span=0;
            transform.position=p.end;
            Feet.Reset();
            transform.rotation=Feet.Facing(yaw);
            eyes.transform.SetLocalPositionAndRotation(new Vector3(0,Height,.11f),Quaternion.Euler(pitch,0,0));
            motor.enabled=!Feet.GravityWalk;
            if(suit) suit.gameObject.SetActive(true);
            RefreshAir();
        }

        static Vector3 Hermite(Vector3 a,Vector3 u,Vector3 b,Vector3 v,float t)
        {
            float q=t*t,c=q*t;
            return (2*c-3*q+1)*a+(c-2*q+t)*u+(3*q-2*c)*b+(c-q)*v;
        }

        // First dry, level ground away from the hatch, clear of the hull.
        bool FindFooting(out Vector3 feet)
        {
            var sill=Rotation*HatchSill;
            var way=Vector3.ProjectOnPlane(Rotation*Hull.Side.Out,Vector3.up);
            if(way.sqrMagnitude<.01f) way=Hull.Side.Out;
            way.Normalize();
            double east=Latitude*OceanWorld.Radius,north=SurfaceAngle*OceanWorld.Radius;
            var inverse=Quaternion.Inverse(Rotation);
            // The slope of the land knows nothing of a trench a few steps wide. In a deep
            // one the pilot would hang between its wall and the hull.
            bool Rises(float x,float z,float top,float steep)
            {
                float most=.5f*Mathf.Sqrt(1/(steep*steep)-1);
                for(int k=0;k<4;k++)
                    if(!OceanWorld.TryGround(east+x+(k<2 ? k-.5f : 0),north+z+(k<2 ? 0 : k-2.5f),out float side) || Mathf.Abs(side-top)>most) return true;
                return false;
            }
            for(float steep=.72f;steep>.2f;steep-=.24f)
            for(float reach=2.5f;reach<=34;reach+=1)
            for(int i=0;i<9;i++)
            {
                var turn=Quaternion.AngleAxis((i+1)/2*(i%2==0?22:-22),Vector3.up)*way;
                var p=sill+turn*reach;
                if(!OceanWorld.TryGround(east+p.x,north+p.z,out float top) ||
                    !OceanWorld.TryLand(east+p.x,north+p.z,out _,out var normal) || normal.y<steep || Rises(p.x,p.z,top,steep)) continue;
                feet=inverse*new Vector3(p.x,top-Local.Position.y+.06f,p.z);
                var up=inverse*Vector3.up;
                if(!Beyond(feet) || Physics.CheckCapsule(feet+up*(motor.radius+.12f),feet+up*(Feet.StandingHeight-motor.radius),
                    motor.radius,Physics.DefaultRaycastLayers,QueryTriggerInteraction.Ignore)) continue;
                return true;
            }
            feet=default;
            return false;
        }

        bool Beyond(Vector3 feet) => Hull.Walls?.Outside(feet) ?? Engineering.Outside(feet);

        void ClimbOut()
        {
            if(!FindFooting(out var feet))
            {
                Notify(CargoRamp!=null ? "No footing outside the hatch. Try the stern ramp" : "No footing outside the hatch. Pull the ship free");
                return;
            }
            Measure(feet);
            Squeeze(feet,false);
        }

        void ClimbIn()
        {
            if(byRamp) { PullIntoHold(); return; }
            // A stranded stair on dry ground uses the line through the hatch
            // even when the hull itself is clear of the soil.
            if(!Local.Embedded && !steps.Stranded)
            {
                sounds.Hatch(true);
                EnterAisle(default,Crew.Visiting);
                Recovery=.8f;
                return;
            }
            // Just inside the door, or further in where something stands there.
            var feet=!Local.Embedded ? Hull.Side.Landing : Model ? new Vector3(1.5f*Hull.Entry.Out,.04f,Hull.Entry.Z) : new Vector3(0,.035f,-1.82f);
            if(Physics.CheckCapsule(feet+Vector3.up*(motor.radius+.06f),feet+Vector3.up*(Feet.StandingHeight-motor.radius),motor.radius,
                Physics.DefaultRaycastLayers,QueryTriggerInteraction.Ignore)) feet=Model ? Kestrel.Spawn : new Vector3(0,.035f,-1.82f);
            Squeeze(feet,true);
        }
    }
}
