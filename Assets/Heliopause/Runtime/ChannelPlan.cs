using System;
using UnityEngine;

namespace Heliopause
{
    // The numbers that the table.py of a ship writes beside its model, for hulls whose parts are driven by named
    // channels and have to wait for each other. Field names are those of the file, and those of ShipPlan where a
    // hull with a plan already has them. Metres, kilograms and degrees in ship axes. Every mesh lies as the
    // channels have it in `work`.
    [Serializable]
    class ChannelPlan
    {
        // What one channel does to a body: over the run from a to b it slides, turns or squeezes it from
        // `least` to `most`. A body applies its joints in order and starts from the pose of its parent.
        [Serializable] internal sealed class Joint
        {
            public string kind,channel;
            public Vector3 axis,pivot;
            public float a,b,least,most;
        }
        [Serializable] internal sealed class Motion { public string name,parent; public Joint[] joints; }
        // Speed is per second, in the unit of the channel.
        [Serializable] internal sealed class Channel { public string name,unit; public float min,max,work,speed; }
        [Serializable] internal sealed class State { public string name; public float[] values; }
        [Serializable] internal sealed class Goal { public string channel; public float to; }
        // One step of an order. Its channels run together, and the next step waits for all of them.
        [Serializable] internal sealed class Step { public Goal[] set; }
        [Serializable] internal sealed class Order { public string name; public Step[] steps; }
        // A channel may only be sent to a place between from and to while another stands between min and max, or
        // outside the two when min is the greater one.
        [Serializable] internal sealed class Hold { public string channel,needs; public float from,to,min,max; }

        // A box, or a capsule whose size is its radius, height and radius. A guard is not drawn.
        [Serializable] internal sealed class Solid
        {
            public string name,shape,body,use,room;
            public Vector3 center,size;
            public Quaternion rotation;
        }
        [Serializable] internal sealed class Box { public Vector3 center,size; internal bool Holds(Vector3 p) => new Bounds(center,size).Contains(p); }
        // Path is the group of the model that draws the room. Slot is its place in ShipAir, empty when it has no air.
        [Serializable] internal sealed class Room { public string name,path,slot; public float freeVolume; public Box[] boxes; }
        [Serializable] internal sealed class Opening { public string name,body,channel,roomA,roomB; public Vector3 center,size,normal; public Vector3[] controls; }
        [Serializable] internal sealed class Lamp
        {
            public string kind,label,body,room,circuit;
            public Vector3 position,direction;
            public float cone,radius,kilolumen,width,height;
            public Color color;
        }
        [Serializable] internal sealed class Screen { public string name,page,body; public Vector3 center,right,up,normal; public float width,height; }
        [Serializable] internal sealed class Seat { public string name,body; public Vector3 position,eye,exit; public float yaw; }
        [Serializable] internal sealed class Leg { public string name,piston,foot; public Vector3 sole,socket,ankle; public float footRadius,unloadedTravel,bumpTravel,reach,retract,tilt,loadEmpty,loadFull; }
        // Slack is how far the level strays from the drawing, in metres. A whole level replaces the ship at once.
        [Serializable] internal sealed class Level { public string asset; public float slack; public bool whole; public int triangles,batches; }

        public Motion[] motion;
        public Channel[] channels;
        public State[] states;
        public Order[] orders;
        public Hold[] holds;
        public Solid[] colliders,sweep,underside;
        public Room[] rooms;
        public Opening[] openings;
        public Lamp[] lamps;
        public Screen[] screens;
        public Seat[] seats;
        public Leg[] legs;
        public Level[] levels;
        public Vector3 spawn,beside;
        // Places for things on an open shelf, each the middle of what it stands on.
        public Vector3[] shelf;

        // The tables never change while the game runs.
        [Unity.Scripting.LifecycleManagement.NoAutoStaticsCleanup]
        static readonly System.Collections.Generic.Dictionary<string,ChannelPlan> known=new();

        internal static T Load<T>(string name) where T:ChannelPlan
        {
            if(known.TryGetValue(name,out var found)) return (T)found;
            var text=Resources.Load<TextAsset>(name);
            if(!text) throw new System.IO.FileNotFoundException($"Missing Resources/{name}.json. Run the export.py of the ship");
            var plan=JsonUtility.FromJson<T>(text.text);
            Resources.UnloadAsset(text);
            if(plan.motion is not {Length:>0} || plan.channels is not {Length:>0} || plan.colliders is not {Length:>0} || plan.levels is not {Length:>0})
                throw new System.IO.InvalidDataException($"{name}.json has no motion, solids or levels");
            known.Add(name,plan);
            return plan;
        }
    }
}
