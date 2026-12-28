using UnityEngine;
using UnityEngine.Rendering;

namespace Heliopause
{
    // Only in the Windows player. Unity switches the encoding of colours off while it draws OnGUI. Metal and Vulkan
    // ignore that. Direct3D 12 obeys, and every text and panel comes out as dark as its linear value: 93 129 148 where
    // the menu asks for 163 188 201. Switch it on again before the first of them is drawn.
    [DefaultExecutionOrder(-30000)]
    sealed class InterfaceLight : MonoBehaviour
    {
        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.AfterSceneLoad)]
        static void Install()
        {
            if(Application.isEditor || SystemInfo.graphicsDeviceType!=GraphicsDeviceType.Direct3D12) return;
            var keeper=new GameObject("Interface light");
            DontDestroyOnLoad(keeper);
            keeper.AddComponent<InterfaceLight>();
        }

        void OnGUI()
        {
            // The highest depth is drawn first.
            GUI.depth=10000;
            if(Event.current.type==EventType.Repaint) GL.sRGBWrite=true;
        }
    }
}
