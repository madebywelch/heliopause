using UnityEngine;

namespace Heliopause
{
    public sealed class HullDamage : MonoBehaviour
    {
        public DentableHull skin;
        public AudioSource impact;
        public float Integrity { get; private set; } = 100;
        public bool CanSeal => Integrity>0 && Fault.Length==0;
        public string Fault { get; private set; } = "";
        public float Shock { get; private set; }
        float gasket, glazing;

        public void Strike(Vector3 point, Vector3 normal, float speed)
        {
            if (!float.IsFinite(speed) || speed<2 || Integrity<=0) return;
            float force = Mathf.Clamp01((speed*speed-4)/96);
            Integrity=Mathf.Max(0,Integrity-45*force);
            Shock=force;
            impact.PlayOneShot(impact.clip,.28f+.68f*force);
            skin.Dent(point,normal,force);
            bool front=point.z>4.55f && point.y>.46f;
            bool side=point.x>1.4f && point.z> -2.27f && point.z<.65f;
            if (point.x>1.4f && Mathf.Abs(point.z+3.32f)<.94f)
            {
                gasket+=force;
                if (gasket>.48f) Fault="Hatch gasket ruptured";
            }
            if (front || side)
            {
                glazing+=force*(front && point.z>6.4f?.7f:1);
                if (glazing>.45f) Fault=front ? "Windscreen seal failed" : "Observation seal failed";
                Shader.SetGlobalVector("_Fracture",new Vector4(point.x,point.y,point.z,Mathf.Clamp01(glazing)));
            }
            if (Integrity<=0) Fault="Pressure hull lost";
        }

        public void Service()
        {
            skin.RestoreHull();
            Integrity=100;
            Fault="";
            gasket=glazing=Shock=0;
            Shader.SetGlobalVector("_Fracture",Vector4.zero);
        }

        void Update() => Shock=Mathf.MoveTowards(Shock,0,Time.deltaTime*1.8f);
        void OnDisable() => Shader.SetGlobalVector("_Fracture",Vector4.zero);
    }
}
