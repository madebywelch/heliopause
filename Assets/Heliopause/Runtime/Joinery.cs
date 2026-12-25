using System;
using System.Collections.Generic;
using UnityEngine;

namespace Heliopause
{
    // Locker origins are on the two physical pins exported by cabin.py.
    // Translation is reserved for drawer runners and the telescoping door.
    public sealed class Joinery : MonoBehaviour
    {
        [SerializeField] Expedition game;
        [SerializeField] BoxCollider[] leaves;
        Part[] parts;
        Part[] panels;
        Part obstruction;
        const int CapsuleSegments = 8;
        float lowerY, sampleStep, radiusSquared;
        float obstructionUntil;

        sealed class Part
        {
            public BoxCollider shape;
            public Bounds closed;
            public Vector3 origin, slide, axis, hinge;
            public Quaternion orientation;
            public float angle, progress;
            public bool open, bathroom;
            public string title;
            public Part[] interlock;

            public void Pose(float progress, out Vector3 position, out Quaternion rotation)
            {
                float t = Mathf.SmoothStep(0,1,progress);
                rotation = angle==0 ? Quaternion.identity : Quaternion.AngleAxis(angle*t,axis);
                position = origin + slide*t + (hinge-rotation*hinge);
            }
        }

#if UNITY_EDITOR
        public void Initialize(Expedition expedition)
        {
            game = expedition;
            var moving = new List<BoxCollider>();
            foreach (var mesh in GetComponentsInChildren<MeshRenderer>())
            {
                string name = mesh.name;
                if (!name.Contains("Drawer") && !name.Contains("Locker") && name!="GalleyRack" &&
                    !name.StartsWith("WetPanel",StringComparison.Ordinal)) continue;
                if (name=="AftLockers") continue;
                if (name.Contains("Locker") && mesh.transform.localPosition.sqrMagnitude<.01f)
                    throw new InvalidOperationException($"Missing hinge origin on {name}. Re-export Cabin.fbx.");
                var shape = mesh.gameObject.AddComponent<BoxCollider>();
                shape.center = mesh.localBounds.center;
                shape.size = mesh.localBounds.size;
                moving.Add(shape);
            }
            leaves = moving.ToArray();
        }
#endif

        void Awake()
        {
            if (!game || (!Kestrel.Active && (leaves==null || leaves.Length==0 || Array.Exists(leaves,leaf=>!leaf))))
            {
                Debug.LogError("Cabin joinery is unbound. Rebuild the scene with Shipyard.",this);
                enabled=false;
                return;
            }
            var motor=game.GetComponent<CharacterController>();
            sampleStep=(motor.height-2*motor.radius)/CapsuleSegments;
            lowerY=motor.center.y-(motor.height*.5f-motor.radius);
            // Expand each sample to cover the capsule midway to the next one.
            radiusSquared=motor.radius*motor.radius+sampleStep*sampleStep*.25f;
            if (Kestrel.Active) return;
            Physics.SyncTransforms();
            parts = Array.ConvertAll(leaves,Bind);
            panels = Array.FindAll(parts,part=>part.bathroom);
        }

        internal void BindInterior(KestrelInterior cabin)
        {
            var moving=new List<Part>();
            void Attach(string name,string title,Vector3 slide,float angle=0,Vector3 hinge=default,bool bathroom=false)
            {
                var shape=cabin.Shape(name);
                moving.Add(new Part {shape=shape,closed=cabin.Envelope(name),orientation=Quaternion.identity,
                    slide=slide,title=title,axis=Vector3.up,angle=angle,hinge=hinge,bathroom=bathroom});
            }
            for(int i=0;i<2;i++)
            {
                Attach("Privacy"+i,"wet room",Vector3.forward*(i==0?.565f:-.565f),bathroom:true);
                Attach("Vanity"+i,"vanity drawer",Vector3.right*.305f);
                Attach("Cold"+i,"pantry",default,83,new(-1.295f-.589f*i,0,-.309f));
            }
            for(int i=0;i<3;i++)
            {
                Attach("Boot"+i,"boot drawer",Vector3.left*.432f);
                Attach("Side"+i,"sideboard drawer",Vector3.forward*.381f);
                Attach("Locker"+i,"equipment locker",default,74,new(2.818f,0,-1.4835f-.455f*i));
                Attach("Upper"+i,"sideboard locker",default,82,new(3.4045f-.701f*i,0,-.655f));
                Attach("Tall"+i,"galley locker",default,-82,new(-2.807f,0,1.8555f-.697f*i));
            }
            for(int i=0;i<8;i++)
                if(i>=3 && i<=6)
                {
                    for(int j=0;j<3;j++) Attach("Pan"+i+j,"galley drawer",Vector3.right*.332f);
                }
                else Attach("Galley"+i,"galley cupboard",default,-85,new(-2.541f,0,5.3825f-.687f*i));
            // Three leaves turn across the same corner at different heights.
            // Keep both sweeps clear until the competing door is fully latched.
            var pantry=moving.Find(p=>p.shape.name=="Cold1");
            pantry.interlock=moving.FindAll(p=>p.shape.name is "Galley7" or "Tall2").ToArray();
            foreach(var other in pantry.interlock) other.interlock=new[]{pantry};
            parts=moving.ToArray();
            panels=Array.FindAll(parts,part=>part.bathroom);
        }

