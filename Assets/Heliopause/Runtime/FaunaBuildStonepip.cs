using System;
using System.Collections.Generic;
using UnityEngine;
using static UnityEngine.Mathf;

namespace Heliopause
{
    internal sealed partial class FaunaBuild
    {
        // Sculpted at four times life size. An adult has a scale of about .25,
        // which also brings its levels of detail four times nearer.
        static partial void Stonepip(ref FaunaBuild b) => b=new() {
            Name="Stonepip",Feet=new Vector3[]{new(.109f,0,.240f),new(.122f,0,-.090f)},
            Stride=.80f,Cadence=1.3f,Trot=new(1.5f,2.5f),Bound=new(1.6f,2.6f),Walking=Pacing,Trotting=Diagonal,Bounding=new[]{.55f,0},Pair=.97f,
            Track=.05f,Gap=.10f,Step=.07f,KneelBy=.05f,SitBy=.05f,Folded=new[]{.22f,-.08f},
            Tucked=new Fold[]{new(10,-20,20,10,10),new(-6,8,-10,-4,0)},Slack=new Fold[]{new(4,-12,16,20,10),new(8,8,-14,20,10)},
            Flank=new(.24f,.19f),Height=.30f,Lip=new(0,-.030f,.030f),
            Chest=new(0,.25f,-.06f),Girth=new(.19f,.18f,.33f),Nape=new(0,.32f,.16f),Head=new(0,.39f,.36f),Cranium=new(.085f,.09f,.13f),Bow=40,
            Pose=(bones,_,_)=>PipMotion.Of(bones)
        };
    }

    // Sixty burrowers may be in sight, so none of them thinks about its joints.
    // Every posture is solved once, when the first is drawn. After that a pip is
    // a mixture of two or three of those pictures. One player serves them all:
    // it is told what to show and writes it before the next one asks.
    internal sealed class PipMotion : IFaunaPose
    {
        internal const int Strides=12,Rises=7,Turns=5,Loop=8;
        internal const int Run=0,Up=Run+Strides,Look=Up+Rises,Eat=Look+Turns,Nose=Eat+Loop,Flat=Nose+Loop,Call=Flat+1,Frames=Call+1;

        static PipMotion shared;
        readonly FaunaRig.Bone[] bones;
        readonly Dictionary<string,int> index=new();
        readonly Vector4[][] frames=new Vector4[Frames][];
        // Up to four pictures and how much of each.
        int a,b,c,d,layers;
        float wa,wb,wc,wd;
        bool told;

        internal static PipMotion Of(FaunaRig.Bone[] bones) => shared!=null && shared.bones==bones ? shared : shared=new PipMotion(bones);
        internal static PipMotion Shared => shared;

        PipMotion(FaunaRig.Bone[] bones)
        {
            this.bones=bones;
            for(int i=0;i<bones.Length;i++) index[bones[i].Name]=i;
            for(int i=0;i<Strides;i++) frames[Run+i]=Gallop(i/(float)Strides);
            for(int i=0;i<Rises;i++) frames[Up+i]=Stand(i/(Rises-1f),0,0,0,0);
            for(int i=0;i<Turns;i++) frames[Look+i]=Stand(1,(i-(Turns-1)*.5f)*32,0,0,0);
            for(int i=0;i<Loop;i++)
            {
                float t=i*2*PI/Loop;
                frames[Eat+i]=Stand(.52f,3*Sin(t),1,.5f-.5f*Cos(2*t),0);
                frames[Nose+i]=Browse(t);
            }
            frames[Flat]=Press();
            frames[Call]=Stand(1,0,0,1,1);
        }

        // Turns are pitch, yaw and bank of each joint against its parent.
        sealed class Joints : Dictionary<string,Vector3>
        {
            public void Pair(string name,float pitch,float yaw=0,float bank=0)
            {
                this[name+"L"]=new(pitch,-yaw,-bank);
                this[name+"R"]=new(pitch,yaw,bank);
            }
        }

