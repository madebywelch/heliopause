using UnityEngine;

namespace Heliopause
{
    // The Blender arch is a closed extrusion. Both leaves run on its cargo
    // face, clear of the two captive gaskets and the sloping 28 mm sill.
    public sealed class CargoDoor
    {
        public const float Plane=-9.60f;
        internal const float RigTravel=1.3f;
        const float Reach=1.85f, Duration=.87f;
        public static readonly Vector3 ForwardPad=new(.782f,1.24f,Plane+.352f);
        public static readonly Vector3 AftPad=new(-.811f,1.24f,Plane-.099f);

        readonly Expedition game;
        readonly CharacterController motor;
        readonly IGate rig;
        readonly float plane=Plane, half=.75f;
        readonly AudioSource drive;
        readonly Collider[] contacts=new Collider[8];
        internal Transform Root => rig.Root;
        public bool Open {get;private set;}
        internal float Progress {get;private set;}
        public float Aperture => Mathf.SmoothStep(0,1,Progress);
        public string Prompt => !Open?"E   Open cargo bulkhead":
            Occupied?"Stand clear of the doorway":"E   Close cargo bulkhead";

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
            var leaf=new Leaf(hull);
            rig=leaf;
            plane=leaf.Root.localPosition.z;
            half=leaf.Half;
            drive=EngineeringDoor.Motor(rig.Root);
        }

        internal bool Blocked(Vector3 feet)
        {
            float radius=motor.radius+motor.skinWidth;
            return feet.y>-.4f && feet.y<(game.steps.Overturned ? 2.4f : 2.02f) && Mathf.Abs(feet.z-plane)<radius+.09f &&
                Mathf.Abs(feet.x)<half+radius;
        }

        internal bool Occupied
        {
            get
            {
                if(Blocked(motor.transform.position) || game.Crew?.CargoDoorBlocked==true) return true;
                // Check solids too. Leave the sill, ceiling and jambs outside
                // the sensing volume, and ignore the moving leaves themselves.
                int count=Physics.OverlapBoxNonAlloc(rig.Root.TransformPoint(new(0,1,0)),
                    new(half-.007f,.97f,.044f),contacts,rig.Root.rotation,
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
            internal readonly float Half;
            public Transform Root {get;}

            internal Leaf(ShipRig hull)
            {
                this.hull=hull;
                var opening=hull.Plan.Door("Hold door");
                Half=opening.size.x*.5f;
                Root=new GameObject("Hold door").transform;
                Root.SetParent(hull.Root,false);
                Root.localPosition=Vector3.forward*opening.center.z;
                leaf=hull.Solid("Hold door","Hold door leaf");
                panel=new TouchPlate(hull.Root,opening.panels,Sign.Door);
                Pose(0);
            }

            public bool Target(Collider hit) => hit==leaf || panel.Owns(hit);
            public void Pose(float stroke)
            {
                hull.Slide("Hold door",RigTravel*Mathf.SmoothStep(0,1,stroke));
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
