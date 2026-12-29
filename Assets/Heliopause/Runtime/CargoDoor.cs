using UnityEngine;

namespace Heliopause
{
    // The Blender arch is a closed extrusion. Both leaves run on its cargo
    // face, clear of the two captive gaskets and the sloping 28 mm sill.
    public sealed class CargoDoor
    {
        public const float Plane=-9.60f;
        const float Reach=1.85f, Duration=.87f;
        public static readonly Vector3 ForwardPad=new(.782f,1.24f,Plane+.352f);
        public static readonly Vector3 AftPad=new(-.811f,1.24f,Plane-.099f);

        readonly Expedition game;
        readonly CharacterController motor;
        readonly IGate rig;
        readonly float plane=Plane, middle, half=.75f;
        // Middle and half the height of the clear opening.
        readonly float level=1, tall=.97f;
        readonly AudioSource drive;
        readonly Collider[] contacts=new Collider[8];
        internal Transform Root => rig.Root;
        public bool Open {get;private set;}
        internal float Progress {get;private set;}
        public float Aperture => Mathf.SmoothStep(0,1,Progress);
        public string Prompt => Open ? Occupied?"Stand clear of the doorway":"E   Close "+Name :
            "E   Open "+Name+(Spills ? "     "+game.Price(ShipAir.Room.Engineering) : game.Leeway(ShipAir.Control.Cargo))+
            (!Open && Spills && game.Bay.Door.Open ? "     The inner door shuts to keep the rest" : "");
        bool Airy => game.ObservedHull.Air.Airy;
        string Name => game.ObservedHull.Air.Title(ShipAir.Control.Cargo)??"cargo bulkhead";
        // There is nothing but the open drill room behind it.
        bool Spills => Airy && game.Presses(ShipAir.Room.Engineering);

        internal CargoDoor(Expedition owner,CharacterController player)
        {
            game=owner;
            motor=player;
            rig=new Rig(game.weather.transform);
            var actuator=new GameObject("Cargo gate drive").transform;
            actuator.SetParent(rig.Root,false);
            actuator.localPosition=new(0,2.06f,0);
            drive=EngineeringDoor.Motor(actuator);
        }

        // The single leaf of a hull with a plan, which slides into its bulkhead.
        internal CargoDoor(Expedition owner,CharacterController player,ShipRig hull)
        {
            game=owner;
            motor=player;
            var leaf=new Leaf(hull,game.Hull);
            rig=leaf;
            (middle,plane)=(leaf.Root.localPosition.x,leaf.Root.localPosition.z);
            (half,level,tall)=(leaf.Half,leaf.Level,leaf.Tall);
            drive=EngineeringDoor.Motor(rig.Root);
        }

        internal bool Blocked(Vector3 feet)
        {
            float radius=motor.radius+motor.skinWidth;
            return feet.y>-.4f && feet.y<(game.steps.Overturned ? 2.4f : 2.02f) && Mathf.Abs(feet.z-plane)<radius+.09f &&
                Mathf.Abs(feet.x-middle)<half+radius;
        }

        internal bool Occupied
        {
            get
            {
                if(Blocked(motor.transform.position) || game.Crew?.CargoDoorBlocked==true) return true;
                // Check solids too. Leave the sill, ceiling and jambs outside
                // the sensing volume, and ignore the moving leaves themselves.
                int count=Physics.OverlapBoxNonAlloc(rig.Root.TransformPoint(new(0,level,0)),
                    new(half-.007f,tall,.044f),contacts,rig.Root.rotation,
                    Physics.DefaultRaycastLayers,QueryTriggerInteraction.Ignore);
                for(int i=0;i<count;i++)
                    if(!rig.Target(contacts[i]) && !contacts[i].transform.IsChildOf(rig.Root)) return true;
                return count==contacts.Length;
            }
        }

        bool Contact(RaycastHit hit) => hit.collider && hit.distance<=Reach && rig.Target(hit.collider);

        public bool CanUse(RaycastHit hit) => !game.Outside && game.Feet.Grounded && Contact(hit);

        internal bool Aim(Ray ray) => Physics.Raycast(ray,out var hit,Reach,
            Physics.DefaultRaycastLayers,QueryTriggerInteraction.Ignore) && Contact(hit);

