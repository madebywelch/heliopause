using System;
using System.Runtime.InteropServices;
using UnityEngine;
using UnityEngine.Rendering;

namespace Heliopause
{
    // Only in the Windows player. Unity itself refuses Direct3D 12 on cards below feature level 12.1 and on drivers it
    // knows to be broken. When Vulkan fails as well it goes on with Direct3D 11, for which this game has no shaders, and
    // shows a black window without a word. Say what is wrong instead. What the log needs for a report comes first.
    static class GraphicsCheck
    {
        [DllImport("user32.dll",CharSet=CharSet.Unicode)]
        static extern int MessageBoxW(IntPtr owner,string text,string title,uint kind);

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.BeforeSplashScreen)]
        static void Check()
        {
            if(Application.isEditor || Application.isBatchMode) return;
            var api=SystemInfo.graphicsDeviceType;
            Debug.Log($"Windows check: {SystemInfo.operatingSystem}, {SystemInfo.processorType}, {SystemInfo.systemMemorySize} MB, "+
                $"{SystemInfo.graphicsDeviceName}, {SystemInfo.graphicsMemorySize} MB, {SystemInfo.graphicsDeviceVersion}, {api}, "+
                $"screen {Screen.currentResolution}, srgb blit {Display.main.requiresSrgbBlitToBackbuffer} "+
                $"intermediate {Display.main.requiresBlitToBackbuffer}");
            if(api is GraphicsDeviceType.Direct3D12 or GraphicsDeviceType.Vulkan) return;
            MessageBoxW(IntPtr.Zero,"Heliopause cannot use the graphics card of this PC.\n\n"+
                $"Card: {SystemInfo.graphicsDeviceName}\n\n"+
                "Install the newest driver from NVIDIA, AMD or Intel, restart the PC and try again. "+
                "If this message comes back, the card is too old for the game.","Heliopause",0x10);
            System.Diagnostics.Process.GetCurrentProcess().Kill();
        }
    }
}
