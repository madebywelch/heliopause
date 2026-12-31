#if UNITY_STANDALONE_OSX && !UNITY_EDITOR
using System;
using System.Runtime.InteropServices;
using UnityEngine;

namespace Heliopause
{
    public sealed partial class TitleView
    {
        IntPtr lightLayer;
        bool lightUnavailable;
        Vector3 lightPlacement;

        // Start on the first visible list repaint. Core Animation keeps turning
        // the dot while Unity is busy and cannot submit another Metal frame.
        partial void Orbit(float x,float y,float w,float h)
        {
            if(lightUnavailable || Application.isBatchMode) return;
            try
            {
                if(lightLayer==IntPtr.Zero) lightLayer=MacLight.Create();
                if(lightLayer!=IntPtr.Zero) MacLight.Place(lightLayer,x,y,w,h,ref lightPlacement);
                else lightUnavailable=true;
            }
            catch(ExternalException) { StopOrbit(); lightUnavailable=true; }
            catch(TypeLoadException) { StopOrbit(); lightUnavailable=true; }
        }

        partial void StopOrbit()
        {
            if(lightLayer!=IntPtr.Zero) MacLight.Remove(lightLayer);
            lightPlacement=default;
            lightLayer=IntPtr.Zero;
            lightUnavailable=false;
        }

        static class MacLight
        {
            const string ObjC="/usr/lib/libobjc.A.dylib", Send="objc_msgSend";
            [StructLayout(LayoutKind.Sequential)]
            struct Point { public double x,y; }
            [StructLayout(LayoutKind.Sequential)]
            struct Box { public double x,y,width,height; }

            [DllImport(ObjC)] static extern IntPtr objc_getClass(string name);
            [DllImport(ObjC)] static extern IntPtr sel_registerName(string name);
            [DllImport(ObjC,EntryPoint=Send)] static extern IntPtr Get(IntPtr obj,IntPtr sel);
            [DllImport(ObjC,EntryPoint=Send)] static extern byte Flag(IntPtr obj,IntPtr sel);
            [DllImport(ObjC,EntryPoint=Send)] static extern byte IsKind(IntPtr obj,IntPtr sel,IntPtr type);
            [DllImport(ObjC,EntryPoint=Send)] static extern IntPtr String(IntPtr obj,IntPtr sel,string value);
            [DllImport(ObjC,EntryPoint=Send)] static extern IntPtr Number(IntPtr obj,IntPtr sel,double value);
            [DllImport(ObjC,EntryPoint=Send)] static extern IntPtr Colour(IntPtr obj,IntPtr sel,double r,double g,double b,double a);
            [DllImport(ObjC,EntryPoint=Send)] static extern IntPtr With(IntPtr obj,IntPtr sel,IntPtr arg);
            [DllImport(ObjC,EntryPoint=Send)] static extern void Animate(IntPtr obj,IntPtr sel,IntPtr animation,IntPtr key);
            [DllImport(ObjC,EntryPoint=Send)] static extern void Set(IntPtr obj,IntPtr sel,double value);
            [DllImport(ObjC,EntryPoint=Send)] static extern void Repeat(IntPtr obj,IntPtr sel,float count);
            [DllImport(ObjC,EntryPoint=Send)] static extern void Move(IntPtr obj,IntPtr sel,Point point);
            [DllImport(ObjC,EntryPoint=Send)] static extern void Size(IntPtr obj,IntPtr sel,Box bounds);
            [DllImport(ObjC,EntryPoint=Send)] static extern Box Bounds(IntPtr obj,IntPtr sel);

            static IntPtr Call(IntPtr obj,string name) => Get(obj,sel_registerName(name));
            static IntPtr Value(double n) => Number(objc_getClass("NSNumber"),sel_registerName("numberWithDouble:"),n);

