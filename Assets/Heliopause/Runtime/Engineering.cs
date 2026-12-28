using UnityEngine;

namespace Heliopause
{
    // The aft workshop is inside the pressure bulkhead. The isolator opens
    // the propulsion bus only; the cabin circuits and diagnostics stay supplied.
    public sealed class Engineering
    {
        public static readonly Vector3 Pivot = new(.365f,1.14f,-5.89f);
        static readonly Color Ink = new(.81f,.93f,.98f), Muted = new(.36f,.57f,.64f);
        static readonly Color Cyan = new(.23f,.88f,.93f), Amber = new(1,.50f,.15f);
        static readonly Color Rule = new(.035f,.107f,.143f);
        readonly Expedition game;
        readonly CharacterController motor;
        readonly Transform lever;
        Transform visitingLever;
        static readonly Vector3 Hinge=new(.239f,1.048f,-9.172f);
        readonly Collider target, cabinet;
        readonly Vector3 origin, pivot;
        readonly Quaternion bind, facing=Quaternion.identity;
        readonly EntryHeat heat;
        readonly Panel display;
        readonly ReactorPanel reactorPanel;
        readonly Material ink;
        float stroke, redraw;
        ShipType vessel;

        public EngineeringDoor Door { get; }
        public CargoDoor CargoDoor { get; private set; }
        public bool Isolated { get; private set; }
        public string Prompt => game.Route.Active ? "Drive locked during transfer" :
            Isolated ? "E   Reset drive isolator" : "E   Isolate propulsion";

        // Same rigid frame as Tools/Blender/Sounder/sounder_bulkhead.py.
        // The freighter carries the complete reactor on the starboard liner.
        internal Transform Stations { get; }

        internal static Quaternion Facing(ShipType ship) => Quaternion.Euler(0,ship.ReactorTurn,0);

        internal static void LeverPose(ShipType ship,float angle,out Vector3 position,out Quaternion rotation)
        {
            var frame=Facing(ship);
            var grip=ship.ReactorShift+frame*Hinge;
            rotation=Quaternion.AngleAxis(angle,frame*Vector3.right);
            position=grip-rotation*grip;
        }

        internal static void BuildBulkhead(Transform root)
        {
            void Block(string name,Vector3 at,Vector3 size,float pitch=0)
            {
                var part=new GameObject(name).transform;
                part.SetParent(root,false);
                part.SetLocalPositionAndRotation(at,Quaternion.Euler(pitch,0,0));
                part.gameObject.AddComponent<BoxCollider>().size=size;
            }
            for(int side=-1;side<=1;side+=2)
                Block("Engineering jamb",new(1.47f*side,1.33f,-9.413f),new(1.44f,2.66f,.27f));
            Block("Engineering crown",new(0,2.319f,-9.413f),new(1.50f,.682f,.27f));
            float pitch=-Mathf.Atan2(.028f,.252f)*Mathf.Rad2Deg;
            var top=new Vector3(0,.034f,-9.424f);
            Block("Engineering sill",top-Quaternion.Euler(pitch,0,0)*Vector3.up*.04f,
                new(1.50f,.08f,.254f),pitch);
            Block("Shield flange",new(2.02f,1.077f,-11.12f),new(.32f,1.98f,2.96f));
            Block("Reactor housing",new(1.869f,1.077f,-11.12f),new(.122f,1.57f,1.57f));
        }

        // The shared interaction rig follows the currently boarded deck.
        // Authored lever geometry is already in each hull's own rest frame.
        internal void UseVessel(ShipType ship)
        {
            if(!Stations) return;
            vessel=ship;
            if(ship.Stern) CargoDoor??=new CargoDoor(game,motor);
            else if(CargoDoor!=null)
            {
                CargoDoor.Dispose();
                CargoDoor=null;
            }
            Stations.SetLocalPositionAndRotation(ship.ReactorShift,Facing(ship));
            // Any other hull has its own lever meshes baked in its deck
            // coordinates. Group all finishes around the same moving pivot.
            if(game.Crew?.Deck is KestrelModel deck && deck!=game.Model && !(visitingLever=deck.transform.Find("Visiting isolator")))
            {
                visitingLever=new GameObject("Visiting isolator").transform;
                visitingLever.SetParent(deck.transform,false);
                foreach(var part in deck.Parts)
                    if(part.Name=="Kestrel moving Isolator") part.Transform.SetParent(visitingLever,false);
            }
            redraw=0;
        }

