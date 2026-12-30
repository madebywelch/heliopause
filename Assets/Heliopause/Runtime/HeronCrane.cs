using UnityEngine;
using static UnityEngine.Mathf;
using static Heliopause.FreightCase;

namespace Heliopause
{
    // A short four-point sling hangs from the unextended lifting frame.
    sealed class HeronCrane : ICraneView
    {
        readonly Transform deck, cradle, remote;
        readonly Stamp casting;

        readonly HeronModel model;
        public Transform Deck => deck;
        const float Harness=1.86f, PinTip=.10f, Hang=ShipCargo.Feet, Limit=3;
        readonly ChannelRig rig;
        bool slung;
        HeronPlan Plan => (HeronPlan)rig.Plan;
        Transform frame => rig.At("Lifting frame");
        Stamp sling;
        Transform straps;
        internal float RatedKg => Plan.load.kg;
        internal string Refusal { get; private set; }
        int moved=-1;
        public bool Moving => moved==Time.frameCount;
        public bool Out => true;
        Vector3 Roof => Plan.load.roof;
        public CranePose Pose => new()
        {
            At=new(rig[across.name],rig[along.name]), Drop=rig[lines.name], Turn=rig[slew.name]
        };

        bool Valid(in CranePose at) => at.Valid && InReach(Roof+Shift(at)) && at.Drop<=lines.max &&
            at.Turn>=slew.min && at.Turn<=slew.max && (Abs(at.Turn)<.5f || at.Drop>1) && at.Swing.sqrMagnitude==0;

        bool received;
        internal void Follow(CranePose target,float dt,bool captain)
        {
            var from=Pose;
            bool initial=!received && !captain;
            if(from.At.Equals(target.At) && from.Drop==target.Drop && from.Turn==target.Turn)
            {
                received=true;
                return;
            }
            if(!Valid(target)) return;
            received=true;
            // Catch the next sample without letting a missed packet jump a load
            // through the terrain. A new spectator starts at the reported pose.
            if(!initial)
            {
                float Next(float a,float b,ChannelPlan.Channel axis) =>
                    MoveTowards(a,b,axis.speed*Min(dt,.05f)*1.5f);
                target.At=new(Next(from.At.x,target.At.x,across),Next(from.At.y,target.At.y,along));
                target.Turn=Next(from.Turn,target.Turn,slew);
                target.Drop=Next(from.Drop,target.Drop,lines);
                if(target.Drop<=1 && target.Turn!=0)
                {
                    if(from.Drop<=1) target.Turn=0;
                    else target.Drop=from.Drop;
                }
            }
            if(captain && Obstacle(target,from.Drop-target.Drop,slung)!=null) return;
            Settle(target);
            moved=Time.frameCount;
        }

        public void Settle(in CranePose at)
        {
            if(!Valid(at)) return;
            rig[across.name]=at.At.x;
            rig[along.name]=at.At.y;
            rig[slew.name]=at.Turn;
            rig[lines.name]=at.Drop;
            rig[jaws.name]=at.Drop>0 ? 1 : 0;
            rig.Pose();
        }

        static Vector3 Shift(in CranePose p) => new(p.At.x,-p.Drop,p.At.y);
        static Quaternion Facing(in CranePose p) => Quaternion.AngleAxis(-p.Turn,Vector3.up);
        Vector3 Touch(in CranePose p) => Roof+Shift(p)+Vector3.down*Harness;
        public Vector3 Hook => Touch(Pose);
        public Pose Case() => new(Hook+Vector3.down*Hang,Facing(Pose));
        // Look below the pin tips so the block never hides the case or the sight.
        public float Cut => Hook.y+Harness-PinTip-.08f;
        public Vector3 Lens => Hook+Vector3.up*(Harness+.514f);
        public Rect Room => Rect.MinMaxRect(-12,Roof.z-6,12,Roof.z+6);

        readonly Collider[] nearby=new Collider[48];
        ChannelPlan.Channel across,along,slew,lines,jaws;
        Transform block;
        float neutralLength,neutralWidth;
        Vector3 envelope;

