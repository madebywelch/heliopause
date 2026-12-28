using System;
using System.Collections;
using System.Collections.Generic;
using System.Linq;
using UnityEditor;
using UnityEngine;
using UnityEngine.InputSystem;
using UnityEngine.Rendering;
using UnityEngine.Rendering.Universal;
using Debug=UnityEngine.Debug;

namespace Heliopause
{
    // Water from the air. Open sea, lakes and flats have to look wet from every
    // height, near the ship and far from it. Anything drawn in the picture that
    // lies below the waterline with nothing over it is a dry looking bed. The
    // water itself leaves its own surface in the depth, or the sky's sea none.
    public static partial class LookViews
    {
        static readonly float[] SeabedHeights={2000,1000,620,480,360,260,180,120,60};

        // A place with this much shallow water and dry land within 350 m.
        static bool SeabedScout(Leg leg,bool dusk)
        {
            uint seed=2166136261;
            foreach(char c in OceanWorld.Name(leg.world)+leg.cover+dusk) seed=(seed^c)*16777619;
            var random=new System.Random((int)(seed&0x7fffffff));
            for(int i=0;i<900000;i++)
            {
                double side=random.Next(2)*2-1;
                var at=new Lookout { Latitude=side*(.2+.5*random.NextDouble()), Angle=(random.NextDouble()-.5)*2*Math.PI,
                    Epoch=random.NextDouble()*SolarSystem.Period };
                double east=at.Latitude*OceanWorld.Radius, north=at.Angle*OceanWorld.Radius;
                float here=OceanWorld.Height(east,north);
                if(here>-1 || here<-12) continue;
                var star=SolarSystem.Surface(leg.world,at.Latitude,at.Angle,0,at.Epoch);
                if(star.Visibility<.99f || (dusk ? star.Direction.y is <.06f or >.14f : star.Direction.y is <.45f or >.8f)) continue;
                at.Bearing=Mathf.Atan2(star.Direction.x,star.Direction.z)-1.4f;
                int shoal=0, land=0, rim=0;
                for(int a=0;a<24;a++) for(int r=50;r<=350;r+=50)
                {
                    float h=OceanWorld.Height(east+r*Math.Sin(a*Math.PI/12),north+r*Math.Cos(a*Math.PI/12));
                    if(h<-1 && h>-12) shoal++;
                    if(h>.5f) land++;
                    if(r==350 && h>.5f) rim++;
                }
                if(!(leg.cover switch
                {
                    "lake" => rim==24 && shoal>40,
                    "bay" => shoal>60 && land>40 && rim<20,
                    // Where the finer grid of the sand sea reaches out under the water.
                    "dunes" => shoal>40 && Sandy(east,north),
                    _ => shoal>125
                })) continue;
                leg.at=at;
                return true;
            }
            return false;
        }

        // The grid is drawn only where all of it lies in the sand sea.
        static bool Sandy(double east,double north)
        {
            var share=typeof(OceanWorld).GetMethod("DuneShare",Static,null,new[]{typeof(double),typeof(double)},null);
            for(int i=-1;i<2;i++) for(int j=-1;j<2;j++)
                if((float)share.Invoke(null,new object[]{east+110*i,north+110*j})<1) return false;
            return true;
        }

        // Share of the picture, in thousandths, that is ground below the water. A few
        // of them are pixels far off that hold both sides of a shore.
        static float Seabed(float[] depth,int w,int h,out string worst)
        {
            var eyes=game.eyes;
            var project=eyes.projectionMatrix;
            var from=Matrix4x4.Rotate(shown.attitude)*shown.toCamera.inverse;
            var eye=from.MultiplyPoint3x4(Vector3.zero);
            float near=eyes.nearClipPlane, far=eyes.farClipPlane, deepest=0;
            int bare=0, all=0;
            worst="";
            for(int y=2;y<h;y+=4) for(int x=2;x<w;x+=4)
            {
                all++;
                float z=depth[y*w+x];
                if(z<=1e-7f) continue;
                float reach=near*far/(near+z*(far-near));
                var p=from.MultiplyPoint3x4(new Vector3((2*(x+.5f)/w-1)/project.m00,(2*(y+.5f)/h-1)/project.m11,-1)*reach);
                float level=shown.height+p.y+(p.x*p.x+p.z*p.z)/3400000, away=Vector3.Distance(p,eye);
                if(level>-OpenOcean.Draft-1) continue;
                // A trough lies as low, but not on the bed. Land that waits below
                // the finer ground at the seam of the two is no bed either.
                double east=shown.east+p.x, north=shown.north+p.z;
                float bed=OceanWorld.Height(east,north);
                if(bed>-OpenOcean.Draft-1 || level>bed+.3f+away*.002f) continue;
                bare++;
                if(level>=deepest) continue;
                deepest=level;
                worst=FormattableString.Invariant($" deepest={level:F1} at {away:F0} m, pixel {x},{h-y}");
            }
            return 1000f*bare/all;
        }

