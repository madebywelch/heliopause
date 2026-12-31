using System;
using System.Runtime.InteropServices;
using System.Text;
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

        [DllImport("advapi32.dll",CharSet=CharSet.Unicode)]
        static extern int RegGetValueW(IntPtr key,string path,string name,uint flags,IntPtr type,StringBuilder value,ref uint bytes);

        static string Read(string path,string name)
        {
            var value=new StringBuilder(256);
            uint bytes=512;
            // HKEY_LOCAL_MACHINE, REG_SZ only. Missing or unreadable values leave startup alone.
            return RegGetValueW(new IntPtr(unchecked((int)0x80000002)),path,name,2,IntPtr.Zero,value,ref bytes)==0
                ? value.ToString() : null;
        }

        static string IntelDriver(int device)
        {
            string prefix=$@"PCI\VEN_8086&DEV_{device:X4}";
            string driver=null;
            for(int i=0;i<16;i++)
            {
                string path=@"SYSTEM\CurrentControlSet\Control\Class\{4d36e968-e325-11ce-bfc1-08002be10318}\"+i.ToString("D4");
                if(Read(path,"MatchingDeviceId")?.StartsWith(prefix,StringComparison.OrdinalIgnoreCase)!=true) continue;
                string version=Read(path,"DriverVersion");
                if(version==null || (driver!=null && driver!=version)) return null;
                driver=version;
            }
            return driver;
        }

        // Intel's December 2021 release is the last one we have seen fail.
        internal static bool Warn(GraphicsDeviceType api,int vendor,string driver) =>
            api==GraphicsDeviceType.Vulkan && vendor==0x8086 && Version.TryParse(driver,out var v) &&
            v.Major>0 && v.Revision>=0 && v<=new Version(30,0,101,1191);

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.BeforeSplashScreen)]
        static void Check()
        {
            if(Application.isEditor || Application.isBatchMode) return;
            Debug.Log($"Windows before splash at {Time.realtimeSinceStartupAsDouble:F3} s");
            var api=SystemInfo.graphicsDeviceType;
            Debug.Log($"Windows check: {SystemInfo.operatingSystem}, {SystemInfo.processorType}, {SystemInfo.systemMemorySize} MB, "+
                $"{SystemInfo.graphicsDeviceName}, {SystemInfo.graphicsMemorySize} MB, {SystemInfo.graphicsDeviceVersion}, {api}, "+
                $"screen {Screen.currentResolution}, srgb blit {Display.main.requiresSrgbBlitToBackbuffer} "+
                $"intermediate {Display.main.requiresBlitToBackbuffer}");
            if(api==GraphicsDeviceType.Direct3D12) return;
            if(api==GraphicsDeviceType.Vulkan)
            {
                int vendor=SystemInfo.graphicsDeviceVendorID;
                if(vendor!=0x8086) return;
                string driver=IntelDriver(SystemInfo.graphicsDeviceID);
                Debug.Log($"Intel graphics driver: {driver ?? "unknown"}");
                if(!Warn(api,vendor,driver)) return;
                // Yes/No, warning, default No. Declining is a clean exit for the launcher.
                if(MessageBoxW(IntPtr.Zero,$"Heliopause may close at startup with the old driver for {SystemInfo.graphicsDeviceName} ({driver}).\n\n"+
                    "Install the newest graphics driver from Intel, then restart your PC.\n\nTry anyway?",
                    "Heliopause",0x134)!=6) Environment.Exit(0);
                return;
            }
            MessageBoxW(IntPtr.Zero,"Heliopause cannot use the graphics card of this PC.\n\n"+
                $"Card: {SystemInfo.graphicsDeviceName}\n\n"+
                "Install the newest driver from NVIDIA, AMD or Intel, restart the PC and try again. "+
                "If this message comes back, the card is too old for the game.","Heliopause",0x10);
            System.Diagnostics.Process.GetCurrentProcess().Kill();
        }
    }
}