        public Rect Reach => Rect.MinMaxRect(Plan.load.roof.x+across.min,Plan.load.roof.z+along.min,
            Plan.load.roof.x+across.max,Plan.load.roof.z+along.max);

        void Stops()
        {
            ChannelPlan.Channel Find(string name) => System.Array.Find(Plan.channels,c=>c.name==name && c.speed>0) ??
                throw new System.IO.InvalidDataException("Missing Heron travel rate for "+name);
            across=Find("trolley across");
            along=Find("trolley along");
            slew=Find("slew");
            lines=Find("lines");
            jaws=Find("jaws");
            block=rig.At("Hoist block");
            neutralLength=Find("frame long").work;
            neutralWidth=Find("frame wide").work;
            // The unextended load frame has 340 mm corner posts. Leave 100 mm below
            // the lowest pin, and room for one step of rotation around the outside.
            var pin=Plan.load.pins[0]-Plan.load.roof;
            envelope=new(Mathf.Abs(pin.x)+.24f,.58f,Mathf.Abs(pin.z)+.24f);
        }

        internal HeronCrane(ShipRig rig,HeronModel model)
        {
            this.model=model;
            this.rig=rig.Works;
            Stops();
            deck=rig.Root;
            // The shoe takes the heel of the grip. Rubber cheeks hold it between the
            // collars and two pads support the glass, leaving the stick free.
            var c=new FreightCasting();
            c.Body(Alloy,new(0,57,29.5f),86,254,9,10,2);
            c.Body(Alloy,new(0,-65.5f,-2),82,12,58,5,2);
            for(int s=-1;s<=1;s+=2)
            {
                c.Body(Boot,new(s*22,-17,5),10,60,42,4,2);
                c.Body(Boot,new(s*27,126,17),20,64,16,6,2);
                for(int i=0;i<2;i++) c.Body(Steel,new(s*33,-46+i*95,24),9,9,3,4.5f,1);
            }
            casting=new Stamp("Crane control cradle",c);
            cradle=casting.Instance(rig.Body("Crane seat"));
            // The seat back leans nine degrees. The grip stands 34 mm off its rear face.
            cradle.SetLocalPositionAndRotation(new(.145f,3.31247f,7.43227f),Quaternion.Euler(-9,180,0));
            remote=CraneRemote.Copy(cradle);
        }

        public Pose Holder => new(deck.InverseTransformPoint(cradle.position),Quaternion.Inverse(deck.rotation)*cradle.rotation);
        public Vector3 Control => deck.InverseTransformPoint(cradle.TransformPoint(new(0,.088f,-.020f)));
        public bool Empty
        {
            get => !remote.gameObject.activeSelf;
            set { if(Empty!=value) remote.gameObject.SetActive(!value); }
        }

        Transform house;
        internal Vector3 RoofCentre => Roof+Shift(Pose);
        internal Vector3 Pin(int index) => RoofCentre+Facing(Pose)*(Plan.load.pins[index]-Roof);

        internal Vector3 CornerEye(int index)
        {
            var camera=Plan.cameras[4+index];
            return rig.At(camera.body).TransformPoint(camera.position);
        }

