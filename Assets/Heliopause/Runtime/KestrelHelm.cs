using Unity.Scripting.LifecycleManagement;
using UnityEngine;

namespace Heliopause
{
    [AutoStaticsCleanup]
    public static partial class KestrelHelm
    {
        // Suspension chair centres in cabin coordinates. Both eyes are anchored
        // to the seated body so free look rotates around the same point.
        // Of the ship this pilot flies, and Kestrel's for the old rig.
        static ShipType.Layout Deck => Fleet.Active.Deck??ShipType.Kestrel.Deck;
        public static Vector3 Seat => Deck.Helm;
        public static Vector3 Eye => Deck.Eye;
        // Degrees that the pilot looks down when nothing asks him to look elsewhere.
        public static float Pitch => Deck.Gaze;

        // Match the viewer-facing surfaces in Tools/Blender/Kestrel/Game/helm.py.
        // An arc centred on the eye keeps all three rows in easy pointer reach.
        public static void PanelPose(int i, out Vector3 screenPosition, out Quaternion screenRotation,
            out Vector3 keysPosition, out Quaternion keysRotation, out float scale, ShipType hull=null)
        {
            hull??=Fleet.Active;
            if(hull.Plan is string plan)
            {
                // Each bezel is smaller than Kestrel's and has room for its own keys.
                // The whole page has to fit, whichever way the glass is longer.
                var table=ShipPlan.Load(plan).screens;
                // A small ship has less glass than there are pages. What has none stays out of sight.
                if(hull.Displays[i] is not string name)
                {
                    (screenPosition,keysPosition,screenRotation,keysRotation,scale)=(Vector3.down*500,Vector3.down*500,Quaternion.identity,Quaternion.identity,.01f);
                    return;
                }
                var bezel=System.Array.Find(table,s=>s.name==name);
                var glass=bezel.center+bezel.normal*.004f;
                bool strip=hull.Strips;
                scale=Mathf.Min(bezel.width/.49f,bezel.height/(strip ? .448f : .31f));
                screenPosition=strip ? glass+bezel.up*(.055f*scale) : glass;
                keysPosition=strip ? glass-bezel.up*(.1753f*scale) : Vector3.down*500;
                screenRotation=keysRotation=Quaternion.LookRotation(-bezel.normal,bezel.up);
                return;
            }
            var turn=Quaternion.Euler(0,(i-1)*19.8f,0);
            var layout=hull.Deck??ShipType.Kestrel.Deck;
            var pivot=layout.Helm+Vector3.forward*layout.Eye.z;
            screenPosition=pivot+turn*new Vector3(0,1.037f,1.051f);
            screenRotation=turn*Quaternion.Euler(18,0,0);
            keysPosition=pivot+turn*new Vector3(0,.895f,.995f);
            keysRotation=turn*Quaternion.Euler(40,0,0);
            scale=.66f;
        }

        // Held in the left and in the right hand.
        public static Transform Stick { get; private set; }
        public static Transform ThrottleGrip { get; private set; }

        // The mesh may have several material passes. Reparent them to one
        // bearing, with a separate child at the actual glove contact point.
        static Transform Attach(KestrelModel model, string name, Vector3 bearing, Vector3 hand)
        {
            Transform pivot=null;
            foreach(var part in model.Parts)
            {
                if(part.Name!=name) continue;
                if(!pivot)
                {
                    pivot=new GameObject(name+" pivot").transform;
                    pivot.SetParent(part.Transform.parent,false);
                    pivot.localPosition=Seat+bearing;
                }
                part.Transform.SetParent(pivot,true);
            }
            if(!pivot) throw new System.InvalidOperationException("Kestrel missing "+name);
            var grip=new GameObject(name+" grip").transform;
            grip.SetParent(pivot,false);
            grip.localPosition=hand-bearing;
            return grip;
        }

        // Two sticks at the ends of the armrests. The left one lifts and slides
        // the ship, the right one turns it.
        internal static Vector3 RestGrip(ShipType ship,bool left)
        {
            if(ship.Plan==null) return left ? LeftHand : RightHand;
            if(ship==ShipType.Heron) return new(left?-.345f:.345f,.735f,.415f);
            var plan=ShipPlan.Load(ship.Plan);
            return GripPoint(plan,left?"Throttle":"Stick",ship.Channels?ChannelHeight:GripHeight)-ship.Deck.Helm;
        }