        public Engineering(Expedition game)
        {
            this.game=game;
            motor=game.GetComponent<CharacterController>();
            Door=new EngineeringDoor(game,motor);
            var ship=game.weather.transform;
            if(game.Model && game.Model.Rig is ShipRig rig)
            {
                CargoDoor=new CargoDoor(game,motor,rig);
                return;
            }
            if(game.Interior!=null)
            {
                Stations=new GameObject("Engineering stations").transform;
                Stations.SetParent(game.Interior.Root,false);
                UseVessel(game.Hull);
                reactorPanel=new ReactorPanel(game,Stations);
                facing=Stations.rotation;
                pivot=Stations.TransformPoint(Hinge);
                lever=game.Interior.Get("Isolator");
                BoxCollider Contact(string name,Vector3 at,Vector3 size)
                {
                    var t=new GameObject(name).transform;
                    t.SetParent(Stations,false);
                    t.localPosition=at;
                    var box=t.gameObject.AddComponent<BoxCollider>();
                    box.size=size;
                    return box;
                }
                var handle=Contact("Drive isolator",Hinge,new(.143f,.049f,.143f));
                handle.center=new(0,0,.072f);
                target=handle;
                cabinet=Contact("Drive cabinet",new(0,1.048f,-9.26f),new(.712f,.355f,.069f));
            }
            else
            {
                pivot=Pivot;
                lever=game.avionics.transform.Find("DriveIsolator");
                target=ship.Find("Drive isolator")?.GetComponent<Collider>();
                cabinet=ship.Find("Drive cabinet")?.GetComponent<Collider>();
            }
            if (!lever || !target)
            {
                Debug.LogError("Drive isolator is unbound. Rebuild the cabin and scene with Shipyard.",game);
                return;
            }
            origin=lever.position;
            bind=lever.rotation;
            Pose();

            heat=ship.GetComponent<EntryHeat>();
            var mount=new GameObject("Engineering diagnostics").transform;
            mount.SetParent(Stations?Stations:ship,false);
            mount.SetLocalPositionAndRotation(Stations ? new(-.091f,1.048f,-9.214f) : new(-.158f,1.14f,-5.923f),
                Quaternion.Euler(0,180,0));
            if(Stations) mount.localScale=Vector3.one*.87f;
            ink=new Material(game.avionics.Graphics);
            display=new Panel(mount,game.avionics.Typeface,ink);
        }

        public void Dispose()
        {
            Door.Dispose();
            CargoDoor?.Dispose();
            reactorPanel?.Dispose();
            display?.Dispose();
            if(Stations) Object.Destroy(Stations.gameObject);
            if (ink) Object.Destroy(ink);
        }

        public static bool Outside(Vector3 feet)
        {
            if (Fleet.Active.Walls is HullWalls walls) return walls.Outside(feet);
            if (feet.y<-.3f || feet.z>4) return true;
            if (feet.z< -4.6f) return feet.z< -5.98f || Mathf.Abs(feet.x)>.95f || feet.y>2;
            return feet.x>1.78f || feet.x< -1.9f;
        }