        void DrawHouse(byte state)
        {
            if(house)
            {
                house.gameObject.SetActive(false);
                Object.Destroy(house.gameObject);
            }
            if(state==0) return;
            HomeParts.Load();
            house=new GameObject("Greenhouse").transform;
            house.SetParent(frame,false);
            house.localPosition=Roof-Vector3.up*Greenhouse.Height;
            foreach(var face in Greenhouse.Faces)
            {
                void Panel(HomeParts.Part part,Matrix4x4 offset)
                {
                    var panel=new GameObject(part.ToString());
                    panel.transform.SetParent(house,false);
                    panel.transform.SetLocalPositionAndRotation(face.at+face.turn*offset.MultiplyPoint3x4(Vector3.zero),face.turn);
                    panel.transform.localScale=new(offset.m00,1,1);
                    panel.AddComponent<MeshFilter>().sharedMesh=HomeParts.Of(part,0);
                    panel.AddComponent<MeshRenderer>().sharedMaterial=HomeParts.Clear(part)?HomeParts.Pane:HomeParts.Solid;
                }
                Panel(HomeParts.Of(face.kind),Matrix4x4.identity);
                if(face.kind==HomeKind.Window) Panel(HomeParts.Part.Pane,Matrix4x4.identity);
                if(face.kind==HomeKind.Door)
                    for(int i=0;i<4;i++) Panel(i<2?HomeParts.Part.Leaf:HomeParts.Part.LeafGlass,
                        HomeField.Leaf(i,state==Greenhouse.Open?.51f:0));
            }
        }

        // Pins belong to one load. Only cases need the sling.
        // A rigid frame keeps a constant distance between every pair of ends,
        // so all four taut lines travel on one casting with the rotating frame.
        internal bool Attach(bool carryingCase,byte room=0)
        {
            if(carryingCase && room!=0) return false;
            bool loaded=carryingCase || room!=0;
            if(loaded==slung && (room!=0)==(bool)house) return true;
            float pins=loaded ? 1 : 0;
            if(!rig.Send("pins",pins,pins)) { Refusal="Pins locked"; return false; }
            if(carryingCase && !straps) FitSling();
            DrawHouse(room);
            if(straps) straps.gameObject.SetActive(carryingCase);
            slung=loaded;
            if(model) model.Slung=loaded;
            Refusal=null;
            return true;
        }

        // Posts() on FreightCase. A clamp closes under the rail in front of the
        // upright, with the outer lip clear of the post at 71 mm from centre.
        Vector3 Rail(int n)
        {
            var corner=Plan.load.pins[n]-Roof;
            return new(.188f*Sign(corner.x),0,.05f*Sign(corner.z));
        }

        void FitSling()
        {
            var cast=new MakerCasting();
            // A hollow ferrule seats against the shoulder of each pin. The
            // sleeve bridges the full 112 mm even where a distant level omits
            // the steel nose. The 82 mm bore clears the 76 mm pin.
            var ferrule=new Vector2[]{new(0,-24),new(17,-24),new(21,-20),new(21,-5),
                new(46,10),new(49,15),new(49,109),new(46,112),new(41,112),
                new(41,15),new(27,5),new(15,0),new(0,0)};
            var pins=Plan.load.pins;
            for(int i=0;i<pins.Length;i++)
            {
                // Measure at the steel pin's deployed nose, in frame coordinates.
                var pin=rig.At("Pin "+(i+1));
                var top=frame.InverseTransformPoint(pin.TransformPoint(pins[i]+Vector3.down*PinTip))*1000;
                var basePoint=(Roof+Vector3.down*Harness+Rail(i))*1000;
                cast.Turn(Steel,top,ferrule,24);
                cast.Box(Lock,basePoint+Vector3.up*6,64,12,34,5,2);
                for(int s=-1;s<=1;s+=2)
                {
                    cast.Box(Alloy,basePoint+new Vector3(s*26,-12,0),10,24,32,3,2);
                    cast.Box(Alloy,basePoint+new Vector3(s*17,-25,0),26,8,30,3,1);
                }
                cast.Box(Steel,basePoint+Vector3.up*22,26,26,24,13,2);
                // Swaged steel ends on the rope, seated in the two fittings.
                var a=top+Vector3.down*14;
                var b=basePoint+Vector3.up*23;
                var d=(b-a).normalized;
                var turn=Quaternion.LookRotation(d,Vector3.up);
                cast.Box(Steel,a+d*24,22,22,48,11,2,turn);
                cast.Box(Steel,b-d*24,22,22,48,11,2,turn);
                cast.Box(Alloy,(a+b)*.5f,14,14,Vector3.Distance(a,b)-96,7,1,turn);
            }
            sling=new Stamp("Heron case sling",cast);
            straps=sling.Instance(frame);
        }

