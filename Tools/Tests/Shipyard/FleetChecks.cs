#if UNITY_EDITOR
using System.Linq;
using UnityEngine;

namespace Heliopause
{
    public static partial class KestrelChecks
    {
        static partial void CheckType(KestrelModel ship)
        {
            var type=ship.Type;
            var ids=ShipType.All.ToArray().Select(t=>t.Id).ToArray();
            Require(ids.SequenceEqual(new[]{0,1,3,4,5,6}) && ShipType.Surveyor.Id==0 && ShipType.Kestrel.Id==1 &&
                ShipType.Dray.Id==3 && ShipType.Turnstone.Id==4 && ShipType.Heron.Id==5 && ShipType.Swift.Id==6,"ship numbers are unique and never change");
            foreach(var t in ShipType.All) Require(ShipType.Find(t.Id)==t && ShipType.Named(t.Name)==t,t+" found by number and name");
            Require(ShipType.Find(ids.Max()+1)==null && ShipType.Find(-1)==null && ShipType.Named("Unknown")==null &&
                ShipType.Named(null)==null,"an unknown ship is no ship");
            Require(type==Fleet.Active && ship.name==type.Name,type+" matches the active ship");

            // Sizes are for people to read, so they are rounded to 0.1 m.
            var hull=ship.Parts.Where(p=>!p.Path.EndsWith("/Boarding",System.StringComparison.Ordinal)).ToArray();
            var box=hull[0].Bounds;
            foreach(var part in hull) box.Encapsulate(part.Bounds);
            var size=new Vector3(box.size.x,box.max.y-LandingGear.Feet[0].y,box.size.z);
            Require(Mathf.Abs(size.x-type.Size.x)<.06f && Mathf.Abs(size.y-type.Size.y)<.06f && Mathf.Abs(size.z-type.Size.z)<.06f,
                $"{type} size is {size:F2} in the model and {type.Size:F2} in its description");

            // The sweeps skip whatever is farther away than this.
            foreach(var b in type.Form.Hull.Concat(type.Form.Fairings))
            {
                var far=Vector3.Max(b.max,-b.min);
                Require(far.magnitude<type.Reach && type.Reach<=KestrelHull.FreightRadius,$"{type} reaches past {type.Reach} m at {b}");
            }

            // Remote ships, landing sites and dust all still use Kestrel's legs.
            for(int i=0;i<4;i++)
                Require(type.Legs[i].Sole==ShipType.Kestrel.Legs[i].Sole && type.Legs[i].Socket==ShipType.Kestrel.Legs[i].Socket,
                    type+" stands on legs that KestrelGear can draw");
            // A visitor keeps their own forward cabin on screen.
            Require(type.Deck==ShipType.Kestrel.Deck,type+" shares the forward cabin that boarding relies on");
            Debug.Log($"PASS {type} description, hull {size.x:F2} by {size.y:F2} by {size.z:F2} m");
        }
    }
}
#endif
