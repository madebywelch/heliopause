using System;
using UnityEngine;

namespace Heliopause
{
    // What a field of a touch plate can say. The order is that of the slices of
    // the texture and travels in five bits, so there is room for 31.
    internal enum Sign
    {
        None, Door, Ramp, Stair, Lamps, Fan, Heat, Water, Flush, Gear, Reactor, Engine, Drive, Wipers, Screens,
        HeadLamps, WorkLamps, HoldLamps, Reading, Tap, HeatWater, HobFore, HobAft, Porch, Bed, Lock, Crane, Light, SlingIn, SlingOut
    }

    // Line icons on a field of 48 millimetres, y up, drawn once as distances to
    // the line so that they stay sharp at any size.
    static class TouchSigns
    {
        const int Side=64;
        const float Line=1.35f, Span=48, Range=8;

        static float[] tile;

        internal static Texture2DArray Draw()
        {
            int count=Enum.GetValues(typeof(Sign)).Length;
            var art=new Texture2DArray(Side,Side,count,TextureFormat.R8,true,true)
                { name="Touch symbols",wrapMode=TextureWrapMode.Clamp,filterMode=FilterMode.Trilinear,anisoLevel=4 };
            var bytes=new byte[Side*Side];
            tile=new float[Side*Side];
            for(int i=0;i<count;i++)
            {
                Array.Fill(tile,99f);
                Trace((Sign)i);
                for(int k=0;k<tile.Length;k++) bytes[k]=(byte)Mathf.RoundToInt(255*Mathf.Clamp01(.5f-(tile[k]-Line)/Range));
                art.SetPixelData(bytes,0,i);
            }
            tile=null;
            art.Apply(true,true);
            return art;
        }

        static void Each(float x0,float y0,float x1,float y1,Func<Vector2,float> far)
        {
            const float step=Span/Side, room=6;
            int Cell(float v) => Mathf.Clamp(Mathf.FloorToInt((v+Span*.5f)/step),0,Side-1);
            int left=Cell(x0-room), right=Cell(x1+room), low=Cell(y0-room), high=Cell(y1+room);
            for(int y=low;y<=high;y++)
                for(int x=left;x<=right;x++)
                {
                    float d=far(new Vector2((x+.5f)*step-Span*.5f,(y+.5f)*step-Span*.5f));
                    if(d<tile[y*Side+x]) tile[y*Side+x]=d;
                }
        }

        static void Stroke(params float[] p)
        {
            for(int i=0;i+3<p.Length;i+=2)
            {
                Vector2 a=new(p[i],p[i+1]), b=new(p[i+2],p[i+3]), run=b-a;
                float scale=1/Mathf.Max(1e-6f,run.sqrMagnitude);
                Each(Mathf.Min(a.x,b.x),Mathf.Min(a.y,b.y),Mathf.Max(a.x,b.x),Mathf.Max(a.y,b.y),
                    q=>(q-a-run*Mathf.Clamp01(Vector2.Dot(q-a,run)*scale)).magnitude);
            }
        }

        // Degrees from the right, counter-clockwise.
        static void Arc(float x,float y,float r,float from=0,float sweep=360)
        {
            Vector2 c=new(x,y);
            Vector2 End(float a) => c+r*new Vector2(Mathf.Cos(a*Mathf.Deg2Rad),Mathf.Sin(a*Mathf.Deg2Rad));
            Vector2 first=End(from), last=End(from+sweep);
            Each(x-r,y-r,x+r,y+r,q=>
            {
                var d=q-c;
                float a=Mathf.Repeat(Mathf.Atan2(d.y,d.x)*Mathf.Rad2Deg-from,360);
                return a<=sweep ? Mathf.Abs(d.magnitude-r) : Mathf.Min((q-first).magnitude,(q-last).magnitude);
            });
        }

        static void Dot(float x,float y,float r)
        {
            Vector2 c=new(x,y);
            Each(x-r,y-r,x+r,y+r,q=>(q-c).magnitude-r+Line);
        }

        static void Box(float x0,float y0,float x1,float y1) => Stroke(x0,y0,x1,y0,x1,y1,x0,y1,x0,y0);

