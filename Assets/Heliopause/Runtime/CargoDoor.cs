using UnityEngine;

namespace Heliopause
{
    public sealed class CargoDoor
    {
        const float Reach=1.85f, Duration=.87f;

        readonly Expedition game;
        readonly CharacterController motor;
        readonly Leaf rig;
        readonly float plane, middle, half;
        // Middle and half the height of the clear opening.
        readonly float level, tall;
        readonly AudioSource drive;
        readonly Collider[] contacts=new Collider[8];
        internal Transform Root => rig.Root;
        internal TouchPlate Panel => rig.panel;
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

        internal bool Aim(Ray ray,float reach=Reach) => Physics.Raycast(ray,out var hit,reach,
            Physics.DefaultRaycastLayers,QueryTriggerInteraction.Ignore) && rig.Target(hit.collider);

        bool byHand;
        public void Toggle()
        {
            if(Open && Occupied) return;
            // Only the lock is emptied. The crew keeps its air.
            if(!Open && Spills && game.Bay.Door.Open) game.Bay.Door.Toggle();
            Open=!Open;
            byHand=game.ManualDoors;
            if(!byHand) EngineeringDoor.Play(game,drive,Open,.97f);
        }

        internal void Follow(bool open,float stroke,bool boarding)
        {
            if(open!=Open && !boarding && !game.ManualDoors) EngineeringDoor.Play(game,drive,open,.97f);
            Open=open;
            Progress=stroke;
            rig.Pose(stroke);
        }

        internal void Tick(float dt)
        {
            if(game.Crew?.Visiting==true || Progress==(Open?1:0)) return;
            if(game.Power.Live) byHand=false;
            if(!Open && Occupied) Toggle();
            Progress=game.DoorTravel(Progress,Open?1:0,dt,Duration,byHand);
            rig.Pose(Progress);
        }

        internal void Dispose()
        {
            if(!rig.Root) return;
            rig.Root.gameObject.SetActive(false);
            Object.Destroy(rig.Root.gameObject);
        }

        sealed class Leaf
        {
            readonly ShipRig hull;
            readonly BoxCollider leaf;
            internal readonly TouchPlate panel;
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
    }
}
