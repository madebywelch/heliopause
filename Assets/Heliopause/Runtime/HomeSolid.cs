using System.Collections.Generic;
using UnityEngine;
using Object=UnityEngine.Object;
using Part=Heliopause.HomeParts.Part;

namespace Heliopause
{
    // What turns in the yard is as solid as what stands there, and where it is
    // drawn: the face of a solar panel and the sweep of a rotor.
    internal sealed partial class HomeField
    {
        // Standing is exactly the set of blocks published to the current collider.
        // A planned panel, an unfolding floor and a missing tile cannot carry a load.
        static bool Panel(in Block b) => b.Fitting==0 && HomeShape.Slot(b.Key)==HomeShape.Floor;
        static bool Over(in Block b,float x,float z) =>
            Mathf.Abs(x-b.Centre.x)<=b.Half.x+.002f && Mathf.Abs(z-b.Centre.z)<=b.Half.z+.002f;

        internal bool DeckFace(Collider shape,Vector3 point)
        {
            foreach(var v in order)
            {
                if(!v.Awake || shape!=v.Shell) continue;
                var local=v.Root.InverseTransformPoint(point);
                foreach(var b in v.Standing)
                    if(Panel(b) && Mathf.Abs(local.y-b.Centre.y-b.Half.y)<.002f && Over(b,local.x,local.z)) return true;
                break;
            }
            return false;
        }

        // A pilot who left a moving ship falls in planet coordinates. Test the
        // downward crossing, so walking underneath never pulls them upstairs.
        internal bool CatchDeck(in Falling from,ref Falling to,out float level)
        {
            level=float.NegativeInfinity;
            if(to.Height>=from.Height) return false;
            foreach(var v in order)
            {
                if(!v.Awake || v.Standing.Count==0) continue;
                var a=v.Site.Local(from.East,from.North);
                var b=v.Site.Local(to.East,to.North);
                foreach(var block in v.Standing)
                {
                    if(!Panel(block)) continue;
                    float y=v.Site.Anchor.Level+block.Centre.y+block.Half.y;
                    if(y<=level || y>from.Height || y<to.Height) continue;
                    var p=Vector2.Lerp(a,b,(from.Height-y)/(from.Height-to.Height));
                    if(Over(block,p.x,p.y)) level=y;
                }
            }
            if(!float.IsFinite(level)) return false;
            // At speed the end of the step can already be beyond the far edge.
            float t=(from.Height-level)/(from.Height-to.Height);
            to.East=from.East+(to.East-from.East)*t;
            to.North=from.North+(to.North-from.North)*t;
            return true;
        }

        readonly HashSet<Collider> sails=new();
        internal bool Sail(Collider shape) => sails.Contains(shape);

        void Firm(View v,Mover m)
        {
            bool array=m.Part==Part.ArrayBase, face=array || m.Part==Part.SolarFace;
            if(!m.Solid)
            {
                var body=new GameObject(face?"Solar face":"Turbine rotor");
                body.transform.SetParent(v.Root,false);
                if(face)
                {
                    // Glass, frame and the tube behind them.
                    var box=body.AddComponent<BoxCollider>();
                    box.center=new Vector3(0,0,array?.72f:.045f);
                    box.size=array?new Vector3(12.65f,7.38f,.16f):new Vector3(2.5f,1.8f,.16f);
                    m.Solid=box;
                    sails.Add(box);
                }
                else
                {
                    var sweep=body.AddComponent<CapsuleCollider>();
                    sweep.center=new Vector3(0,1.25f,0);
                    (sweep.radius,sweep.height)=(.9f,2.6f);
                    m.Solid=sweep;
                }
            }
            if(array) m.Solid.enabled=m.Open==1;
            var turn=face?Quaternion.Euler(0,m.Angle,0)*Quaternion.Euler(-m.Tilt,0,0):Quaternion.identity;
            var at=m.Solid.transform;
            if(at.localPosition!=m.At || Quaternion.Angle(at.localRotation,turn)>.05f) at.SetLocalPositionAndRotation(m.At,turn);
        }

        // Always true, so that a list can let go of it in one step.
        bool Thin(Mover m)
        {
            sails.Remove(m.Solid);
            if(m.Solid) Object.Destroy(m.Solid.gameObject);
            return true;
        }
    }
}
