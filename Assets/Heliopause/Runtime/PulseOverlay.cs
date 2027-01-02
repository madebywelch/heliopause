using System.Collections.Generic;
using UnityEngine;

namespace Heliopause
{
    public sealed partial class Instruments
    {
        readonly List<Vector3> veinPoints=new(PulseShape.Capacity);
        readonly Vector2[] veinPixels=new Vector2[PulseShape.Capacity+8];
        readonly Vector2[] contour=new Vector2[PulseShape.Capacity*2];
        readonly List<(Vector2 point,Color tint)> scanFill=new(512);

        readonly List<(Vector2 top,string name,float metres,Color tint,OreSweep.Echo hit)> deposits=new();
        readonly List<(Rect tag,string text,string name,Color tint,float opacity)> depositLabels=new();
        readonly List<Rect> windowFrame=new();
        Dictionary<OreSweep.Echo,(Rect tag,Rect leaving,float until)> lastCaption=new(),nextCaption=new();
        readonly Vector2[] clipped=new Vector2[PulseShape.Capacity+8];

        bool OreIconOnly(Vector2 point,float w,float h,string name) =>
            game.Seat==Expedition.Station.Helm && game.Hull==ShipType.Swift && questCard.width>0 &&
            (point-new Vector2(w*.5f,h*.5f)).sqrMagnitude>52*52 && Subdued(PlaceKind.Ore,name);

