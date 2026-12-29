using System;
using UnityEngine;

namespace Heliopause
{
    // What the table of the Heron has beside every other ship with channels: the lines, the frame that takes hold
    // of a room, her tilting engines, cameras, and the places for the control panels.
    [Serializable]
    sealed class HeronPlan : ChannelPlan
    {
        // From the trolley down to the hoist block, each end in the frame of its body.
        [Serializable] internal sealed class Line { public Vector3 top,low; public string above,below; public int drum; public float radius; }
        // One engine lifts and pushes. The fore pair may not lean further back than leastInFlight.
        [Serializable] internal sealed class Engine
        {
            public string name,body,bell,channel;
            public Vector3 pivot,axis;
            public float mouth,radius,kN,cant,gimbal,leastInFlight;
            public int partner;
            [NonSerialized] internal Channel shaft;
        }
        [Serializable] internal sealed class Eye { public string name,body; public Vector3 position,direction; }
        // Where the panel that all ships share is to sit, and what it moves: channels, or a lamp circuit.
        [Serializable] internal sealed class Panel { public string name,body; public string[] moves; public Vector3 position,normal; }
        [Serializable] internal sealed class Hoist { public Vector3 roof; public Vector3[] pins; public float[] wide,@long; public float deep,kg,speed,drop,hoverKg,speedInJaws,speedOnLines,windWreck,slings; }

        public Line[] lines;
        public Engine[] engines;
        public Eye[] cameras;
        public Panel[] panels;
        public ShipPlan.Flight stair;
        public Hoist load;

        [NonSerialized] internal float HingeRate,ExtensionRate;

        internal static HeronPlan Load()
        {
            var plan=Load<HeronPlan>("HeronPlan");
            if(plan.engines is not {Length:4} || plan.lines is not {Length:8} || plan.load==null || plan.stair==null)
                throw new System.IO.InvalidDataException("Heron needs four engines, eight lines, a frame and a gangway");
            foreach(var engine in plan.engines)
                engine.shaft??=Array.Find(plan.channels,c=>c.name==engine.channel) ??
                    throw new System.IO.InvalidDataException("Heron has no channel "+engine.channel);
            float Rate(string name)
            {
                var channel=Array.Find(plan.channels,c=>c.name==name);
                return channel is {speed:>0} ? channel.speed : throw new System.IO.InvalidDataException($"Invalid Heron rate for {name}");
            }
            plan.HingeRate=Rate("gangway");
            plan.ExtensionRate=Rate("gangway end");
            return plan;
        }
    }
}