        static IEnumerator Seabeds()
        {
            // seabed:vesper+rime+ochre:open+lake+bay+dunes:day+dusk  Any part may be left out.
            var parts=Only.Split(':');
            string[] Part(int i,params string[] all) => parts.Length>i && parts[i]!="" ? parts[i].Split('+') : all;
            var worlds=Part(1,"vesper","rime","ochre");
            deadline+=3000;
            Time.captureDeltaTime=1f/60;
            game.enabled=false;
            if(game.Exterior) yield return Tap(Key.V);
            game.StopTurn(Quaternion.identity);
            var pass=new SceneDepth();
            void Begin(ScriptableRenderContext context,Camera camera)
            {
                if(camera!=game.eyes) return;
                shown=Pose.Now();
                if(pass.wanted) camera.GetUniversalAdditionalCameraData().scriptableRenderer.EnqueuePass(pass);
            }
            RenderPipelineManager.beginCameraRendering+=Begin;
            for(int world=0;world<OceanWorld.WorldCount;world++)
            {
                string name=OceanWorld.Name(world).ToLowerInvariant();
                if(!worlds.Contains(name)) continue;
                OceanWorld.World=world;
                // Only Ochre has a sand sea.
                foreach(string water in name=="ochre" ? Part(2,"dunes") : Part(2,"open","lake","bay"))
                foreach(string hour in Part(3,"day","dusk"))
                {
                    var leg=new Leg { world=world, cover=water };
                    if(!SeabedScout(leg,hour=="dusk")) { Debug.Log($"LOOK SEABED {name} has no {water} by {hour}"); continue; }
                    BinarySystem.Reset(leg.at.Epoch);
                    var ahead=new Vector3(Mathf.Sin(leg.at.Bearing),0,Mathf.Cos(leg.at.Bearing));
                    foreach(float height in SeabedHeights)
                    foreach(float down in new[]{.35f,1.1f})
                    {
                        game.eyes.transform.SetPositionAndRotation(new Vector3(20,0,20),
                            Quaternion.LookRotation(ahead*Mathf.Cos(down)+Vector3.down*Mathf.Sin(down)));
                        game.eyes.fieldOfView=60;
                        // Long enough for the whole ring of tiles to be laid and surveyed.
                        for(int i=0;i<(down<1 ? 150 : 12);i++)
                        {
                            game.Local.ManualEntry(leg.at.Latitude,leg.at.Angle,height,Vector3.zero);
                            // The panel keeps the weather of the place it was asked at.
                            if(i==0) game.weather.DebugPanel.Set(game,WeatherPreset.Clear);
                            game.weather.Simulate(game,1f/60);
                            if(i%20==0) HideShip(true);
                            yield return Frames(1);
                        }
                        while(ShaderUtil.anythingCompiling) yield return Frames(1);
                        pass.wanted=true;
                        pass.depth=null;
                        yield return Frames(1);
                        pass.wanted=false;
                        AsyncGPUReadback.WaitAllRequests();
                        var picture=Grab(out int w,out int h);
                        if(pass.depth==null) throw new InvalidOperationException("No depth arrived");
                        string label=FormattableString.Invariant($"seabed-{name}-{water}-{hour}-{height:0000}-{(down<1 ? "ahead" : "below")}");
                        float share=Seabed(pass.depth,w,h,out string worst);
                        Png(label,picture,w,h);
                        Debug.Log(FormattableString.Invariant($"LOOK SEABED {label} bare={share:F2}{worst}"));
                        Expect(share<10,FormattableString.Invariant($"{label} shows {share:F1} thousandths of dry bed under water"));
                    }
                }
            }
            RenderPipelineManager.beginCameraRendering-=Begin;
        }
    }
}