        // Check both legs of the route around the seat, including clearance
        // to turn into the aisle. A blocked starboard passage still leaves port.
        public bool TryExit(bool preferRight,out Vector3 feet)
        {
            if(Kestrel.Active) { feet=KestrelWalk.HelmExit; return true; }
            float radius=motor.radius+motor.skinWidth+.01f;
            bool Clear(Vector3 point,Vector3 motion)
            {
                var bottom=point+Vector3.up*(radius+.02f);
                var top=point+Vector3.up*(game.Feet.StandingHeight-radius);
                return !Physics.CheckCapsule(bottom,top,radius,Physics.DefaultRaycastLayers,QueryTriggerInteraction.Ignore)
                    && !Physics.CapsuleCast(bottom,top,radius,motion.normalized,motion.magnitude,
                        Physics.DefaultRaycastLayers,QueryTriggerInteraction.Ignore);
            }
            feet=new(preferRight?.855f:-.855f,.024f,2.01f);
            for(int i=0;i<2;i++)
            {
                Vector3 turn=new(feet.x,feet.y,1.415f);
                if(Clear(feet,turn-feet) && Clear(turn,Vector3.left*turn.x)) return true;
                feet.x = -feet.x;
            }
            return false;
        }

        public bool CanUse(RaycastHit hit)
        {
            const float reach=1.36f;
            if(display==null || !target || game.Outside || !game.Feet.Grounded || stroke!=(Isolated?1:0)) return false;
            if(hit.collider==target) return hit.distance<=reach;
            if(!cabinet || hit.collider!=cabinet) return false;

            // The orange crossbar is 150 mm along the rotating arm. Accept a
            // near miss on its backing only if the grip itself is in sight.
            var eye=game.eyes.transform;
            Vector3 toGrip=target.transform.TransformPoint(0,0,.15f)-eye.position;
            float depth=Vector3.Dot(toGrip,eye.forward);
            if(depth<=0 || toGrip.sqrMagnitude>reach*reach) return false;
            float radius=Mathf.Min(.115f,depth*.18f);
            if((toGrip-eye.forward*depth).sqrMagnitude>radius*radius) return false;
            return Physics.Raycast(eye.position,toGrip,out var direct,toGrip.magnitude,
                Physics.DefaultRaycastLayers,QueryTriggerInteraction.Ignore) && direct.collider==target;
        }

        public bool CanUseReactor(RaycastHit hit,out bool boost)
        {
            boost=false;
            return reactorPanel!=null && !game.Outside && game.Feet.Grounded && !game.Crew.Visiting &&
                hit.distance<=1.65f && reactorPanel.TryTarget(hit,out boost);
        }

        public string ReactorPrompt(bool boost)
        {
            var core=game.Power.Reactor;
            if(!boost) return core.Enabled?"E   Shut down reactor":"E   Start reactor";
            if(!core.Enabled) return "Start reactor first";
            if(core.Cooling) return "Overdrive cooling";
            return core.Overdrive?"E   End overdrive":"E   Engage overdrive";
        }

        public void ToggleReactor(bool boost)
        {
            var core=game.Power.Reactor;
            if(core==null || game.Crew.Visiting) return;
            if(!boost) core.TogglePower();
            else if(!core.ToggleBoost()) return;
            game.SwitchSound(boost?core.Overdrive:core.Enabled);
        }

        public void Toggle()
        {
            if(game.Route.Active || display==null || !target || stroke!=(Isolated?1:0)) return;
            Isolated=!Isolated;
            if(Isolated) game.IsolateDrive();
            game.SwitchSound(!Isolated);
            redraw=0;
        }

        // The breaker of a hull that has no lever to swing.
        internal void Isolate()
        {
            if(game.Route.Active) return;
            Isolated=!Isolated;
            if(Isolated) game.IsolateDrive();
            game.SwitchSound(!Isolated);
        }

        // The owner already applied the propulsion cut. Followers only move
        // the lever and refresh the panel, never touching their parked drive.
        internal void FollowIsolator(bool isolated,bool boarding)
        {
            if(display==null || !target || (!boarding && Isolated==isolated)) return;
            Isolated=isolated;
            if(boarding)
            {
                stroke=isolated?1:0;
                Pose();
            }
            redraw=0;
        }