            // A windowed Unity player can have a visible Metal view without
            // an AppKit mainWindow. Only use an unambiguous game surface.
            static IntPtr Surface()
            {
                var app=Call(objc_getClass("NSApplication"),"sharedApplication");
                var windows=Call(app,"windows");
                long count=Call(windows,"count").ToInt64();
                var metal=objc_getClass("CAMetalLayer");
                var host=IntPtr.Zero;
                for(int i=0;i<count;i++)
                {
                    var window=With(windows,sel_registerName("objectAtIndex:"),new IntPtr(i));
                    if(Flag(window,sel_registerName("isVisible"))==0) continue;
                    var layer=Call(Call(window,"contentView"),"layer");
                    if(layer==IntPtr.Zero || IsKind(layer,sel_registerName("isKindOfClass:"),metal)==0) continue;
                    if(host!=IntPtr.Zero) return IntPtr.Zero;
                    host=layer;
                }
                return host;
            }

            internal static IntPtr Create()
            {
                // The CGRect return ABI below is for Apple silicon.
                if(RuntimeInformation.ProcessArchitecture!=Architecture.Arm64 ||
                    Flag(objc_getClass("NSThread"),sel_registerName("isMainThread"))==0) return IntPtr.Zero;
                var host=Surface();
                if(host==IntPtr.Zero) return IntPtr.Zero;

                var path=String(objc_getClass("NSString"),sel_registerName("stringWithUTF8String:"),"transform.rotation.z");
                var spin=With(objc_getClass("CABasicAnimation"),sel_registerName("animationWithKeyPath:"),path);
                var dot=Call(objc_getClass("CALayer"),"layer");
                Color c=Instruments.water.gamma;
                var colour=Colour(objc_getClass("NSColor"),sel_registerName("colorWithSRGBRed:green:blue:alpha:"),c.r,c.g,c.b,1);
                if(dot==IntPtr.Zero || spin==IntPtr.Zero || colour==IntPtr.Zero) return IntPtr.Zero;
                With(dot,sel_registerName("setBackgroundColor:"),Call(colour,"CGColor"));
                // Put the pivot outside the dot so a single layer traces a circle.
                Move(dot,sel_registerName("setAnchorPoint:"),new Point{x=-.8,y=.5});
                Set(dot,sel_registerName("setZPosition:"),1);
                With(spin,sel_registerName("setFromValue:"),Value(0));
                With(spin,sel_registerName("setToValue:"),Value(2*Math.PI));
                Set(spin,sel_registerName("setDuration:"),1);
                Repeat(spin,sel_registerName("setRepeatCount:"),float.MaxValue);
                Animate(dot,sel_registerName("addAnimation:forKey:"),spin,path);
                With(host,sel_registerName("addSublayer:"),dot);
                return Call(dot,"retain");
            }

            internal static void Place(IntPtr dot,float x,float y,float w,float h,ref Vector3 last)
            {
                var host=Call(dot,"superlayer");
                if(host==IntPtr.Zero) return;
                var b=Bounds(host,sel_registerName("bounds"));
                double d=6*b.height/h;
                double v=Flag(host,sel_registerName("isGeometryFlipped"))!=0 ? y/h : 1-y/h;
                var position=new Point{x=b.x+x*b.width/w,y=b.y+v*b.height};
                var placement=new Vector3((float)position.x,(float)position.y,(float)d);
                if(placement==last) return;
                last=placement;
                var transaction=objc_getClass("CATransaction");
                Call(transaction,"begin");
                With(transaction,sel_registerName("setDisableActions:"),new IntPtr(1));
                Size(dot,sel_registerName("setBounds:"),new Box{width=d,height=d});
                Set(dot,sel_registerName("setCornerRadius:"),d/2);
                Move(dot,sel_registerName("setPosition:"),position);
                Call(transaction,"commit");
                Call(transaction,"flush");
            }

            internal static void Remove(IntPtr dot)
            {
                Call(dot,"removeFromSuperlayer");
                Call(dot,"release");
                Call(objc_getClass("CATransaction"),"flush");
            }
        }
    }
}
#endif
