using System;
using UnityEditor;
using UnityEngine;
using Object = UnityEngine.Object;

namespace Heliopause
{
    public static class FlightChecks
    {
        static void Check(bool pass,string failure)
        {
            if (!pass) throw new InvalidOperationException(failure);
        }

        [MenuItem("Heliopause/Validate vessel")]
        public static void Validate()
        {
            var path=new Orbit();
            double speed=path.Speed;
            Check(!path.Burn(-1000) && !path.Burn(1000) && !path.Burn(double.NaN),"Unsafe burn accepted");
            Check(path.Speed==speed,"Rejected burn changed velocity");
            path.Advance(10000);
            Check(Math.Abs(path.Altitude-145000)<1,"Circular orbit drifted by over one metre");
            Check(path.Burn(12,.12),"Safe burn rejected");
            var (low,high)=path.Apsides();
            Check(low<path.Altitude && high>path.Altitude,"Burn did not change the orbit");

            var a=new Squall();
            var b=new Squall();
            for (var i=0;i<600;i++) { a.Tick(1f/60,.19f); b.Tick(1f/60,.19f); }
            Check(a.Wind==b.Wind && a.Offset==b.Offset && a.Offset.x<0,"Wind and drift diverged");
            a.Tick(.25f,1);
            Check(a.Wind==Vector3.zero,"Wind reached orbit");

            float previous=0;
            for (int i=0;i<=300;i++)
            {
                Vector3 travel=Expedition.HatchTravel(i/300f);
                Check(travel.x==0 && travel.y==0 && travel.z<=previous,"Hatch left its pocket");
                previous=travel.z;
            }
            Check(Mathf.Approximately(previous,-1.29f),"Incorrect hatch travel");

            var e=Object.FindAnyObjectByType<Expedition>();
            Check(e && e.systems && e.avionics && e.joinery && e.weather && e.damage,"Missing vessel systems");
            Check((Physics.DefaultRaycastLayers & (1 << e.gameObject.layer))==0,"Player blocks interaction rays");
            Check(!GameObject.Find("Thermostat") && !e.joinery.GetComponentInChildren<TextMesh>(),"Legacy wall controls or text present");
            Check(new SerializedObject(e.joinery).FindProperty("leaves").arraySize==49,"Missing movable cabin panels");
            Check(new SerializedObject(e.avionics).FindProperty("typeface").objectReferenceValue,"Missing instrument font");
            Check(!ShaderUtil.ShaderHasError(Shader.Find("Heliopause/Instrument")),"Instrument shader failed");
            if (!Application.isPlaying)
                Check(Mathf.Approximately(e.systems.Fahrenheit,66.2f),"Unexpected initial cabin temperature");
            var deck=GameObject.Find("Tide pools").GetComponent<MeshCollider>();
            Physics.SyncTransforms();
            foreach (string name in new[]{"GearFLFoot","GearFRFoot","GearRLFoot","GearRRFoot"})
            {
                var bnd=GameObject.Find(name).GetComponent<Renderer>().bounds;
                Check(deck.Raycast(new Ray(bnd.center+Vector3.up,Vector3.down),out var hit,3)
                    && Mathf.Abs(bnd.min.y-hit.point.y)<.001f,name+" lost contact with the shelf");
            }
        }

        // Exercise actual panel hit testing at the pilot's eye position. Restore every circuit.
        public static void ValidateHelm(Expedition e)
        {
            Check(e.Seat==Expedition.Station.Helm && e.systems.IsOn("Instruments"),"Sit at a powered helm first");
            Check(e.systems.Target(new(.13f,1.63f,1.48f),Quaternion.Euler(5,0,0)*Vector3.forward)==null,
                "Instrument lighting blocks the helm seat");
            Vector3 eye=e.eyes.transform.position;
            var screen=e.avionics.transform.Find("MFD 2");
            string Hit(Transform face,float x,float y,bool click) =>
                e.avionics.PointAt(eye,(face.TransformPoint(x,y,0)-eye).normalized,click);
            string[] names={"Cabin","Galley","Reading","Chart","Heater","Ventilation","Deck","Washroom","Porch","Landing"};
            for(int i=0;i<names.Length;i++)
            {
                string circuit=names[i];
                float x=i<5?-.115f:.115f, y=.038f-i%5*.039f;
                bool before=e.systems.IsOn(circuit);
                Check(Hit(screen,x,y,false)==circuit,"Wrong target on "+circuit);
                try
                {
                    Hit(screen,x,y,true);
                    Check(e.systems.IsOn(circuit)!=before,circuit+" failed to switch");
                }
                finally
                {
                    if(e.systems.IsOn(circuit)!=before) e.systems.Toggle(circuit);
                }
            }
            var seen=new System.Collections.Generic.HashSet<string>();
            for(int i=0;i<3;i++)
            {
                var rail=e.avionics.transform.Find("Controls "+i);
                for(int j=0;j<6;j++)
                {
                    string action=Hit(rail,(j-2.5f)*.064f,0,false);
                    Check(action!=null && seen.Add(action),"Unbound or duplicated key on rail "+i);
                }
            }
            e.systems.Toggle("Instruments");
            try { Check(Hit(screen,-.115f,.038f,false)==null,"Unpowered display accepted input"); }
            finally { e.systems.Toggle("Instruments"); }
        }
    }
}
