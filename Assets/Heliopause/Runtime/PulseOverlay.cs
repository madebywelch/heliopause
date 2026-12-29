using System.Collections.Generic;
using UnityEngine;

namespace Heliopause
{
    public sealed partial class Instruments
    {
        readonly List<Vector3> veinPoints=new(PulseShape.Capacity);
        readonly Vector2[] veinPixels=new Vector2[PulseShape.Capacity+2];
        readonly Vector2[] contour=new Vector2[PulseShape.Capacity*2];
        readonly List<(Vector2 point,Color tint)> scanFill=new(512);

        void ScanMarks(float w,float h,float scale,bool helm)
        {
            var sweep=game.avionics.Minerals;
            if(!game.avionics.OreMode || !sweep.Active || Event.current.type!=EventType.Repaint || TitleView.Covers ||
                game.AtTitle || game.Lost || game.Crew?.Visiting==true || sweep.Origin.World!=OceanWorld.World) return;
            float bottom=helm?(game.Exterior?h-97:h*.58f):h-143;
            lens=game.eyes.projectionMatrix*game.eyes.worldToCameraMatrix;
            deck=Quaternion.Inverse(game.Rotation);
            lines.Clear();
            scanFill.Clear();
            if(sweep.Running) Wave(sweep,w,h,bottom);
            int marked=0;
            for(int i=-1;i<sweep.Count;i++)
            {
                if(sweep.Count==0 || i==sweep.Target) continue;
                var hit=sweep[i<0?sweep.Target:i];
                float elapsed=sweep.Age-hit.Arrives;
                var position=deck*SurfaceOffset(game,hit.Site.East,hit.Site.North,hit.Ground+1.5f);
                float distance=Vector3.Distance(position,game.eyes.transform.position);
                if(distance<.5f || distance>2*sweep.Reach) continue;
                float fade=Mathf.SmoothStep(1,0,Mathf.InverseLerp(6,OreSweep.GlowSeconds,elapsed));
                if(fade>0 && distance<950) TraceDeposit(hit,w,h,bottom,fade*Mathf.Clamp01((950-distance)/250));
                if(marked<6 && elapsed>=OreSweep.GlowSeconds-.5f &&
                    DepositTag(hit,position,w,h,scale,bottom,distance,i<0)) marked++;
            }
            // Navigation captions stay on the HUD. The sweep and the deposit
            // itself must be seen through this frame's actual windows.
            bool cabin=helm && !game.Exterior;
            var pen=cabin?pulseMask?.Pen(w,h):null;
            if(cabin && !pen) { lines.Clear(); return; }
            if(scanFill.Count>0)
            {
                if(!pen) Ink();
                else if(!pen.SetPass(0)) return;
                GL.PushMatrix();
                GL.LoadPixelMatrix(0,w,h,0);
                GL.Begin(GL.TRIANGLES);
                foreach(var (point,tint) in scanFill) { GL.Color(tint); GL.Vertex(point); }
                GL.End();
                GL.PopMatrix();
            }
            Plot(w,h,pen);
            lines.Clear();
        }

        // Clip at the instrument brow in the same pixels as the map tags.
        static bool AboveBrow(ref Vector2 a,ref Vector2 b,float bottom)
        {
            if(a.y>bottom && b.y>bottom) return false;
            if(a.y>bottom) a=Vector2.Lerp(a,b,(bottom-a.y)/(b.y-a.y));
            if(b.y>bottom) b=Vector2.Lerp(b,a,(bottom-b.y)/(a.y-b.y));
            return true;
        }

        void GlowEdge(Vector2 a,Vector2 b,Color tint,float alpha,float width)
        {
            tint.a=alpha*.08f;
            lines.Add((a,b,tint,width*6));
            tint.a=alpha*.21f;
            lines.Add((a,b,tint,width*2.6f));
            tint.a=alpha;
            lines.Add((a,b,tint,width));
        }

        void Wave(OreSweep sweep,float w,float h,float bottom)
        {
            var origin=sweep.Origin;
            var ink=CabinLight.Sounding.gamma;
            float radius=sweep.Across*sweep.Reach;
            if(radius<.01f)
            {
                float t=sweep.Age/sweep.Descent;
                Vector4 At(float f) => Project(deck*SurfaceOffset(game,origin.East,origin.North,
                    Mathf.Lerp((float)origin.Level,sweep.Ground,f)));
                if(Cut(At(Mathf.Max(0,t-.32f)),At(t),w,h,out var a,out var b) && AboveBrow(ref a,ref b,bottom))
                    GlowEdge(a,b,ink,.85f,2);
                return;
            }

            // Use loaded terrain close to the pilot and the cached survey
            // farther out, without paging in more tiles.
            const int arcs=160;
            float alpha=.85f*(1-Mathf.InverseLerp(.72f,1,sweep.Across));
            Vector4 previous=default;
            for(int i=0;i<=arcs;i++)
            {
                float turn=(float)i/arcs;
                double east=origin.East+radius*Mathf.Sin(turn*2*Mathf.PI);
                double north=origin.North+radius*Mathf.Cos(turn*2*Mathf.PI);
                float ground=sweep.Land.Height(turn,radius);
                if(radius<320 && OceanWorld.TryFloor(east,north,out float local))
                    ground=Mathf.Lerp(local,ground,Mathf.InverseLerp(200,320,radius));
                var current=Project(deck*SurfaceOffset(game,east,north,ground+.25f));
                if(i!=0 && Cut(previous,current,w,h,out var a,out var b) && AboveBrow(ref a,ref b,bottom))
                    GlowEdge(a,b,ink,alpha,1.8f);
                previous=current;
            }
        }

