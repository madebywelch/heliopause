using System;
using System.Collections.Generic;
using UnityEngine;

namespace Heliopause
{
    // Which level of every group is drawn. Up close each group chooses alone by its own distance, so whoever
    // sits in the cab does not pay for screws on the tail. From where the first whole level will do, the
    // ship changes at once. A level is taken from where its error is smaller than a pixel.
    sealed class GroupDetail
    {
        sealed class Group
        {
            internal Transform At;
            internal List<Renderer>[] Levels;
            internal Bounds Box;
            internal bool Sized;
            internal int Shown=-1;
        }

        // A coarser level may stray by nine tenths of a pixel. Going down waits a little longer than coming
        // back, so nothing flickers between two.
        const float Pixel=.9f, Linger=1.12f;
        readonly ChannelPlan.Level[] levels;
        readonly int near;
        readonly List<Group> groups=new();
        readonly Dictionary<(string,Transform),Group> known=new();
        readonly List<Renderer>[] whole;
        // The level of the whole ship, or -1 while the groups choose.
        internal int Whole {get;private set;}=-1;
        // Standing in for the camera, for checks and pictures.
        internal bool Frozen;
        internal event Action<MeshRenderer> Showing;
        // Dents and holes are in the full level alone.
        internal bool Torn;
        // The legs are solid by their renderers. Hidden ones stay switched on.
        readonly HashSet<Renderer> struts=new();

        internal GroupDetail(ChannelPlan.Level[] levels)
        {
            this.levels=levels;
            near=Array.FindIndex(levels,l=>l.whole);
            if(near<0) near=levels.Length;
            whole=new List<Renderer>[levels.Length];
            for(int i=near;i<levels.Length;i++) whole[i]=new();
        }

        internal void Add(int level,string path,Transform at,Renderer skin)
        {
            skin.enabled=false;
            if(level>=near)
            {
                whole[level].Add(skin);
                return;
            }
            if(!known.TryGetValue((path,at),out var group))
            {
                groups.Add(known[(path,at)]=group=new Group { At=at, Levels=new List<Renderer>[near] });
                for(int i=0;i<near;i++) group.Levels[i]=new();
            }
            group.Levels[level].Add(skin);
            if(level!=0) return;
            var box=skin.localBounds;
            // Everything below a body hangs on it without a turn of its own, apart from the screens.
            var to=at.worldToLocalMatrix*skin.transform.localToWorldMatrix;
            for(int i=0;i<8;i++)
            {
                var p=to.MultiplyPoint3x4(box.center+Vector3.Scale(box.extents,new((i&1)*2-1,(i&2)-1,(i>>2)*2-1)));
                if(!group.Sized) (group.Box,group.Sized)=(new Bounds(p,Vector3.zero),true);
                else group.Box.Encapsulate(p);
            }
        }

        // Grain is the millimetres that a pixel covers at one metre.
        internal void Refresh(Vector3 eye,float grain)
        {
            if(Frozen) return;
            if(Torn)
            {
                Force(0);
                return;
            }
            float closest=float.PositiveInfinity;
            var ranges=distances;
            if(ranges.Length<groups.Count) ranges=distances=new float[groups.Count];
            for(int i=0;i<groups.Count;i++)
            {
                var g=groups[i];
                var local=g.At.InverseTransformPoint(eye);
                // A rolled up curtain has a scale. Measure in metres.
                ranges[i]=Vector3.Scale(local-g.Box.ClosestPoint(local),g.At.lossyScale).magnitude;
                closest=Mathf.Min(closest,ranges[i]);
            }
            int Level(float distance,int from,int last,int now)
            {
                float seen=Pixel*grain*distance;
                int level=from;
                while(level<last && 1000*levels[level+1].slack*(level<now ? 1 : Linger)<=seen) level++;
                return level;
            }
            // Whole levels replace the last of the near ones.
            int all=Level(closest,near-1,levels.Length-1,Whole<0 ? near-1 : Whole);
            Ship(all<near ? -1 : all);
            if(Whole>=0) return;
            for(int i=0;i<groups.Count;i++)
                Show(groups[i],Level(ranges[i],0,near-1,Mathf.Max(0,groups[i].Shown)));
        }
        float[] distances=Array.Empty<float>();

        // Puts one level on everything, for checks.
        internal void Force(int level)
        {
            Ship(level>=near ? level : -1);
            if(level<near) foreach(var g in groups) Show(g,level);
        }

        void Ship(int level)
        {
            if(level==Whole) return;
            // What a script draws is in several levels. Darken before lighting.
            if(Whole>=0) foreach(var skin in whole[Whole]) Draw(skin,false);
            else foreach(var g in groups) Show(g,-1);
            Whole=level;
            if(level>=0) foreach(var skin in whole[level]) Draw(skin,true);
        }

        void Draw(Renderer skin,bool on)
        {
            if(struts.Contains(skin)) skin.forceRenderingOff=!on;
            else skin.enabled=on;
            if(on && skin is MeshRenderer mesh) Showing?.Invoke(mesh);
        }

        // One renderer takes the place of several in the full level.
        internal void Join(Predicate<Renderer> gone,Renderer one)
        {
            foreach(var g in groups)
            {
                bool drawn=g.Shown==0;
                foreach(var skin in g.Levels[0]) if(gone(skin)) skin.enabled=false;
                if(g.Levels[0].RemoveAll(gone)==0) continue;
                g.Levels[0].Add(one);
                struts.Add(one);
                Draw(one,drawn);
                return;
            }
            throw new InvalidOperationException("Nothing to join for "+one.name);
        }

        void Show(Group g,int level)
        {
            if(level==g.Shown) return;
            if(g.Shown>=0) foreach(var skin in g.Levels[g.Shown]) Draw(skin,false);
            g.Shown=level;
            if(level>=0) foreach(var skin in g.Levels[level]) Draw(skin,true);
        }

        // Drawn now.
        internal (int triangles,int batches) Cost()
        {
            long corners=0;
            int batches=0;
            void Count(List<Renderer> skins)
            {
                foreach(var skin in skins)
                {
                    if(!skin.enabled || skin.forceRenderingOff || !skin.gameObject.activeInHierarchy) continue;
                    corners+=skin.GetComponent<MeshFilter>().sharedMesh.GetIndexCount(0);
                    batches++;
                }
            }
            if(Whole>=0) Count(whole[Whole]);
            else foreach(var g in groups) if(g.Shown>=0) Count(g.Levels[g.Shown]);
            return ((int)(corners/3),batches);
        }
    }
}