        static readonly Vector3 LeftHand=new(-.351f,.798f,.298f), RightHand=new(.351f,.778f,.256f);
        const float GripHeight=.095f;
        static ShipRig sticks;

        const float ChannelHeight=.155f;
        // Swift's handles lean aft from 20 mm below the bearing (swift/ship.py).
        // Relative to the hand marker, centre the glove 2 mm aft around the ridges.
        internal static readonly Quaternion SwiftLean=Quaternion.FromToRotation(Vector3.up,new Vector3(0,1,-.12f));
        internal static readonly Vector3 SwiftOffset=SwiftLean*new Vector3(0,.145f,-.002f)-Vector3.up*(ChannelHeight+.020f);

        static Vector3 GripPoint(ShipPlan plan,string name,float height) =>
            plan.Find(plan.bodies,b=>b.name==name,name).pivot+Vector3.up*height;

        static Transform Grip(ShipRig rig,string name,float height=GripHeight)
        {
            return Grip(rig.Body(name),name,GripPoint(rig.Plan,name,height));
        }

        static Transform Grip(Transform parent,string name,Vector3 point)
        {
            var grip=new GameObject(name+" grip").transform;
            grip.SetParent(parent,false);
            grip.localPosition=point;
            return grip;
        }

        internal static void PrepareGlass(KestrelModel model)
        {
            // The model draws what its screens could show. Live ones replace it.
            foreach(var part in model.Parts)
            {
                if(part.Path=="Dray/Screens") part.Idle=true;
                Matte(part);
            }
        }

        public static void Mount(KestrelModel model)
        {
            if(model.Works)
            {
                sticks=model.Rig;
                // Heron's grips are part of the chair mesh. Only the seat slides.
                if(model.Type==ShipType.Heron)
                {
                    var chair=sticks.Body("Pilot seat");
                    Stick=Grip(chair,"Throttle",Seat+RestGrip(model.Type,true));
                    ThrottleGrip=Grip(chair,"Stick",Seat+RestGrip(model.Type,false));
                    return;
                }
                (Stick,ThrottleGrip)=(Grip(sticks,"Throttle",ChannelHeight),Grip(sticks,"Stick",ChannelHeight));
                return;
            }
            sticks=model.Rig;
            if(sticks!=null)
            {
                Stick=Grip(sticks,"Throttle");
                ThrottleGrip=Grip(sticks,"Stick");
                PrepareGlass(model);
                return;
            }
            Stick=Attach(model,"Bridge | Stick",new(-.351f,.705f,.277f),LeftHand);
            ThrottleGrip=Attach(model,"Bridge | Throttle",new(.351f,.705f,.277f),RightHand);
        }

        internal static void Matte(KestrelModel.Part part)
        {
            if(!part.Material.EndsWith("screens / ceramic blackout",System.StringComparison.Ordinal)) return;
            // A display is matt. As glaze it would mirror the seat over the figures.
            var glass=part.Renderer.sharedMaterial;
            glass.SetFloat("_Relief",0);
            glass.SetFloat("_Smoothness",.42f);
            glass.SetFloat("_ClearCoatMask",0);
        }

        public static void Drive(float throttle, float roll, float pitch, float yaw=0)
        {
            if(!Stick || !ThrottleGrip) return;
            if(sticks?.Works is ChannelRig works)
            {
                if(works.Plan is HeronPlan) return;
                works["stick pitch"]=14*pitch;
                works["stick roll"]=14*roll;
                works["throttle"]=-12*throttle;
                works.Pose();
                return;
            }
            if(sticks!=null)
            {
                sticks.Tilt("Stick",Quaternion.Euler(-14*Mathf.Clamp(pitch,-1,1),16*Mathf.Clamp(yaw,-1,1),-14*Mathf.Clamp(roll,-1,1)));
                sticks.Tilt("Throttle",Quaternion.Euler(Mathf.Lerp(0,12,throttle),0,0));
                return;
            }
            Stick.parent.localRotation=Quaternion.Euler(-14*Mathf.Clamp(pitch,-1,1),
                16*Mathf.Clamp(yaw,-1,1),-17*Mathf.Clamp(roll,-1,1));
            ThrottleGrip.parent.localRotation=Quaternion.Euler(Mathf.Lerp(-12,32,throttle),0,0);
        }

        public static void Unmount()
        {
            Stick=ThrottleGrip=null;
            sticks=null;
        }
    }
}