        void ScanMarks(float w,float h,float scale,bool helm,Landmark? labeledOre,(Rect icon,Rect caption) oreMark)
        {
            if(!helm && !game.Pack.Scanner.Aiming) DrawOreRim(w,h);
            var sweep=game.avionics.Minerals;
            if(!game.avionics.OreMode || !sweep.Active || Event.current.type!=EventType.Repaint || TitleView.Covers ||
                game.AtTitle || game.Lost || game.Crew?.Visiting==true || sweep.Origin.World!=OceanWorld.World) return;
            float bottom=helm?(game.Exterior?h-97:h*.58f):h-143;
            lens=game.eyes.projectionMatrix*game.eyes.worldToCameraMatrix;
            deck=Quaternion.Inverse(game.Rotation);
            lines.Clear();
            scanFill.Clear();
            deposits.Clear();
            if(sweep.Running) Wave(sweep,w,h,bottom);
            int sought=helm && game.Hull==ShipType.Swift && questCard.width>0?SoughtSign:-1;
            int marked=0;
            for(int i=-1;i<sweep.Count;i++)
            {
                if(sweep.Count==0 || i==sweep.Target) continue;
                var hit=sweep[i<0?sweep.Target:i];
                if(hit.ScopeOnly(game.ObservedHull)) continue;
                float elapsed=sweep.Age-hit.Arrives;
                // Keep the scan and the followed pin together on the same patch of ground.
                float lift=helm || hit.Liquid?1.5f:0;
                var position=deck*SurfaceOffset(game,hit.Site.East,hit.Site.North,hit.Ground+lift);
                float distance=Vector3.Distance(position,game.eyes.transform.position);
                if(distance<.5f || distance>2*sweep.Reach) continue;
                float fade=Mathf.SmoothStep(1,0,Mathf.InverseLerp(6,OreSweep.GlowSeconds,elapsed));
                Vector2 top=default;
                if(Subdued(PlaceKind.Ore,hit.Name)) fade*=.5f;
                bool outlineOnly=helm && game.Hull==ShipType.Swift && !game.Exterior && !hit.Liquid;
                bool glowing=fade>0 && distance<950 && TraceDeposit(hit,w,h,fade*Mathf.Clamp01((950-distance)/250),outlineOnly,out top);
                // Guidance already names this outcrop. Keep its glow without a second range.
                if(!hit.Liquid && labeledOre is Landmark pin &&
                    pin.Latitude==hit.Site.Latitude && pin.Longitude==hit.Site.Longitude) continue;
                if(glowing)
                {
                    string name=DepositSigns.Label(hit.Name);
                    int group=0;
                    while(group<deposits.Count && (deposits[group].name!=name ||
                        (deposits[group].top-top).sqrMagnitude>64*64)) group++;
                    if(group==deposits.Count) deposits.Add((top,name,distance,DepositInk(hit),hit));
                    else
                    {
                        var other=deposits[group];
                        deposits[group]=(other.top.y<top.y?other.top:top,name,Mathf.Min(distance,other.metres),other.tint,other.hit);
                    }
                    continue;
                }
                // Six nearer incidental finds must not crowd the quest ore out of the scan.
                if((marked<6 || sought>=0 && DepositSigns.Column(PlaceKind.Ore,hit.Name)==sought) &&
                    (hit.Liquid || elapsed>=OreSweep.GlowSeconds-.5f) &&
                    DepositTag(hit,position,w,h,scale,bottom,distance,i<0)) marked++;
            }
            var pen=helm?pulseMask?.Pen(w,h,game.Hull==ShipType.Swift?questCard:default,oreMark):null;
            if(helm && !pen) { lines.Clear(); return; }
            windowFrame.Clear();
            if(helm && !game.Exterior && (sweep.Running || deposits.Count>0)) pulseMask.Windows(windowFrame,w,h);
            if(deposits.Count==0 || windowFrame.Count==0) lastCaption.Clear();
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
            depositLabels.Clear();
            if(deposits.Count>0) LabelDeposits(w,h,bottom,helm);
            Plot(w,h,pen);
            lines.Clear();
            // A second rim or leader can pass through the caption of a nearer vein.
            foreach(var (tag,text,name,tint,opacity) in depositLabels)
            {
                var back=panel;
                var ink=tint;
                back.a*=opacity;
                ink.a*=opacity;
                bool subdued=Subdued(PlaceKind.Ore,name);
                if(subdued)
                {
                    float gaze=Gaze(tag.center,w,h);
                    back.a*=gaze;
                    ink.a*=gaze;
                }
                if(text==null)
                {
                    game.Map.Signs.Draw(tag.center,14,PlaceKind.Ore,ink,name);
                    continue;
                }
                Fill(tag.x,tag.y,tag.width,tag.height,back);
                game.Map.Signs.Draw(new Vector2(tag.x+13,tag.center.y),subdued?14:18,PlaceKind.Ore,ink,name);
                Text(tag.x+23,tag.y-3,text,subdued?11:13,ink,tag.width-23,true,height:27);
            }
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

        static Color DepositInk(OreSweep.Echo hit) => hit.Liquid || string.IsNullOrWhiteSpace(hit.Name)
            ?hit.Tint:OreEye.Tint(hit.Solid.ore).linear;

        bool TraceDeposit(OreSweep.Echo hit,float w,float h,float fade,bool outlineOnly,out Vector2 top)
        {
            top=default;
            var body=hit.Solid;
            int count=0;
            void Pixel(Vector4 clip) =>
                veinPixels[count++]=new Vector2((1+clip.x/clip.w)*w*.5f,(1-clip.y/clip.w)*h*.5f);
            if(hit.Liquid)
            {
                var centre=SurfaceOffset(game,hit.Site.East,hit.Site.North,hit.Ground-hit.Pool.Depth);
                // The camera can be over the bed. Clip its ordered rim before
                // dividing by depth so the part ahead of the eye stays visible.
                const int sides=48;
                const float near=.1f;
                var previous=Project(deck*(centre+Vector3.forward*hit.Pool.Radius));
                for(int i=1;i<=sides;i++)
                {
                    float angle=i*(2*Mathf.PI/sides);
                    var offset=new Vector3(Mathf.Sin(angle),0,Mathf.Cos(angle))*hit.Pool.Radius;
                    var current=Project(deck*(centre+offset));
                    if((previous.w<near)!=(current.w<near))
                        Pixel(Vector4.Lerp(previous,current,(near-previous.w)/(current.w-previous.w)));
                    if(current.w>=near) Pixel(current);
                    previous=current;
                }
            }
            else
            {
                var centre=SurfaceOffset(game,body.x,body.z,body.y);
                PulseShape.Sample(body,veinPoints);
                foreach(var offset in veinPoints)
                {
                    var point=offset;
                    float ceiling=hit.Ground-body.y;
                    if(centre.sqrMagnitude<160*160 && OceanWorld.TryFloor(body.x+point.x,body.z+point.z,out float y))
                        ceiling=y-body.y;
                    point.y=Mathf.Min(point.y,ceiling);
                    var clip=Project(deck*(centre+point));
                    if(clip.w<.1f) return false;
                    Pixel(clip);
                }
            }
            int n=PulseHull.Outline(veinPixels,count,contour);
            if(n<3 || !VisibleTop(n,w,h,out top)) return false;
            Color ink=DepositInk(hit).gamma;
            for(int i=0;i<n;i++) GlowEdge(contour[i],contour[(i+1)%n],ink,.86f*fade,1.6f);
            if(outlineOnly) return true;

            var sum=Vector2.zero;
            for(int i=0;i<n;i++) sum+=contour[i];
            var middle=sum/n;
            Color rim=ink;
            ink.a=.055f*fade;
            rim.a=.21f*fade;
            for(int i=0;i<n;i++)
            {
                var a=contour[i];
                var b=contour[(i+1)%n];
                scanFill.Add((middle,ink));
                scanFill.Add((a,rim));
                scanFill.Add((b,rim));
            }
            return true;
        }

        // Clip a copy of the convex hull. Clipping the actual glow would draw a
        // bright artificial rim along the screen edge. Each cut adds at most one vertex.
        bool VisibleTop(int count,float w,float h,out Vector2 top)
        {
            top=default;
            System.Array.Copy(contour,clipped,count);
            var source=clipped;
            var dest=veinPixels;
            for(int side=0;side<4;side++)
            {
                int axis=side/2;
                float edge=side%2==0?0:axis==0?w:h;
                int sign=side%2==0?1:-1;
                int used=0;
                var a=source[count-1];
                for(int i=0;i<count;i++)
                {
                    var b=source[i];
                    bool inside=sign*(b[axis]-edge)>=0;
                    if(inside!=(sign*(a[axis]-edge)>=0))
                        dest[used++]=Vector2.Lerp(a,b,(edge-a[axis])/(b[axis]-a[axis]));
                    if(inside) dest[used++]=b;
                    a=b;
                }
                if(used<3) return false;
                count=used;
                (source,dest)=(dest,source);
            }
            top=source[0];
            for(int i=1;i<count;i++) if(source[i].y<top.y) top=source[i];
            float left=top.x,right=top.x;
            for(int i=0;i<count;i++) if(source[i].y<=top.y+2)
            {
                left=Mathf.Min(left,source[i].x);
                right=Mathf.Max(right,source[i].x);
            }
            top.x=(left+right)*.5f;
            return true;
        }

        void LabelDeposits(float w,float h,float bottom,bool helm)
        {
            int first=placeTags.Count;
            placeTags.Add(new Rect(w*.5f-32,h*.5f-32,64,64));
            // These panels paint after the scan. Reserve only the ones visible this frame.
            var build=BuildReading(w);
            if(build.width>0) placeTags.Add(build);
            bool rate=build.width>0 && fpsLabel!=null;
            if(rate)
            {
                placeTags.Add(WeatherReading(w));
                if(game.Settings.numbers!=1) placeTags.Add(SoundList(w));
            }
            if(rate || game.TestFlight) placeTags.Add(CreativeHint(w));
            if(game.Model && (!helm || game.Exterior))
            {
                var parts=game.Model.Parts;
                Vector2 min=new(w,h),max=Vector2.zero;
                for(int i=0;i<parts.Count;i++)
                {
                    var bounds=parts[i].Renderer.bounds;
                    var lo=bounds.min;
                    var hi=bounds.max;
                    for(int j=0;j<8;j++)
                    {
                        var p=Project(new Vector3((j&1)==0?lo.x:hi.x,(j&2)==0?lo.y:hi.y,(j&4)==0?lo.z:hi.z));
                        if(p.w<.1f) continue;
                        Vector2 pixel=new((1+p.x/p.w)*w*.5f,(1-p.y/p.w)*h*.5f);
                        min=Vector2.Min(min,pixel);
                        max=Vector2.Max(max,pixel);
                    }
                }
                if(max.x>min.x && max.y>min.y) placeTags.Add(Rect.MinMaxRect(min.x,min.y,max.x,max.y));
            }
            const float handoff=.14f;
            int reserved=placeTags.Count-first;
            placeTags.AddRange(windowFrame);
            foreach(var (top,name,metres,tint,hit) in deposits)
            {
                bool subdued=Subdued(PlaceKind.Ore,name);
                face.fontSize=subdued?11:13;
                bool iconOnly=!hit.Liquid && OreIconOnly(top,w,h,name);
                string text=iconOnly?null:name+"   "+StarMap.Range(metres);
                float width=iconOnly?22:StarMap.Measure(face,text)+36;
                lastCaption.TryGetValue(hit,out var previous);
                // Crossing the aim threshold changes the box from a sign to a full caption.
                if((previous.tag.width==22)!=iconOnly) previous=default;
                var tag=DepositSpace(top,width,w,bottom,previous.tag.center);
                if(tag.width==0)
                {
                    // Looking into a bulkhead may leave no glass wide enough.
                    // Keep the name and still respect quests and the other names.
                    placeTags.RemoveRange(first+reserved,windowFrame.Count);
                    tag=DepositSpace(top,width,w,bottom,Vector2.zero,true);
                    placeTags.InsertRange(first+reserved,windowFrame);
                }
                if(windowFrame.Count!=0)
                {
                    // Hand the name across a pillar without sliding letters over metal.
                    if(previous.tag.width>0 && !tag.Overlaps(previous.tag))
                        previous=(tag,previous.tag,Time.unscaledTime+handoff);
                    nextCaption[hit]=(tag,previous.leaving,previous.until);
                }
                placeTags.Add(tag);
                var end=Vector2.Max(tag.min,Vector2.Min(tag.max,top));
                var leader=tint.gamma;
                if(subdued) leader.a*=.5f;
                lines.Add((top,end,leader,subdued?1:1.4f));
                depositLabels.Add((tag,text,name,tint,1));
            }
            lastCaption.Clear();
            if(windowFrame.Count!=0)
            {
                (lastCaption,nextCaption)=(nextCaption,lastCaption);
                // A departing caption never displaces a new one or covers a moving frame.
                for(int i=0;i<deposits.Count;i++)
                {
                    var (tag,leaving,until)=lastCaption[deposits[i].hit];
                    float fade=Mathf.Clamp01((until-Time.unscaledTime)/handoff);
                    if(fade<=0 || StarMap.Overlaps(placeTags,leaving)) continue;
                    var label=depositLabels[i];
                    depositLabels[i]=(tag,label.text,label.name,label.tint,1-fade);
                    depositLabels.Add((leaving,label.text,label.name,label.tint,fade));
                    placeTags.Add(leaving);
                }
                placeTags.RemoveRange(first+reserved,windowFrame.Count);
            }
            // DrawAround still needs the label boxes, but has its own rules for signs.
            placeTags.RemoveRange(first,reserved);
        }

        // Try rows above and below the preferred spot. Slide past occupied
        // intervals in both directions and keep the shortest leader.
        Rect DepositSpace(Vector2 top,float width,float w,float bottom,Vector2 previous,bool fallback=false)
        {
            float x=Mathf.Clamp(top.x-width*.5f,8,w-width-8);
            float y=Mathf.Clamp(top.y-32,10,bottom-24);
            var best=new Rect(x,y,width,22);
            float cost=float.PositiveInfinity;
            for(int row=0;row*26<bottom && row*26<cost;row++)
            {
                for(int side=-1;side<=1;side+=2)
                {
                    float at=y+side*row*26;
                    if(at<10 || at>bottom-24 || row==0 && side==1) continue;
                    for(int dir=-1;dir<=1;dir+=2)
                    {
                        var box=new Rect(x,at,width,22);
                        while(box.x>=8 && box.xMax<=w-8)
                        {
                            float start=box.x;
                            foreach(var taken in placeTags)
                            {
                                if(taken.width<=0 || box.yMax+3<=taken.y || box.y>=taken.yMax+3 ||
                                    box.xMax+4<=taken.x || box.x>=taken.xMax+4) continue;
                                box.x=dir<0?taken.x-width-5:taken.xMax+5;
                            }
                            if(box.x!=start) continue;
                            // Prefer a sideways shift over flipping from above the ship
                            // to below it as a nearby outcrop passes behind the hull.
                            float score=Mathf.Abs(box.x-x)+row*(side>0?52:32);
                            // A few pixels of motion near the middle of a post should
                            // not swap panes. Let a long leader pull the name across.
                            if(previous!=Vector2.zero)
                                score+=Mathf.Min(width,Vector2.Distance(box.center,previous))*.8f;
                            if(score<cost) { best=box; cost=score; }
                            break;
                        }
                    }
                }
            }
            if(float.IsInfinity(cost))
            {
                if(!fallback && windowFrame.Count>0) return default;
                // Even when every row is full, leave the quest readable.
                if(questCard.Overlaps(best)) best.x=questCard.xMax+5;
            }
            return best;
        }

        bool DepositTag(OreSweep.Echo hit,Vector3 position,float w,float h,float scale,float bottom,float distance,bool target)
        {
            var tint=hit.Tint;
            var kind=hit.Liquid?PlaceKind.Water:PlaceKind.Ore;
            if(target && game.TrackingDeposit && game.Map.Guidance(OceanWorld.World) is not Landmark)
            {
                var mark=DrawPin(w,h,scale,position,DepositSigns.Label(hit.Name),Landmark.Tint(PlaceKind.Ore),(placeTags[0],placeTags[1]),placeTags[2],kind,selectedOre:true);
                if(mark.icon.width==0) return false;
                placeTags.Add(mark.icon);
                placeTags.Add(mark.caption);
                return true;
            }
            Vector3 screen=game.eyes.WorldToScreenPoint(position);
            var point=new Vector2(screen.x/scale,h-screen.y/scale);
            if(screen.z<=0 || point.y<66 || point.y>bottom-34 || point.x<28 || point.x>w-28) return false;
            if(Inventory.OnFoot(game)) return QuietMark(point,w,h,distance,DepositSigns.Label(hit.Name),kind,tint);
            bool subdued=Subdued(kind,hit.Name);
            var icon=new Rect(point.x-10,point.y-10,20,20);
            if(StarMap.Overlaps(placeTags,icon)) return false;
            if(!hit.Liquid && OreIconOnly(point,w,h,hit.Name))
            {
                if(RepeatDeposit(point,kind,hit.Name)) return false;
                placeTags.Add(icon);
                tint.a*=Gaze(point,w,h);
                game.Map.Signs.Draw(point,14,kind,tint,hit.Name);
                return true;
            }
            int size=subdued?11:13;
            face.fontSize=size;
            string text=DepositSigns.Label(hit.Name)+"   "+StarMap.Range(distance);
            float width=StarMap.Measure(face,text)+16;
            var tag=new Rect(Mathf.Clamp(point.x-width*.5f,8,w-width-8),point.y+(subdued?8:11),width,subdued?18:22);
            if(StarMap.Overlaps(placeTags,tag) || RepeatDeposit(point,kind,hit.Name)) return false;
            placeTags.Add(icon);
            placeTags.Add(tag);
            var back=panel;
            if(subdued)
            {
                float gaze=Gaze(point,w,h);
                tint.a*=gaze;
                back.a*=gaze;
            }
            game.Map.Signs.Draw(point,subdued?14:18,kind,tint,hit.Name);
            Fill(tag.x,tag.y,tag.width,tag.height,back);
            Text(tag.x+8,tag.y-3,text,size,tint,width,height:tag.height+5);
            return true;
        }
    }
}
