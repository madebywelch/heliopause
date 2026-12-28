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
        public const float Pitch = 4.2f;

        // Match the viewer-facing surfaces in Tools/Blender/Kestrel/Game/helm.py.
        // An arc centred on the eye keeps all three rows in easy pointer reach.
        public static void PanelPose(int i, out Vector3 screenPosition, out Quaternion screenRotation,
            out Vector3 keysPosition, out Quaternion keysRotation, out float scale)
        {
            if(Fleet.Active.Plan is string plan)
            {
                // The inner screen to port and the two to starboard. Each bezel is
                // half as wide as Kestrel's and has room for its own keys.
                var table=ShipPlan.Load(plan).screens;
                var bezel=System.Array.Find(table,s=>s.name==(i==0?"Screen port 2":i==1?"Screen starboard 1":"Screen starboard 2"));
                var glass=bezel.center+bezel.normal*.004f;
                screenPosition=glass+bezel.up*.026f;
                keysPosition=glass-bezel.up*.083f;
                screenRotation=keysRotation=Quaternion.LookRotation(-bezel.normal,bezel.up);
                scale=bezel.width/.49f;
                return;
            }
            var turn=Quaternion.Euler(0,(i-1)*19.8f,0);
            var pivot=Seat+Vector3.forward*Eye.z;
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
        internal static bool Paired => sticks!=null;
        static ShipRig sticks;

        static Transform Grip(ShipRig rig,string name)
        {
            var body=rig.Plan.Find(rig.Plan.bodies,b=>b.name==name,name);
            var grip=new GameObject(name+" grip").transform;
            grip.SetParent(rig.Body(name),false);
            grip.localPosition=body.pivot+Vector3.up*.095f;
            return grip;
        }

        public static void Mount(KestrelModel model)
        {
            sticks=model.Rig;
            if(sticks!=null)
            {
                Stick=Grip(sticks,"Throttle");
                ThrottleGrip=Grip(sticks,"Stick");
                // The model draws what its screens could show. Live ones replace it.
                foreach(var part in model.Parts)
                {
                    if(part.Path=="Dray/Screens" && part.Parent=="Cab") part.Renderer.enabled=false;
                    if(part.Material!="Dray cabin screens / ceramic blackout") continue;
                    // A display is matt. As glaze it would mirror the seat over the figures.
                    var glass=part.Renderer.sharedMaterial;
                    glass.SetFloat("_Relief",0);
                    glass.SetFloat("_Smoothness",.42f);
                    glass.SetFloat("_ClearCoatMask",0);
                }
                return;
            }
            Stick=Attach(model,"Bridge | Stick",new(-.351f,.705f,.277f),new(-.351f,.798f,.298f));
            ThrottleGrip=Attach(model,"Bridge | Throttle",new(.351f,.705f,.277f),new(.351f,.778f,.256f));
        }

        public static void Drive(float throttle, float roll, float pitch, float yaw=0)
        {
            if(!Stick || !ThrottleGrip) return;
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
