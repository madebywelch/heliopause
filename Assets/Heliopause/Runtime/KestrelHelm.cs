using Unity.Scripting.LifecycleManagement;
using UnityEngine;

namespace Heliopause
{
    [AutoStaticsCleanup]
    public static partial class KestrelHelm
    {
        // Suspension chair centres in cabin coordinates. Both eyes are anchored
        // to the seated body so free look rotates around the same point.
        public static readonly Vector3 Seat = new(.91f,0,8.83f);
        public static readonly Vector3 Observer = new(-.91f,0,8.83f);
        public static readonly Vector3 Eye = new(0,1.35f,.09f);
        public const float Pitch = 4.2f;

        // Match the viewer-facing surfaces in Tools/Blender/Kestrel/Game/helm.py.
        // An arc centred on the eye keeps all three rows in easy pointer reach.
        public static void PanelPose(int i, out Vector3 screenPosition, out Quaternion screenRotation,
            out Vector3 keysPosition, out Quaternion keysRotation, out float scale)
        {
            var turn=Quaternion.Euler(0,(i-1)*19.8f,0);
            var pivot=Seat+Vector3.forward*Eye.z;
            screenPosition=pivot+turn*new Vector3(0,1.037f,1.051f);
            screenRotation=turn*Quaternion.Euler(18,0,0);
            keysPosition=pivot+turn*new Vector3(0,.895f,.995f);
            keysRotation=turn*Quaternion.Euler(40,0,0);
            scale=.66f;
        }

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

        public static void Mount(KestrelModel model)
        {
            Stick=Attach(model,"Bridge | Stick",new(-.351f,.705f,.277f),new(-.351f,.798f,.298f));
            ThrottleGrip=Attach(model,"Bridge | Throttle",new(.351f,.705f,.277f),new(.351f,.778f,.256f));
        }

        public static void Drive(float throttle, float roll, float pitch, float yaw=0)
        {
            if(!Stick || !ThrottleGrip) return;
            Stick.parent.localRotation=Quaternion.Euler(-14*Mathf.Clamp(pitch,-1,1),
                16*Mathf.Clamp(yaw,-1,1),-17*Mathf.Clamp(roll,-1,1));
            ThrottleGrip.parent.localRotation=Quaternion.Euler(Mathf.Lerp(-12,32,throttle),0,0);
        }

        public static void Unmount() => Stick=ThrottleGrip=null;
    }
}