        bool Blocked(int count,Collider seam=null)
        {
            if(count==nearby.Length) return true;
            for(int i=0;i<count;i++)
                if(nearby[i]!=seam && !nearby[i].transform.IsChildOf(block)) return true;
            return false;
        }

        bool Obstructed(Vector3 at,Vector3 half,Quaternion turn,float rise,Collider seam=null)
        {
            // On the way straight up only the top face enters new ground. This
            // lets the feet leave a bed they already touch, even on a slope.
            if(rise>0)
            {
                float entry=Min(half.y,rise*.5f+.001f);
                at.y+=half.y-entry;
                half.y=entry;
            }
            return Blocked(Physics.OverlapBoxNonAlloc(Deck.TransformPoint(at),half,nearby,Deck.rotation*turn,
                Physics.DefaultRaycastLayers,QueryTriggerInteraction.Ignore),seam);
        }

        internal bool RoofApproach;
        internal bool RoomBlocked(Vector3 roof,Quaternion turn,float rise=0,Collider seam=null)
        {
            var half=new Vector3(Greenhouse.Footprint.x,Greenhouse.Height-.06f,Greenhouse.Footprint.y)*.5f;
            var at=roof-turn*Vector3.up*half.y;
            if(Obstructed(at,half,turn,rise,seam)) return true;
            // Only the wall skins and their corner returns may enter the load.
            // Check the full volume against everything else, including freight.
            half.x-=.11f;
            return seam && Obstructed(at,half,turn,rise);
        }

        // Empty rigging can clear an obstruction that would foul a corner line.
        // Check all four legs before joining the load to the ledger.
        internal string Contact => Obstacle(Pose,0,true);

        string Obstacle(in CranePose next,float rise,bool loaded,Collider seam=null)
        {
            var shift=Shift(next);
            var turn=Facing(next);
            // Retracted pins end above the roof. The extra clearance below
            // the block belongs to the sling, never to a direct roof pickup.
            bool direct=house || RoofApproach;
            var inset=direct ? Vector3.up*.08f : Vector3.zero;
            if(Obstructed(Roof+shift+Vector3.up*.48f+inset,envelope-inset,turn,rise)) return "Frame clearance";
            if(house) return RoomBlocked(Roof+shift,turn,rise,seam) ? "Greenhouse clearance" : null;
            if(RoofApproach) return null;
            var top=Touch(next);
            if(!loaded)
                return Obstructed(top+Vector3.up*.04f,new(.045f,.04f,.045f),turn,rise) ? "Ground clearance" : null;
            if(Obstructed(top+Vector3.down*Hang,Size*.5f,turn,rise)) return "Case clearance";
            // The footprint of the case is much smaller than the spreader.
            // A rock beside the case can still foul one of the four legs.
            var pins=Plan.load.pins;
            for(int i=0;i<pins.Length;i++)
            {
                var a=Roof+shift+turn*(pins[i]-Roof)+Vector3.down*PinTip;
                var b=top+turn*Rail(i);
                if(Blocked(Physics.OverlapCapsuleNonAlloc(Deck.TransformPoint(a),Deck.TransformPoint(b),.018f,nearby,
                    Physics.DefaultRaycastLayers,QueryTriggerInteraction.Ignore))) return "Sling clearance";
            }
            return null;
        }

        // Square to the case before closing the pins. Prefer the nearer heading
        // across the stern only if the turntable has the extra five degrees.
        internal float ToCase(Quaternion facing)
        {
            var forward=facing*Vector3.forward;
            float target=Atan2(forward.x,forward.z)*Rad2Deg;
            float current=-Pose.Turn;
            float near=DeltaAngle(current,target);
            return -(current+near)>=slew.min && -(current+near)<=slew.max ? near : target-current;
        }

        internal bool InReach(Vector3 at) => at.x>=Reach.xMin && at.x<=Reach.xMax &&
            at.z>=Reach.yMin && at.z<=Reach.yMax;