        // Solve from the haunches: they carry the body, so they stay where they are.
        Vector4[] Solve(Joints turns,float sink,float slide=0)
        {
            var spin=new Quaternion[bones.Length];
            var place=new Vector3[bones.Length];
            var rows=new Vector4[bones.Length*3];
            for(int i=0;i<bones.Length;i++)
            {
                turns.TryGetValue(bones[i].Name,out var t);
                var local=Quaternion.AngleAxis(t.y,Vector3.up)*Quaternion.AngleAxis(t.z,Vector3.forward)*Quaternion.AngleAxis(t.x,Vector3.right);
                if(bones[i].Neutral!=0) local*=Quaternion.AngleAxis(bones[i].Neutral,bones[i].Axis);
                int parent=bones[i].Parent;
                spin[i]=parent<0?local:spin[parent]*local;
                place[i]=parent<0?bones[i].Pivot:place[parent]+spin[parent]*(bones[i].Pivot-bones[parent].Pivot);
            }
            int l=index["rearUpperL"],r=index["rearUpperR"];
            var shift=.5f*(bones[l].Pivot+bones[r].Pivot-place[l]-place[r])+new Vector3(0,-sink,slide);
            for(int i=0;i<bones.Length;i++)
            {
                var m=Matrix4x4.TRS(place[i]+shift,spin[i],Vector3.one);
                var move=m.MultiplyPoint3x4(-bones[i].Pivot);
                for(int k=0;k<3;k++) rows[i*3+k]=new Vector4(m[k,0],m[k,1],m[k,2],move[k]);
            }
            return rows;
        }

        // From all fours to a pillar on the haunches. Food is held to the mouth
        // in both paws. A caller throws its head back.
        Vector4[] Stand(float rise,float yaw,float hold,float chew,float call)
        {
            float lean=-68*rise, curl=9*rise*(1-.7f*call);
            var j=new Joints {
                ["root"]=new(lean,0,0),["spine4"]=new(curl,0,0),["spine5"]=new(curl,0,0),["spine2"]=new(-curl*.6f,0,0),["spine1"]=new(-curl*.6f,0,0),
                ["neck0"]=new(-lean*.12f+4*hold,yaw*.18f,0),["neck1"]=new(-lean*.13f+5*hold,yaw*.20f,0),["neck2"]=new(-lean*.13f+5*hold,yaw*.20f,0),["neck3"]=new(-lean*.12f+4*hold,yaw*.18f,0),
                ["head"]=new(-lean*.36f-2*curl+16*hold-46*call,yaw*.24f,0),["jaw"]=new(5*chew*hold+17*call,0,0),
                ["tail0"]=new(-lean*.75f,0,0),["tail1"]=new(-6*rise,0,0)
            };
            j.Pair("rearUpper",-lean+1.2f*curl);
            j.Pair("frontBlade",10*rise,0,0);
            // The paws hang on the breast, or come up under the chin.
            j.Pair("frontUpper",Lerp(4*rise,-44,hold),-4*rise-9*hold);
            j.Pair("frontFore",Lerp(50*rise,-60,hold)+2.5f*chew*hold,-13*rise-12*hold);
            j.Pair("frontPastern",30*rise+30*hold); j.Pair("frontHoof",30*rise+24*hold);
            j.Pair("ear",-6*rise+20*call);
            return Solve(j,.018f*rise,.020f*rise);
        }

        // Nose to the ground, turning over a stone, nibbling.
        Vector4[] Browse(float t)
        {
            var j=new Joints {
                ["root"]=new(5,0,0),["spine4"]=new(5,0,0),["spine5"]=new(6,3*Sin(t),0),["spine1"]=new(-6,0,0),["spine0"]=new(-6,0,0),["pelvis"]=new(-6,0,0),
                ["neck0"]=new(13,4*Sin(t),0),["neck1"]=new(10,4*Sin(t),0),["neck2"]=new(6,3*Sin(t),0),["neck3"]=new(2,3*Sin(t),0),
                ["head"]=new(8+4*Sin(2*t),4*Sin(t),0),["jaw"]=new(3+3*Cos(4*t),0,0),["muzzle"]=new(3*Sin(4*t),0,0),["tail0"]=new(4,3*Sin(t),0)
            };
            j.Pair("rearUpper",7); j.Pair("frontUpper",-14); j.Pair("frontFore",10); j.Pair("frontPastern",-6); j.Pair("frontHoof",-4);
            return Solve(j,.016f);
        }

        // A bound: the back closes as the hind feet pass the fore, then opens.
        Vector4[] Gallop(float u)
        {
            float w=2*PI*u, gather=Cos(w), fore=Sin(w-.5f), hind=Sin(w+2.4f);
            var j=new Joints {
                ["root"]=new(-6*Sin(w),0,0),["spine4"]=new(8*gather+2,0,0),["spine5"]=new(8*gather,0,0),["spine2"]=new(-7*gather,0,0),["spine1"]=new(-8*gather,0,0),
                ["spine0"]=new(-8*gather,0,0),["pelvis"]=new(-9*gather,0,0),["neck0"]=new(-6*gather+4,0,0),["neck1"]=new(-5*gather,0,0),["neck3"]=new(-4*gather,0,0),
                ["head"]=new(-5*gather+5*Sin(w)-4,0,0),["tail0"]=new(24+12*gather,0,0),["tail1"]=new(9,0,0)
            };
            j.Pair("frontUpper",-34*fore+4); j.Pair("frontFore",26*Max(0,Cos(w-.5f))+8*fore); j.Pair("frontPastern",22*Max(0,Cos(w-.5f))); j.Pair("frontHoof",18*Max(0,-fore));
            j.Pair("rearUpper",30*gather-34*hind); j.Pair("rearFore",18*Max(0,Cos(w+2.4f))); j.Pair("rearCannon",-26*Max(0,-hind)); j.Pair("rearHoof",20*Max(0,-hind));
            j.Pair("ear",26);
            return Solve(j,.014f-.045f*Sin(w+.6f));
        }

