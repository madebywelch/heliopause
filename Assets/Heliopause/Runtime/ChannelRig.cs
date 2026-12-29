using System;
using System.Collections.Generic;
using UnityEngine;

namespace Heliopause
{
    // The moving bodies of a hull with a ChannelPlan. The table holds every joint, limit, speed and order, and
    // what has to wait for what. motion.py of the ship writes it.
    sealed class ChannelRig
    {
        sealed class Body
        {
            internal Transform At;
            internal ChannelPlan.Joint[] Joints;
            internal int[] Channels;
            internal bool Moved=true;
        }

        internal readonly ChannelPlan Plan;
        internal readonly Transform Root;
        readonly Dictionary<string,Body> bodies=new();
        readonly Body[] all;
        readonly Dictionary<string,int> index=new();
        readonly float[] values;
        // The bodies that a channel moves.
        readonly Body[][] moves;
        ChannelPlan.Order order;
        int step;

        internal ChannelRig(Transform root,ChannelPlan plan)
        {
            Root=root;
            Plan=plan;
            values=new float[plan.channels.Length];
            for(int i=0;i<values.Length;i++)
            {
                index.Add(plan.channels[i].name,i);
                values[i]=plan.channels[i].work;
            }
            var frame=new GameObject("Bodies").transform;
            frame.SetParent(root,false);
            // Parents may stand after their children in the table.
            Body Add(ChannelPlan.Motion motion)
            {
                if(bodies.TryGetValue(motion.name,out var known)) return known;
                var parent=motion.parent=="" ? frame : Add(Array.Find(plan.motion,m=>m.name==motion.parent) ??
                    throw new System.IO.InvalidDataException("The plan has no body "+motion.parent)).At;
                var body=new Body { At=new GameObject(motion.name).transform, Joints=motion.joints, Channels=Array.ConvertAll(motion.joints,j=>Channel(j.channel)) };
                body.At.SetParent(parent,false);
                bodies.Add(motion.name,body);
                return body;
            }
            foreach(var motion in plan.motion) Add(motion);
            all=new Body[bodies.Count];
            bodies.Values.CopyTo(all,0);
            moves=new Body[values.Length][];
            for(int i=0;i<values.Length;i++) moves[i]=Array.FindAll(all,b=>Array.IndexOf(b.Channels,i)>=0);
            Pose();
        }

        int Channel(string name) => index.TryGetValue(name,out int i) ? i : throw new ArgumentException("The plan has no channel "+name);
        internal Transform At(string body) => body=="" ? Root : bodies.TryGetValue(body,out var found) ? found.At : null;
        internal bool Working => order!=null;
        // Rises whenever something moved, for those who draw what hangs between bodies.
        internal int Revision {get;private set;}

        // Channels out of their run stop at its end.
        internal float this[string channel]
        {
            get => values[Channel(channel)];
            set => Move(Channel(channel),value);
        }

        // Moves a channel on its way to a goal. A hold that forbids the goal keeps it where it is.
        internal bool Send(string channel,float goal,float value)
        {
            if(Refusal(channel,goal)!=null) return false;
            this[channel]=value;
            Pose();
            return true;
        }

        void Move(int i,float value)
        {
            if(!float.IsFinite(value)) throw new ArgumentException($"Channel {Plan.channels[i].name} at {value}");
            value=Mathf.Clamp(value,Plan.channels[i].min,Plan.channels[i].max);
            if(values[i]==value) return;
            values[i]=value;
            foreach(var body in moves[i]) body.Moved=true;
        }

        internal void Set(string state)
        {
            var found=Array.Find(Plan.states,s=>s.name==state) ?? throw new ArgumentException("The plan has no state "+state);
            order=null;
            for(int i=0;i<values.Length;i++) Move(i,found.values[i]);
            Pose();
        }

        // Applies the channels. Bodies whose channels stand still cost nothing.
        internal void Pose()
        {
            bool any=false;
            foreach(var body in all)
            {
                if(!body.Moved) continue;
                body.Moved=false;
                any=true;
                var at=Vector3.zero;
                var turn=Quaternion.identity;
                var size=Vector3.one;
                for(int i=0;i<body.Joints.Length;i++)
                {
                    var j=body.Joints[i];
                    float v=Mathf.Lerp(j.least,j.most,Mathf.InverseLerp(j.a,j.b,values[body.Channels[i]]));
                    if(j.kind=="slide") at+=turn*(j.axis*v);
                    else if(j.kind=="turn")
                    {
                        var by=Quaternion.AngleAxis(v,j.axis);
                        at+=turn*(j.pivot-by*j.pivot);
                        turn*=by;
                    }
                    else
                    {
                        // A curtain rolls up toward its fixed edge. It has no other joint.
                        size=Vector3.one-(1-v)*j.axis;
                        at+=(1-v)*Vector3.Scale(j.axis,j.pivot);
                    }
                }
                body.At.SetLocalPositionAndRotation(at,turn);
                body.At.localScale=size;
            }
            if(any) Revision++;
        }

        // Moves a frame that carries bodies, on top of what their channels do.
        internal void Place(Transform frame,Vector3 at,Quaternion turn)
        {
            // Exact, since == takes a turn of a few milliradians for none.
            if(frame.localPosition.Equals(at) && frame.localRotation.Equals(turn)) return;
            frame.SetLocalPositionAndRotation(at,turn);
            Revision++;
        }

        // Null when a channel may go there now, else what stands in its way.
        internal string Refusal(string channel,float to)
        {
            foreach(var hold in Plan.holds)
            {
                if(hold.channel!=channel || to<hold.from || to>hold.to) continue;
                float now=values[Channel(hold.needs)];
                if(hold.min<=hold.max ? now<hold.min || now>hold.max : now<hold.min && now>hold.max) return hold.needs;
            }
            return null;
        }

        // Runs one of the orders of the table from its first step.
        internal void Begin(string name)
        {
            order=Array.Find(Plan.orders,o=>o.name==name) ?? throw new ArgumentException("The plan has no order "+name);
            step=0;
        }

        // Moves toward the current step. A channel that a hold refuses waits, so an order that is given at the
        // wrong moment stops instead of driving one part into another.
        internal void Tick(float dt)
        {
            if(order!=null)
            {
                bool done=true;
                foreach(var goal in order.steps[step].set)
                {
                    int i=Channel(goal.channel);
                    if(values[i]==goal.to) continue;
                    done=false;
                    if(Refusal(goal.channel,goal.to)==null) Move(i,Mathf.MoveTowards(values[i],goal.to,Plan.channels[i].speed*dt));
                }
                if(done && ++step==order.steps.Length) order=null;
            }
            Pose();
        }
    }
}