        static Part Bind(BoxCollider shape)
        {
            string name = shape.name;
            var b = shape.bounds;
            float side = Mathf.Sign(b.center.x);
            var part = new Part
            {
                shape=shape, origin=shape.transform.position, orientation=shape.transform.rotation, closed=b
            };
            if (name.StartsWith("WetPanel",StringComparison.Ordinal))
            {
                part.bathroom=true;
                part.slide=Vector3.forward*(name=="WetPanel0" ? 1f : name=="WetPanel1" ? .61f : .22f);
                part.title="wet room";
            }
            else if (name.StartsWith("Stern",StringComparison.Ordinal))
            {
                part.axis=Vector3.up;
                part.angle=83;
                part.title="aft locker";
            }
            else if (name.Contains("Drawer") || name=="GalleyRack")
            {
                bool bridge = name.StartsWith("Bridge",StringComparison.Ordinal);
                part.slide=Vector3.left*side*(bridge ? .224f : .344f);
                part.title=bridge ? "tool drawer" : side>0 ? "berth drawer" : "galley drawer";
            }
            else if (name.StartsWith("Port",StringComparison.Ordinal) || name.StartsWith("Starboard",StringComparison.Ordinal))
            {
                part.axis=Vector3.up;
                part.angle=side*82;
                part.title="bridge locker";
            }
            else
            {
                part.axis=Vector3.forward;
                part.angle=-side*83;
                part.title=side<0 ? "pantry" : "overhead locker";
            }
            return part;
        }

        public string PointAt(Vector3 origin, Vector3 direction, bool activate)
        {
            if (parts==null || game.Seat!=Expedition.Station.Walking) return null;
            var ray = new Ray(origin,direction);
            float best=2.35f;
            Part choice=null;
            foreach (var part in parts)
            {
                if (!part.shape.bounds.IntersectRay(ray,out float d) || d>best ||
                    !part.shape.Raycast(ray,out var hit,best)) continue;
                // The panels slide behind the fixed partition.
                if (!Kestrel.Active && part.bathroom && origin.x>-.62f && hit.point.z> -2.906f) continue;
                best=hit.distance;
                choice=part;
            }
            if (choice==null) return null;
            if (Physics.Raycast(ray,out var blocker,best,Physics.DefaultRaycastLayers,QueryTriggerInteraction.Ignore) &&
                blocker.collider!=choice.shape && blocker.distance<best-(Kestrel.Active?.012f:.108f)) return null;
            if (!choice.open && choice.interlock!=null)
                foreach (var other in choice.interlock)
                    if (other.open || other.progress>0) return "Close "+other.title+" first";
            if (activate)
            {
                SetOpen(choice,!choice.open);
                obstructionUntil=0;
                if (choice.bathroom && game.foley && game.weather.latch)
                    game.foley.PlayOneShot(game.weather.latch.clip,.28f*game.Settings.cues);
                else game.SwitchSound(!choice.open);
            }
            if (Time.time<obstructionUntil && (choice==obstruction || choice.bathroom && obstruction.bathroom))
                return "Step clear";
            return (choice.open ? "Close " : "Open ")+choice.title;
        }

        void SetOpen(Part part,bool open)
        {
            part.open=open;
            if (part.bathroom)
                foreach (var panel in panels) panel.open=open;
        }

        void Update()
        {
            if (parts==null || game.Paused || game.Lost) return;
            foreach (var part in parts)
            {
                // The sliding leaves advance or reverse as one door.
                if (part.bathroom && part!=panels[0]) continue;
                float desired=part.open ? 1 : 0;
                if (part.progress==desired) continue;
                float duration=part.bathroom ? .72f : part.angle!=0 ? .57f : .43f;
                float next=Mathf.MoveTowards(part.progress,desired,Time.deltaTime/duration);
                bool blocked=false;
                if (game.Seat==Expedition.Station.Walking)
                {
                    if (part.bathroom)
                    {
                        foreach (var panel in panels)
                            if (Blocked(panel,next)) { blocked=true; break; }
                    }
                    else blocked=Blocked(part,next);
                }
                if (blocked)
                {
                    SetOpen(part,!part.open);
                    obstruction=part;
                    obstructionUntil=Time.time+1.2f;
                    continue;
                }
                if (part.bathroom)
                    foreach (var panel in panels) Move(panel,next);
                else Move(part,next);
            }
        }

        static void Move(Part part,float progress)
        {
            part.progress=progress;
            part.Pose(progress,out var position,out var rotation);
            part.shape.transform.SetPositionAndRotation(position,rotation*part.orientation);
        }

        bool Blocked(Part part,float next)
        {
            // CharacterController skin can already touch the door. Allow it to
            // slide past or move away, otherwise it could reverse indefinitely.
            int steps=Mathf.Max(1,Mathf.CeilToInt(Mathf.Abs(next-part.progress)*12));
            float previous=ClearanceSquared(part,part.progress);
            for(int i=1;i<=steps;i++)
            {
                float clearance=ClearanceSquared(part,Mathf.Lerp(part.progress,next,(float)i/steps));
                if(clearance<radiusSquared && clearance<previous-.000001f) return true;
                previous=clearance;
            }
            return false;
        }

        float ClearanceSquared(Part part,float progress)
        {
            part.Pose(progress,out var position,out var rotation);
            Quaternion inverse=Quaternion.Inverse(rotation);
            var foot=game.transform.position;
            float distance=float.PositiveInfinity;
            for (int i=0; i<=CapsuleSegments; i++)
            {
                Vector3 point=foot+Vector3.up*(lowerY+i*sampleStep);
                distance=Mathf.Min(distance,part.closed.SqrDistance(part.origin+inverse*(point-position)));
            }
            return distance;
        }
    }
}