        // Pressed to the ground, or squeezing into a hole.
        Vector4[] Press()
        {
            var j=new Joints {["spine4"]=new(4,0,0),["neck0"]=new(8,0,0),["neck1"]=new(6,0,0),["head"]=new(-6,0,0),["tail0"]=new(10,0,0)};
            j.Pair("rearUpper",-12); j.Pair("rearFore",26); j.Pair("rearCannon",-14); j.Pair("frontUpper",24); j.Pair("frontFore",-34); j.Pair("frontPastern",10); j.Pair("ear",40);
            return Solve(j,.075f);
        }

        // Choose the picture: a clip and a place in it, mixed with another.
        internal void Show(int clip,int length,bool loop,float at,float weight=1)
        {
            if(!told) (layers,told)=(0,true);
            if(weight<.01f || layers>2) return;
            float x=loop?Repeat(at,1)*length:Clamp01(at)*(length-1);
            int i=Min(length-1,(int)x),k=loop?(i+1)%length:Min(length-1,i+1);
            float f=x-i;
            if(layers==0) (a,b,wa,wb,layers)=(clip+i,clip+k,(1-f)*weight,f*weight,1);
            else (c,d,wc,wd,layers)=(clip+i,clip+k,(1-f)*weight,f*weight,2);
        }

        public void Advance(in FaunaContact p,float seconds)
        {
            Seconds=seconds;
            // The colony has told it. Anyone else is read from the contact.
            if(told) return;
            float run=Rise(.4f,1.4f,p.Speed/Max(.01f,p.Scale));
            if(run>0) Show(Run,Strides,true,p.Phase/(2*PI),run);
            if(p.Graze>.5f) Show(Nose,Loop,true,seconds/3,1-run);
            else if(p.Vigilance>.98f) Show(Look,Turns,false,.5f+.5f*p.Attention,1-run);
            else Show(Up,Rises,false,p.Vigilance,1-run);
        }
        static float Rise(float lo,float hi,float x) => SmoothStep(0,1,(x-lo)/(hi-lo));

        public void Write(Span<Vector4> rows)
        {
            told=false;
            var fa=frames[a];
            if(layers<2 && wb<.02f*wa) { fa.CopyTo(rows); return; }
            var fb=frames[b];
            if(layers<2)
            {
                for(int i=0;i<rows.Length;i++)
                {
                    ref var p=ref fa[i]; ref var q=ref fb[i]; ref var o=ref rows[i];
                    o.x=p.x*wa+q.x*wb; o.y=p.y*wa+q.y*wb; o.z=p.z*wa+q.z*wb; o.w=p.w*wa+q.w*wb;
                }
                return;
            }
            var fc=frames[c];
            var fd=frames[d];
            for(int i=0;i<rows.Length;i++)
            {
                ref var p=ref fa[i]; ref var q=ref fb[i]; ref var r=ref fc[i]; ref var s=ref fd[i]; ref var o=ref rows[i];
                o.x=p.x*wa+q.x*wb+r.x*wc+s.x*wd; o.y=p.y*wa+q.y*wb+r.y*wc+s.y*wd;
                o.z=p.z*wa+q.z*wb+r.z*wc+s.z*wd; o.w=p.w*wa+q.w*wb+r.w*wc+s.w*wd;
            }
        }

        // Where a point of the sculpt is in the picture just chosen.
        internal Vector3 Posed(string bone,Vector3 rest)
        {
            var o=Vector3.zero;
            int i=index[bone]*3;
            void Add(int frame,float weight)
            {
                var m=frames[frame];
                for(int k=0;k<3;k++) o[k]+=weight*(m[i+k].x*rest.x+m[i+k].y*rest.y+m[i+k].z*rest.z+m[i+k].w);
            }
            Add(a,wa); Add(b,wb);
            if(layers>1) { Add(c,wc); Add(d,wd); }
            return o;
        }

        public float Seconds { get; private set; }
        public float Lungs => Sin(Seconds*9);
        public float Crest => 0;
        public float Young { get; internal set; }
        public float Old => 0;
        public float Flush => 0;
        public float Dead => 0;
    }
}