        static void Drop(float x,float y,float r)
        {
            // Two tangents from the tip onto the round belly.
            float tip=y+r*2.15f, a=Mathf.Asin(r/(tip-y))*Mathf.Rad2Deg;
            Arc(x,y,r,180-a,180+2*a);
            float c=Mathf.Cos(a*Mathf.Deg2Rad)*r, s=Mathf.Sin(a*Mathf.Deg2Rad)*r;
            Stroke(x-c,y+s,x,tip,x+c,y+s);
        }

        static void Wave(float x,float low,float high)
        {
            const int n=10;
            var p=new float[2*(n+1)];
            for(int i=0;i<=n;i++) (p[2*i],p[2*i+1])=(x+2.3f*Mathf.Sin(i*2*Mathf.PI/n),Mathf.Lerp(low,high,(float)i/n));
            Stroke(p);
        }

        static void Trace(Sign sign)
        {
            switch(sign)
            {
                case Sign.Door:
                    Box(-9,-15,9,15); Stroke(0,-15,0,15);
                    Stroke(-15,4,-19,0,-15,-4); Stroke(15,4,19,0,15,-4); break;
                case Sign.Ramp:
                    Stroke(-19,9,-6,9,18,-11); Stroke(-19,-11,-9,-11);
                    Stroke(9,15,9,4); Stroke(4.5f,8.5f,9,4,13.5f,8.5f); break;
                case Sign.Stair: Stroke(-18,13,-8,13,-8,4,1,4,1,-5,10,-5,10,-14,18,-14); break;
                case Sign.Lamps:
                    Arc(0,4,11,-52,284); Stroke(-6.7f,-4.8f,-5.2f,-10,5.2f,-10,6.7f,-4.8f); Stroke(-3.6f,-15.5f,3.6f,-15.5f); break;
                case Sign.Light:
                    Stroke(0,17,0,10); Arc(0,-1,11,0,180); Stroke(-11,-1,11,-1);
                    Stroke(0,-7,0,-14); Stroke(-8,-6.5f,-12,-13); Stroke(8,-6.5f,12,-13); break;
                case Sign.Fan:
                    Dot(0,0,2.6f);
                    for(int i=0;i<3;i++)
                    {
                        // A blade is a leaf between two arcs.
                        float a=90+i*120;
                        Vector2 way=new(Mathf.Cos(a*Mathf.Deg2Rad),Mathf.Sin(a*Mathf.Deg2Rad)), side=new(-way.y,way.x);
                        var p=new float[18];
                        for(int k=0;k<=8;k++)
                        {
                            float t=k/8f*Mathf.PI*2;
                            var at=way*(11.5f-6.5f*Mathf.Cos(t))+side*(4.6f*Mathf.Sin(t)+1.8f*(1-Mathf.Cos(t)));
                            (p[2*k],p[2*k+1])=(at.x,at.y);
                        }
                        Stroke(p);
                    }
                    break;
                case Sign.Heat: Wave(-9,-9,14); Wave(0,-9,14); Wave(9,-9,14); Stroke(-14,-15,14,-15); break;
                case Sign.Water:
                    Stroke(-16,14,-7,14); Arc(-7,9,5,0,90); Stroke(-9,7,5,7);
                    Stroke(-7,1,-9,-5); Stroke(-2,1,-2,-5); Stroke(3,1,5,-5); Stroke(-10,-9,-12,-15); Stroke(-2,-9,-2,-15); Stroke(6,-9,8,-15);
                    Drop(14,-6,3.6f); break;
                case Sign.Flush:
                    Stroke(-15,16,-15,2); Stroke(-15,3,14,3); Arc(0,3,14,180,180); Stroke(-6,-9.5f,-6,-16,6,-16,6,-9.5f);
                    Stroke(5,18,5,8); Stroke(1,12,5,8,9,12); break;
                case Sign.Tap:
                    Stroke(-13,-15,-13,5); Arc(-3,5,10,0,180); Stroke(7,5,7,1); Stroke(-18,-15,-7,-15); Drop(7,-10.5f,3.4f); break;
                case Sign.HeatWater: Drop(-7,-5,8); Wave(9,-10,12); Wave(16,-10,12); break;
                case Sign.Gear:
                    Stroke(-15,15,15,15); Stroke(-9,15,0,-2,9,15); Stroke(0,-2,0,-12); Stroke(-10,-14,10,-14); break;
                case Sign.Reactor:
                    Dot(0,0,3.4f); Arc(0,0,16);
                    for(int i=0;i<3;i++) Arc(0,0,9,60+i*120,62); break;
                case Sign.Engine:
                    Stroke(-7,16,7,16,7,8,13,-4,-13,-4,-7,8,-7,16); Stroke(-7,8,7,8);
                    Stroke(-7,-9,-7,-14); Stroke(0,-9,0,-17); Stroke(7,-9,7,-14); break;
                case Sign.Drive: Stroke(4,18,-8,-1,1,-1,-4,-18,9,3,0,3,4,18); break;
                case Sign.Wipers:
                    Arc(0,-12,26,38,104); Arc(0,-12,8,38,104);
                    Stroke(20.5f,4,6.3f,-7.1f); Stroke(-20.5f,4,-6.3f,-7.1f); Stroke(0,-14,9,11); break;
                case Sign.Screens: Box(-17,-6,17,14); Stroke(0,-6,0,-14); Stroke(-8,-14,8,-14); Stroke(-11,1,-5,1,-2,7,3,-1,6,4,11,4); break;
                case Sign.HeadLamps:
                    Arc(-3,0,12,90,180); Stroke(-3,12,-1,12); Stroke(-3,-12,-1,-12); Arc(-19,0,21.6f,-33.7f,67.4f);
                    Stroke(8,9,19,9); Stroke(9.5f,0,20,0); Stroke(8,-9,19,-9); break;
                case Sign.WorkLamps:
                    Stroke(-18,8,-10,16,3,3,-5,-5,-18,8); Stroke(2,-3,8,-9); Stroke(-4,-10,-1,-17); Stroke(8,3,16,0); break;
                case Sign.HoldLamps:
                    Stroke(-18,16,18,16); Stroke(-5,16,-5,12,5,12,5,16); Box(-11,-16,11,1); Stroke(-11,-7.5f,11,-7.5f);
                    Stroke(-9,10,-14,5); Stroke(9,10,14,5); break;
                case Sign.Reading:
                    Stroke(-13,-15,4,-15); Stroke(-5,-15,-12,1,2,12); Stroke(-1,15.5f,8,8.5f,13,2,-1.5f,5,-1,15.5f);
                    Stroke(8,-2,9,-7); Stroke(14,-3,18,-6); break;
                // Seen from the aisle, aft is on the left.
                case Sign.HobAft: Arc(-9,0,9); Arc(-9,0,4.2f); Arc(11,0,6); break;
                case Sign.HobFore: Arc(9,0,9); Arc(9,0,4.2f); Arc(-11,0,6); break;
                case Sign.Porch:
                    Stroke(-15,-16,-15,3); Arc(0,3,15,0,180); Stroke(15,3,15,-16); Stroke(-19,-16,19,-16);
                    Dot(0,6,2.8f); Stroke(0,0,0,-6); Stroke(-5,1,-8,-4); Stroke(5,1,8,-4); break;
                case Sign.Bed: Stroke(-18,12,-18,-13); Stroke(-18,-7,18,-7,18,-13); Stroke(18,-7,18,1,-6,1,-6,-7); Arc(-12,0,3); break;
                case Sign.Lock: Box(-11,-15,11,3); Arc(0,6,7,0,180); Stroke(-7,6,-7,3); Stroke(7,6,7,3); Stroke(0,-4,0,-8); break;
                case Sign.Crane: Stroke(-18,16,18,16); Stroke(3,16,3,3); Arc(3,-3,6,-160,250); Stroke(-9,16,-9,11); break;
                case Sign.SlingIn: Stroke(-18,15,18,15); Stroke(-15,15,-10,-3,10,-3,15,15); Box(-6,-3,6,7); Stroke(0,-18,0,-8); Stroke(-5,-12.5f,0,-7.5f,5,-12.5f); break;
                case Sign.SlingOut: Stroke(-18,15,18,15); Stroke(-15,15,-10,-3,10,-3,15,15); Box(-6,-3,6,7); Stroke(0,-18,0,-8); Stroke(-5,-13,0,-18,5,-13); break;
            }
        }
    }
}
