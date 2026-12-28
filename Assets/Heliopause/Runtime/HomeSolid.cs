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
        readonly HashSet<Collider> sails=new();
        internal bool Sail(Collider shape) => sails.Contains(shape);

        void Firm(View v,Mover m)
        {
            bool face=m.Part==Part.SolarFace;
            if(!m.Solid)
            {
                var body=new GameObject(face?"Solar face":"Turbine rotor");
                body.transform.SetParent(v.Root,false);
                if(face)
                {
                    // Glass, frame and the tube behind them.
                    var box=body.AddComponent<BoxCollider>();
                    box.center=new Vector3(0,0,.045f);
                    box.size=new Vector3(2.5f,1.8f,.16f);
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
