using System;
using UnityEngine;

namespace Heliopause
{
    // What the table of the Turnstone has beside every other ship with channels: the drums, the pipe and the tanks.
    [Serializable]
    sealed class TurnstonePlan : ChannelPlan
    {
        // Where the pipes of one drum stand, in the order it fills, and where its arm holds one.
        [Serializable] internal sealed class Drum { public string body,hand; public Vector3[] places; public Vector3 head,grip,mast; public int side; }
        [Serializable] internal sealed class Pipe { public float length,radius,kg,headKg,tip; public int count; public Vector3 well; }
        [Serializable] internal sealed class Tanks { public float low,high,m3,kg; }

        public Drum[] drums;
        public Pipe pipe;
        public Tanks tanks;

        internal static TurnstonePlan Load()
        {
            var plan=Load<TurnstonePlan>("TurnstonePlan");
            // The obsolete stair must never hold the crew door shut on a ladder ship.
            if(Array.Exists(plan.holds,h=>h.channel=="stair" || h.needs=="stair"))
                plan.holds=Array.FindAll(plan.holds,h=>h.channel!="stair" && h.needs!="stair");
            return plan;
        }
    }
}