        void TraceDeposit(OreSweep.Echo hit,float w,float h,float bottom,float fade)
        {
            var body=hit.Solid;
            Vector3 centre;
            if(hit.Liquid)
            {
                centre=SurfaceOffset(game,hit.Site.East,hit.Site.North,hit.Ground-hit.Pool.Depth);
                veinPoints.Clear();
                const int sides=24;
                for(int i=0;i<sides;i++)
                {
                    float angle=i*(2*Mathf.PI/sides);
                    veinPoints.Add(new Vector3(Mathf.Sin(angle),0,Mathf.Cos(angle))*hit.Pool.Radius);
                }
            }
            else
            {
                centre=SurfaceOffset(game,body.x,body.z,body.y);
                PulseShape.Sample(body,veinPoints);
            }

            // Skip a rim crossing the eye plane. Projecting through it would
            // turn a close return into a shape covering the entire display.
            int count=0;
            foreach(var offset in veinPoints)
            {
                var point=offset;
                if(!hit.Liquid)
                {
                    float ceiling=hit.Ground-body.y;
                    if(centre.sqrMagnitude<160*160 && OceanWorld.TryFloor(body.x+point.x,body.z+point.z,out float y))
                        ceiling=y-body.y;
                    point.y=Mathf.Min(point.y,ceiling);
                }
                Vector4 clip=Project(deck*(centre+point));
                if(clip.w<.1f) return;
                veinPixels[count++]=new Vector2((1+clip.x/clip.w)*w*.5f,(1-clip.y/clip.w)*h*.5f);
            }
            int n=PulseHull.Outline(veinPixels,count,contour);
            if(n<3) return;
            Color ink=hit.Tint.gamma;
            var sum=Vector2.zero;
            int inside=0;
            for(int i=0;i<n;i++)
            {
                var a=contour[i];
                var b=contour[(i+1)%n];
                bool entering=a.y>bottom && b.y<=bottom;
                if(!AboveBrow(ref a,ref b,bottom)) continue;
                if(entering) veinPixels[inside++]=a;
                veinPixels[inside++]=b;
                GlowEdge(a,b,ink,.86f*fade,1.6f);
            }
            if(inside<3) return;
            for(int i=0;i<inside;i++) sum+=veinPixels[i];
            var middle=sum/inside;
            Color rim=ink;
            ink.a=.055f*fade;
            rim.a=.21f*fade;
            for(int i=0;i<inside;i++)
            {
                scanFill.Add((middle,ink));
                scanFill.Add((veinPixels[i],rim));
                scanFill.Add((veinPixels[(i+1)%inside],rim));
            }
        }

        bool DepositTag(OreSweep.Echo hit,Vector3 position,float w,float h,float scale,float bottom,float distance,bool target)
        {
            var tint=hit.Tint;
            var kind=hit.Liquid?PlaceKind.Water:PlaceKind.Ore;
            if(target && game.Map.Guidance(OceanWorld.World) is not Landmark)
            {
                var mark=DrawPin(w,h,scale,position,hit.Name,tint,(placeTags[0],placeTags[1]),placeTags[2],kind);
                if(mark.icon.width==0) return false;
                placeTags.Add(mark.icon);
                placeTags.Add(mark.caption);
                return true;
            }
            Vector3 screen=game.eyes.WorldToScreenPoint(position);
            var point=new Vector2(screen.x/scale,h-screen.y/scale);
            if(screen.z<=0 || point.y<66 || point.y>bottom-34 || point.x<28 || point.x>w-28) return false;
            face.fontSize=13;
            string text=hit.Name+"   "+StarMap.Range(distance);
            float width=StarMap.Measure(face,text)+16;
            var tag=new Rect(Mathf.Clamp(point.x-width*.5f,8,w-width-8),point.y+11,width,22);
            var icon=new Rect(point.x-10,point.y-10,20,20);
            if(StarMap.Overlaps(placeTags,icon) || StarMap.Overlaps(placeTags,tag)) return false;
            placeTags.Add(icon);
            placeTags.Add(tag);
            game.Map.Signs.Draw(point,18,kind,tint);
            Fill(tag.x,tag.y,tag.width,tag.height,panel);
            Text(tag.x+8,tag.y-3,text,13,tint,width);
            return true;
        }
    }
}