        public void Toggle()
        {
            if(Open && Occupied) return;
            // Only the lock is emptied. The crew keeps its air.
            if(!Open && Spills && game.Bay.Door.Open) game.Bay.Door.Toggle();
            Open=!Open;
            EngineeringDoor.Play(game,drive,Open,.97f);
        }

        internal void Follow(bool open,float stroke,bool boarding)
        {
            if(open!=Open && !boarding) EngineeringDoor.Play(game,drive,open,.97f);
            Open=open;
            Progress=stroke;
            rig.Pose(stroke);
        }

        internal void Tick(float dt)
        {
            if(game.Crew?.Visiting==true || Progress==(Open?1:0)) return;
            if(!Open && Occupied) Toggle();
            Progress=Mathf.MoveTowards(Progress,Open?1:0,dt/Duration);
            rig.Pose(Progress);
        }

        internal void Dispose()
        {
            if(!rig.Root) return;
            rig.Root.gameObject.SetActive(false);
            Object.Destroy(rig.Root.gameObject);
        }

        interface IGate
        {
            Transform Root {get;}
            bool Target(Collider hit);
            void Pose(float stroke);
        }

        sealed class Leaf : IGate
        {
            readonly ShipRig hull;
            readonly BoxCollider leaf;
            readonly TouchPlate panel;
            internal readonly float Half,Level,Tall;
            readonly string door;
            public Transform Root {get;}

            internal Leaf(ShipRig hull,ShipType ship)
            {
                this.hull=hull;
                door=ship.Air.Leaf(ShipAir.Control.Cargo);
                var opening=hull.Plan.Door(door);
                Half=opening.size.x*.5f;
                // The sill, the head and whatever lies on the floor stay out of it.
                (Level,Tall)=(opening.center.y-.075f,opening.size.y*.5f-.105f);
                Root=new GameObject(door).transform;
                Root.SetParent(hull.Root,false);
                Root.localPosition=new(opening.center.x,0,opening.center.z);
                leaf=hull.Leaf(door);
                panel=hull.Control(door);
                Pose(0);
            }

            public bool Target(Collider hit) => hit==leaf || panel.Owns(hit);
            public void Pose(float stroke)
            {
                hull.Open(door,Mathf.SmoothStep(0,1,stroke));
                panel.Show(stroke);
            }
        }

        // Nearby peer hulls use the same physical gate, without a second
        // actuator, interaction target or independent simulation.
        internal sealed class Rig : IGate
        {
            public Transform Root {get;}
            readonly BoxCollider aft,forward;
            readonly Transform left,right;
            float last=-1;

            public bool Target(Collider hit) => hit==aft || hit==forward ||
                hit.transform==left || hit.transform==right;

            internal Rig(Transform parent)
            {
                (Root,left,right)=CargoInterior.Gate(parent);
                Root.localPosition=Vector3.forward*Plane;
                static BoxCollider Box(Transform child,Vector3 position,Vector3 size)
                {
                    var box=child.gameObject.AddComponent<BoxCollider>();
                    box.center=position;
                    box.size=size;
                    return box;
                }
                Box(Root,new(0,2.06f,-.014f),new(3.19f,.084f,.124f));
                for(int i=0;i<2;i++)
                {
                    Box(Root,new((i==0?-1:1)*1.183f,1.019f,-.012f),new(.866f,1.998f,.128f));
                    Box(i==0?left:right,new(.39f,1.018f,0),new(.78f,1.996f,.058f));
                }
                forward=Box(Root,ForwardPad-Vector3.forward*Plane,new(.064f,.20f,.060f));
                aft=Box(Root,AftPad-Vector3.forward*Plane,new(.095f,.20f,.060f));
                left.localRotation=Quaternion.Euler(0,180,0);
                Pose(0);
            }

            public void Pose(float stroke)
            {
                if(stroke==last) return;
                last=stroke;
                var offset=Vector3.right*(.764f*Mathf.SmoothStep(0,1,stroke));
                left.localPosition=-offset;
                right.localPosition=offset;
            }
        }
    }
}
