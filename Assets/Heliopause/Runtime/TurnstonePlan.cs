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
        [Serializable] internal sealed class Tanks { public float m3,kg; }

        public Drum[] drums;
        public Pipe pipe;
        public Tanks tanks;

        internal static bool MastBody(string name) => name is "Tower" or "Ram starboard" or "Ram port" or "Ram rod starboard" or "Ram rod port";

        internal static float Raised(CrewSession crew,CrewPilot pilot) => pilot.Hull==ShipType.Turnstone ?
            WellMotion.Tower(crew?.Get<CrewWells>()?.See(pilot.Peer).Clock??0) : 0;

        // The sweep is exported folded. Undo the hinge rotation for just the
        // moving sections. The shared plan must stay folded for other pilots.
        internal readonly struct Mast
        {
            readonly Vector3 pivot;
            readonly int beam,crown;
            internal readonly Quaternion Turn;

            internal Mast(float raised)
            {
                var plan=ShipPlan.Load(ShipType.Turnstone.Plan);
                var hinge=plan.Find(plan.bodies,b=>b.name=="Tower","Tower");
                pivot=hinge.pivot;
                Turn=Quaternion.AngleAxis(-hinge.max*raised,hinge.axis);
                beam=Array.FindIndex(plan.sweep,s=>s.name=="Mast");
                crown=Array.FindIndex(plan.sweep,s=>s.name=="Mast crown");
                if(beam<0 || crown<0) throw new System.IO.InvalidDataException("Turnstone sweep lacks mast or crown");
            }

            internal bool Moves(int i) => i==beam || i==crown;
            internal Vector3 Center(Vector3 folded) => pivot+Turn*(folded-pivot);

            // Crew contact tests use deck-aligned boxes. Split the long beam
            // while it swings so a ship can pass under the raised end.
            internal const int Sections=10;
            internal void Place(Bounds[] source,Span<Bounds> target)
            {
                var up=Turn*Vector3.up;
                float c=Mathf.Abs(up.y),s=Mathf.Abs(up.z);
                int next=0;
                for(int i=0;i<source.Length;i++)
                {
                    var box=source[i];
                    if(!Moves(i)) { target[next++]=box; continue; }
                    int count=i==beam ? Sections : 1;
                    float length=box.size.z/count;
                    var size=new Vector3(box.size.x,c*box.size.y+s*length,s*box.size.y+c*length);
                    for(int j=0;j<count;j++)
                    {
                        var at=box.center+Vector3.forward*((j+.5f)*length-box.extents.z);
                        target[next++]=new(Center(at),size);
                    }
                }
            }
        }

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