        void Pose()
        {
            float angle=Mathf.SmoothStep(-30,30,stroke);
            var turn=Quaternion.AngleAxis(angle,facing*Vector3.right);
            lever.SetPositionAndRotation(pivot+turn*(origin-pivot),turn*bind);
            if(visitingLever && visitingLever.gameObject.activeInHierarchy)
            {
                LeverPose(vessel,angle,out var at,out var swivel);
                visitingLever.SetLocalPositionAndRotation(at,swivel);
            }
            target.transform.localRotation=Quaternion.Euler(angle,0,0);
        }

        public void Tick(float dt)
        {
            Door.Tick(dt);
            CargoDoor?.Tick(dt);
            reactorPanel?.Tick(dt);
            if(display==null) return;
            float next=Mathf.MoveTowards(stroke,Isolated?1:0,dt/.23f);
            if(stroke!=next)
            {
                stroke=next;
                Pose();
            }
            redraw-=dt;
            if(redraw>0) return;
            redraw=.2f;
            Draw();
        }

        void Draw()
        {
            if(!game.Power.Live)
            {
                display.Present();
                return;
            }
            var font=game.avionics.Typeface;
            font.RequestCharactersInTexture("ABCDEFGHIJKLMNOPQRSTUVWXYZ0123456789k.-%/",64);
            ink.mainTexture=font.material.mainTexture;
            string state=Isolated?"ISOLATED":game.Starting?"STARTING":game.EngineOn?"RUNNING":game.EngineSpool>0?"STOPPING":"STANDBY";
            var color=Isolated?Amber:game.EngineOn?Cyan:Ink;
            display.Bar(-263,109,526,1.7f,Rule);
            display.Bar(-263,119,4,19,color);
            display.Text(-249,119,"ENGINEERING",21,Ink);
            display.Text(183,119,state,21,color,true,150);

            // Outer rail reads delivered thrust. The inner rail follows shaft
            // spin-down even after the contactor has opened.
            Vector2 centre=new(-158,4);
            display.Circle(centre,86,6,Rule,270,-135);
            display.Circle(centre,86,6,Cyan,270*game.Output,-135);
            display.Circle(centre,67,2,Rule,270,-135);
            display.Circle(centre,67,2,Amber,270*game.EngineSpool,-135);
            for(int i=0;i<=20;i++)
            {
                float angle=(i*13.5f-135)*Mathf.Deg2Rad;
                Vector2 axis=new(Mathf.Sin(angle),Mathf.Cos(angle));
                display.Line(centre+axis*81,centre+axis*(i%5==0?70:76),2,i%5==0?Ink:Muted);
            }
            display.Text(-158,26,"OUTPUT",15,Muted,true);
            display.Text(-158,-10,$"{game.Output*100:0} %",32,Ink,true);
            display.Text(-158,-73,$"SPOOL  {game.EngineSpool*100:0} %",15,Amber,true,115);

            void Meter(float y,string name,string value,float fraction,Color tint)
            {
                display.Text(-32,y,name,17,Ink);
                display.Text(216,y,value,19,tint,true,92);
                display.Bar(-32,y-17,294,5,Rule);
                display.Bar(-32,y-17,294*Mathf.Clamp01(fraction),5,tint);
            }
            Meter(66,"PACK CHARGE",$"{game.PowerPercent:0.0} %",game.PowerPercent*.01f,
                game.PowerPercent<15?Amber:Cyan);
            Meter(8,"HULL INTEGRITY",$"{game.damage.Integrity:0} %",game.damage.Integrity*.01f,
                game.damage.Integrity>0 && game.damage.CanSeal?Cyan:Amber);
            Meter(-50,"THERMAL LOAD",$"{100*heat.Flux:0} %",heat.Flux,heat.Flux>.65f?Amber:Cyan);
            display.Bar(-263,-91,526,1.7f,Rule);
            display.Text(-263,-128,$"TOTAL DRAW  {game.PowerDraw:0.00} kW",17,Ink,false,248);
            display.Text(22,-128,game.damage.CanSeal ? game.DoorOpen?"HATCH OPEN":"SEALS INTACT":"PRESSURE LEAK",
                17,game.damage.CanSeal?Muted:Amber);
            display.Present();
        }
    }
}
