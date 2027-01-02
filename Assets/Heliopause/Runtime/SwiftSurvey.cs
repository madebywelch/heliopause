using System.Collections.Generic;
using UnityEngine;
using UnityEngine.Rendering;
using Site=Heliopause.HullDamage.DamageSite;

namespace Heliopause
{
    // SurveySites is in repair priority order. Remember only when each live
    // marker appeared, so closing a door reveals the previous fault again.
    internal sealed class SurveyFocus
    {
        Dictionary<(string,Vector3,bool),long> prior=new(), current=new();
        long tick;

        internal int Update(IReadOnlyList<Site> sites)
        {
            tick++;
            long newest=0;
            int index=-1;
            current.Clear();
            for(int i=0;i<sites.Count;i++)
            {
                var site=sites[i];
                var key=(site.Label,site.Point,site.Flowing);
                if(!prior.TryGetValue(key,out long since)) since=tick;
                current[key]=since;
                if(since<=newest) continue;
                newest=since;
                index=i;
            }
            (prior,current)=(current,prior);
            return index;
        }
    }

    sealed class SwiftSurvey
    {
        static readonly Vector3 Centre=new(0,.78f,-.26f);
        static readonly Rect Box=new(-235,-149,136,82);
        const float Scale=11.7f;
        readonly SurveyFocus focus=new();
        readonly Material glass;
        readonly RenderTexture image;
        readonly CommandBuffer draw=new() { name="Swift hull survey" };
        readonly List<(KestrelModel.Part part,int leg)> parts=new();
        readonly Transform root;
        readonly LandingGear gear;
        Matrix4x4 view;
        float yaw=55, elevation=16, lastTime;
        (float,float,float,float,int) painted;

        internal SwiftSurvey(Expedition game,KestrelModel model,Material ink)
        {
            root=model.transform;
            gear=game.damage.skin.GetComponent<LandingGear>();
            // The last whole level shares the real door, legs and engine pivots.
            foreach(var part in model.Level("SwiftVeryFar").Parts)
            {
                int leg=-1;
                if(part.Parent.StartsWith("Leg ") || part.Parent.StartsWith("Foot "))
                {
                    var p=part.Bounds.center;
                    leg=(p.z<0?2:0)+(p.x>0?1:0);
                }
                parts.Add((part,leg));
            }
            glass=new Material(Resources.Load<Shader>("SwiftSurvey"));
            glass.SetVector("_SurveyScale",new Vector4(2*Scale/Box.width,2*Scale/Box.height,0,0));
            image=new RenderTexture(272,164,16,RenderTextureFormat.ARGB32) { name="Swift survey" };
            ink.SetTexture("_HullImage",image);
            lastTime=Time.time;
        }

        internal void Dispose()
        {
            draw.Release();
            Object.Destroy(image);
            Object.Destroy(glass);
        }

#if UNITY_EDITOR
        internal static System.Action<bool,double> Sample;
#endif
        internal void Show(Expedition game,Panel panel)
        {
#if UNITY_EDITOR
            long start=System.Diagnostics.Stopwatch.GetTimestamp();
#endif
            var sites=game.damage.SurveySites(operating:true);
            int newest=focus.Update(sites);
            float target=55, tilt=16;
            if(newest>=0)
            {
                var p=sites[newest].Point-Centre;
                // Keep enough broadside to distinguish the nose from the stern.
                target=(p.x<0?-1:1)*Mathf.Clamp(Mathf.Atan2(Mathf.Abs(p.x),p.z)*Mathf.Rad2Deg,43,137);
                tilt=p.y<0?-15:18;
            }
            float dt=Time.time-lastTime;
            lastTime=Time.time;
            yaw=Mathf.MoveTowardsAngle(yaw,target,340*dt);
            elevation=Mathf.MoveTowards(elevation,tilt,110*dt);
            int lost=0;
            for(int i=0;i<4;i++) if(!game.damage.LegIntact(i)) lost|=1<<i;
            var pose=(yaw,elevation,game.HatchAperture,gear.Extension,lost);
            bool redraw=painted!=pose || !image.IsCreated();
            if(redraw)
            {
                if(!image.IsCreated()) image.Create();
                painted=pose;
                view=Matrix4x4.TRS(Centre,Quaternion.Euler(elevation,yaw+180,0),Vector3.one).inverse;
                glass.SetMatrix("_SurveyView",view);
                draw.Clear();
                draw.SetRenderTarget(image);
                draw.ClearRenderTarget(true,true,Color.clear);
                var local=root.worldToLocalMatrix;
                foreach(var (part,leg) in parts)
                {
                    if(leg>=0 && (lost&(1<<leg))!=0) continue;
                    draw.DrawMesh(part.Mesh,local*part.Transform.localToWorldMatrix,glass,0,0);
                }
                Graphics.ExecuteCommandBuffer(draw);
            }
            // During transfer the speed dial moves left over the top of this space.
            Rect box=game.Route.Active ? new Rect(-234,-149,88,53) : Box;
            panel.HullImage(box);
            // Project all sites, even through the far side. Draw the most
            // recent one last, with a ring when air actually passes through.
            for(int i=sites.Count-1;i>=0;i--) if(i!=newest) Mark(panel,box,sites[i],false);
            if(newest>=0) Mark(panel,box,sites[newest],true);
#if UNITY_EDITOR
            Sample?.Invoke(redraw,1000.0*(System.Diagnostics.Stopwatch.GetTimestamp()-start)/System.Diagnostics.Stopwatch.Frequency);
#endif
        }

        void Mark(Panel panel,Rect box,Site site,bool newest)
        {
            Vector2 at=box.center+(Vector2)view.MultiplyPoint3x4(site.Point)*(Scale*box.width/Box.width);
            float r=site.Critical?5:3.5f;
            panel.Circle(at,r*.5f,r+2,Color.black,segmentDegrees:30);
            panel.Circle(at,r*.5f,r,site.Tone,segmentDegrees:30);
            if(newest || site.Flowing)
                panel.Circle(at,r+3,2,site.Tone,site.Flowing?360:240,60,24);
        }
    }
}
