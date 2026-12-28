using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using Unity.Mathematics;
using UnityEngine;

namespace Heliopause
{
    // Works out what no message ever carries, the land, the ore, the herds and dug ground, and writes every number
    // with its bits. The same file from a Mac and from Windows shows whether two players stand on the same planet.
    // Tools/Windows/build.sh puts it into a player only when WINDOWS_PROBE=1. compare.py reads two files.
    static class GroundProbe
    {
        static StreamWriter file;
        static readonly double[] times={0,1234.5,98765.25,4321000.75,81234567.5};

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.BeforeSceneLoad)]
        static void Start()
        {
            if(Application.isEditor || Environment.GetEnvironmentVariable("HELIOPAUSE_PROBE") is not { Length:>0 }) return;
            Run();
            System.Diagnostics.Process.GetCurrentProcess().Kill();
        }

        public static void Run()
        {
            file=new StreamWriter(Environment.GetEnvironmentVariable("HELIOPAUSE_PROBE"),false);
            Part("machine",()=>file.WriteLine($"# {Application.platform} {RuntimeInformationText()} build {Instruments.BuildNumber}"));
            Part("maths",Maths);
            Part("protocol",()=>file.WriteLine("protocol "+CrewSession.Protocol));
            Part("survey",()=>{ foreach(float h in CrewGround.Survey()) Put("survey",h); });
            Part("land",Land);
            Part("ore",Ores);
            Part("herds",Herds);
            Part("dug",Dug);
            file.WriteLine("# done");
            file.Dispose();
            Debug.Log("PASS ground probe written");
        }

        static string RuntimeInformationText() => System.Runtime.InteropServices.RuntimeInformation.ProcessArchitecture.ToString();

        static void Part(string name,Action work)
        {
            try { work(); }
            catch(Exception error) { file.WriteLine($"# {name} failed {error.GetType().Name} {error.Message} {error.StackTrace?.Replace('\n',' ')}"); }
            file.Flush();
        }

        static void Put(string what,float v) => file.WriteLine(FormattableString.Invariant($"{what} f {BitConverter.SingleToInt32Bits(v):x8} {v:R}"));
        static void Put(string what,double v) => file.WriteLine(FormattableString.Invariant($"{what} d {BitConverter.DoubleToInt64Bits(v):x16} {v:R}"));
        static void Put(string what,uint v) => file.WriteLine($"{what} i {v:x8} {v}");

        static uint state;
        static double Draw()
        {
            state=unchecked(state*1664525u+1013904223u);
            return (state>>4)*(1.0/(1<<28));
        }

        static void Maths()
        {
            state=1;
            for(int i=0;i<4000;i++)
            {
                double x=(Draw()-.5)*8, y=(Draw()-.5)*8;
                float a=(float)x, b=(float)y;
                Put("Math.Sin",Math.Sin(x)); Put("Math.Cos",Math.Cos(x)); Put("Math.Asin",Math.Asin(x/4)); Put("Math.Atan2",Math.Atan2(x,y));
                Put("Math.Exp",Math.Exp(x)); Put("Math.Log",Math.Log(Math.Abs(x)+1e-3));
                Put("Mathf.Sin",Mathf.Sin(a)); Put("Mathf.Exp",Mathf.Exp(a)); Put("Mathf.Pow",Mathf.Pow(Mathf.Abs(a),b)); Put("Mathf.Atan2",Mathf.Atan2(a,b));
                Put("float a*b+a",a*b+a); Put("float (a+b)*b-a/b",(a+b)*b-a/b);
                Put("noise",OceanWorld.Noise(new Vector3(a,b,a+b)*9000));
            }
        }

        static void Land()
        {
            for(int world=0;world<OceanWorld.WorldCount;world++)
            {
                state=77;
                double half=Math.PI*OceanWorld.RadiusOf(world);
                for(int i=0;i<30000;i++)
                {
                    double east=i<15000?(Draw()-.5)*20000:(Draw()-.5)*half*.9, north=i<15000?(Draw()-.5)*20000:(Draw()-.5)*half*1.9;
                    float h=OceanWorld.IntactHeight(world,east,north,0);
                    Put($"height{world}{(i<15000?" near":" far")}",h);
                    if(i%10!=0) continue;
                    var ground=OceanWorld.Substrate(world,east,north,h,Vector3.up);
                    Put($"substrate{world}",ground.x+ground.y*3+ground.z*5+ground.w*7);
                }
            }
        }

        static void Ores()
        {
            var lodes=new List<Lode>();
            for(int world=0;world<OceanWorld.WorldCount;world++)
            {
                state=5;
                for(int i=0;i<60;i++)
                {
                    lodes.Clear();
                    double x=(Draw()-.5)*(i<30?30000:2e6), z=(Draw()-.5)*(i<30?30000:3e6);
                    Strata.Near(world,x,z,600,lodes);
                    Put($"lodes{world} count",(uint)lodes.Count);
                    foreach(var lode in lodes)
                    {
                        Put($"lode{world} ore",(uint)((int)lode.ore*8+(int)lode.form)); Put($"lode{world} x",lode.x); Put($"lode{world} z",lode.z);
                        Put($"lode{world} size",lode.y+lode.half+lode.reach+lode.down); Put($"lode{world} seed",lode.seed);
                    }
                    for(int k=0;k<8;k++)
                    {
                        double e=x+(Draw()-.5)*900, n=z+(Draw()-.5)*900;
                        float h=OceanWorld.IntactHeight(world,e,n,0);
                        Put($"matter{world}",(uint)Strata.Identify(world,e,n,h-3,out float grade));
                        Put($"grade{world}",grade);
                    }
                }
            }
        }

        static void Herds()
        {
            int was=OceanWorld.World;
            for(int world=0;world<OceanWorld.WorldCount;world++)
            {
                if(!OceanWorld.HasLife(world)) continue;
                OceanWorld.World=world;
                state=9;
                for(int i=0;i<14;i++)
                {
                    uint deme=LifeAtlas.DemeAt((Draw()-.5)*24000,(Draw()-.5)*24000);
                    LifeAtlas.Survey(deme);
                    var herds=LifeAtlas.Herds(deme);
                    Put($"herds{world} count",(uint)herds.Count);
                    foreach(var herd in herds)
                    {
                        Put($"herd{world} key",herd.key); Put($"herd{world} kind",(uint)(herd.species*100+herd.seats)); Put($"herd{world} length",herd.length);
                        foreach(double t in times)
                        {
                            LifeScript.Stand(herd,0,t,out double east,out double north,out float heading,out var act);
                            Put($"herd{world} east",east); Put($"herd{world} north",north); Put($"herd{world} heading",heading); Put($"herd{world} act",(uint)act);
                        }
                    }
                }
            }
            OceanWorld.World=was;
        }

        static void Dug()
        {
            int was=OceanWorld.World;
            for(int world=0;world<OceanWorld.WorldCount;world++)
            {
                OceanWorld.World=world;
                GroundLedger.Reset();
                state=31;
                double x=0, z=0;
                while(OceanWorld.IntactHeight(world,x,z,0)<4) x+=64;
                for(int i=0;i<70;i++)
                {
                    double e=x+(Draw()-.5)*14, n=z+(Draw()-.5)*14;
                    float land=GroundLedger.Land(world,e,n), top=GroundLedger.Top(world,e,n,land);
                    var run=new float3((float)(Draw()-.5)*4,(float)(Draw()-.7)*2,(float)(Draw()-.5)*4);
                    var change=i%5==4 ? new GroundChange(GroundKind.Fill,e,top,n,run,1.2f,0,false,Matter.Soil) : new GroundChange(GroundKind.Dig,e,top-.3f,n,run,(float)(.5+Draw()));
                    if(change.Valid) GroundLedger.Apply(world,change,true);
                }
                var settled=GroundLedger.For(world);
                for(int i=0;i<4000 && settled!=null && settled.crowded.Count>0;i++) { GroundLedger.Tend(); System.Threading.Thread.Sleep(1); }
                Put($"dug{world} strokes",(uint)(settled?.ops.Count??0));
                Put($"dug{world} waiting",(uint)(settled?.crowded.Count??0));
                if(settled!=null)
                {
                    var blocks=new List<(int x,int y,int z)>();
                    foreach(var key in settled.blocks.Keys) blocks.Add((key.x,key.y,key.z));
                    blocks.Sort();
                    foreach(var key in blocks)
                    {
                        var block=settled.blocks[new(key.x,key.y,key.z)];
                        file.WriteLine($"dug{world} s block {key.x} {key.y} {key.z}: {string.Join(" ",block.kept)} / {string.Join(" ",block.fresh)}");
                    }
                }
                for(int j=-20;j<=20;j++)
                for(int i=-20;i<=20;i++)
                {
                    double e=x+i*.5, n=z+j*.5;
                    float top=OceanWorld.Height(e,n);
                    Put($"dug{world} top",top);
                    if((i&1)==0 && (j&1)==0) for(int k=1;k<5;k++) Put($"dug{world} gap",GroundLedger.Gap(e,top-k,n) ?? -99f);
                }
                GroundLedger.Reset();
            }
            OceanWorld.World=was;
        }
    }
}
