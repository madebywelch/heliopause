using System;
using System.Globalization;
using UnityEngine;

namespace Heliopause
{
    // Names the last ten things that touched the hull. A pilot who is stopped in
    // the air can then be told by what, from the log or from the record of key U.
    public sealed class HullContacts
    {
        [Serializable]
        public struct Touch
        {
            public string What, World, Time;
            public double East, North;
            // Speed is how fast the hull met the thing, Cover how far around the
            // ship the close ground with its rocks was drawn at that moment.
            public float Ago, Height, Speed, Cover;
        }

        const int Kept=10;
        const float Apart=1, Least=1;
        static readonly int Coverage=Shader.PropertyToID("_GroundCoverage");
        readonly Touch[] touches=new Touch[Kept];
        public int Count { get; private set; }

        // Ago holds the clock until the list is read.
        public Touch[] Latest()
        {
            var list=new Touch[Mathf.Min(Count,Kept)];
            for(int i=0;i<list.Length;i++)
            {
                list[i]=touches[(Count-1-i)%Kept];
                list[i].Ago=Time.time-list[i].Ago;
            }
            return list;
        }

        // The offset is in tangent metres from the deck.
        public void Add(Expedition game,string what,Vector3 offset,float speed)
        {
            // A beached hull rocks against the ground all night.
            if(!(speed>=Least) || !float.IsFinite(speed)) return;
            what=what=="Ocean island" ? "Ground" : what;
            ref var last=ref touches[(Count+Kept-1)%Kept];
            // A skid or a scrape is one contact with many blows.
            if(Count>0 && last.What==what && Time.time-last.Ago<Apart)
            {
                last.Ago=Time.time;
                last.Speed=Mathf.Max(last.Speed,speed);
                return;
            }
            var touch=new Touch
            {
                What=what, World=OceanWorld.Name(OceanWorld.World), Time=DateTime.Now.ToString("HH:mm:ss",CultureInfo.InvariantCulture),
                East=game.Latitude*OceanWorld.Radius+offset.x, North=game.SurfaceAngle*OceanWorld.Radius+offset.z,
                Ago=Time.time, Height=game.Altitude+offset.y, Speed=speed, Cover=Shader.GetGlobalFloat(Coverage)
            };
            touches[Count++%Kept]=touch;
            Debug.Log(FormattableString.Invariant($"Contact with {what} at {speed:F1} m/s, {touch.Time} on {touch.World} at {touch.East:F1}, {touch.North:F1}, {touch.Height:F1} m up, close ground drawn to {touch.Cover:F0} m"));
        }
    }
}