        // Positive X is starboard and positive Z is ahead in the overhead view.
        // No queued order runs on after control is released or power is lost.
        internal void Drive(Vector3 haul,float turn,float dt,Collider seam=null)
        {
            Refusal=null;
            if(!float.IsFinite(dt) || dt<=0 || !float.IsFinite(haul.sqrMagnitude) || !float.IsFinite(turn)) return;
            if(haul==Vector3.zero && turn==0) return;
            if(rig.Working || rig["pins"]!=(slung ? 1 : 0) ||
                rig["frame long"]!=neutralLength || rig["frame wide"]!=neutralWidth)
            {
                Refusal="Frame busy";
                return;
            }
            dt=Min(dt,.05f);
            float Next(ChannelPlan.Channel c,float input) => Clamp(rig[c.name]+input*c.speed*dt,c.min,c.max);
            float Home(ChannelPlan.Channel c) => MoveTowards(rig[c.name],0,haul.y*c.speed*dt);
            haul=Vector3.ClampMagnitude(haul,1);
            var was=Pose;
            var next=was;
            float grip=rig[jaws.name];
            if(haul.y>0)
            {
                // The interlock includes one metre. Square up on the last free
                // step above that boundary before attempting to cross it.
                float raised=Home(lines);
                // A released frame must also clear the roof before sliding
                // sideways, even on the first movement after loading a save.
                if(raised>1 || was.Drop>0 && (house || !slung && Abs(was.Turn)<.5f)) next.Drop=raised;
                else if(was.Turn!=0 || !was.At.Equals(Vector2.zero))
                {
                    next.Turn=Home(slew);
                    next.At=new(Home(across),Home(along));
                }
                else if(was.Drop>0) next.Drop=raised;
                else grip=Home(jaws);
            }
            else if(haul.y<0)
            {
                if(grip<1) grip=Next(jaws,-haul.y);
                else next.Drop=Min(Limit,Next(lines,-haul.y));
            }
            else
            {
                if(turn!=0 && was.Drop<=1 && !house) { Refusal="Lower past one metre to rotate"; return; }
                next.At=new(Next(across,haul.x),Next(along,haul.z));
                // The jaw interlock allows less than half a degree of trim.
                next.Turn=Next(slew,-Clamp(turn,-1,1));
                if(house && was.Drop<=1) next.Turn=Clamp(next.Turn,-.49f,.49f);
            }

            if(grip!=rig[jaws.name])
            {
                if(rig.Send(jaws.name,grip,grip)) moved=Time.frameCount;
                else Refusal="Jaw interlock";
                return;
            }
            if(was.Drop==next.Drop && was.Turn==next.Turn && was.At.Equals(next.At))
            {
                Refusal=haul.y>0 ? "Frame stowed" : "Travel limit";
                return;
            }

            // Check the entire step before changing any channel. Otherwise a
            // diagonal move can leave the trolley half a step inside a wall.
            string Hold(ChannelPlan.Channel c,float value) => rig[c.name]==value ? null : rig.Refusal(c.name,value);
            string lockout=Hold(across,next.At.x) ?? Hold(along,next.At.y) ?? Hold(slew,next.Turn) ?? Hold(lines,next.Drop);
            if(lockout!=null) { Refusal="Check "+lockout; return; }
            Refusal=Obstacle(next,was.Drop-next.Drop,slung,seam);
            if(Refusal!=null) return;
            rig[across.name]=next.At.x;
            rig[along.name]=next.At.y;
            rig[slew.name]=next.Turn;
            rig[lines.name]=next.Drop;
            rig.Pose();
            moved=Time.frameCount;
        }

        public void Dispose()
        {
            if(house) Object.Destroy(house.gameObject);
            if(cradle) Object.Destroy(cradle.gameObject);
            if(straps) Object.Destroy(straps.gameObject);
            sling.Dispose();
            casting.Dispose();
        }
    }
}
