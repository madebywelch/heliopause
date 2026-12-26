using UnityEngine;

namespace Heliopause
{
    // The accommodation narrows into the bridge at the bow and the machinery
    // passage at the stern. Outboard shoulders carry engines, not cabin air.
    static class KestrelLiner
    {
        // Sounder's load-bearing bay walls are bare gunmetal through
        // waist height. Do not apply that finish rule to cabin fittings.
        internal static bool Plating(KestrelModel.Part part) =>
            part.Material is "K / ablation shield" or "K / opaline titanium" or "K / deep ocean enamel"
                or "K / burnished petrol" or "K / ceramic hatches" or "K / hairline" ||
            part.Material is ("K / gunmetal" or "K / seam stainless") &&
                part.Name.StartsWith("Topsides / Sounder / ",System.StringComparison.Ordinal);

        internal static Vector3 Inside(Vector3 p,bool hatch=false) => Inside(p,hatch,Sounder.Active);

        internal static Vector3 Inside(Vector3 p,bool hatch,bool sounder)
        {
            if(sounder && p.z < -9.35f)
                return new Vector3(Mathf.Clamp(p.x,-2.18f,2.18f),Mathf.Clamp(p.y,.02f,2.65f),
                    Mathf.Max(p.z,-17.30f));
            if(hatch) return new Vector3(2.61f,p.y,p.z);
            float z=Mathf.Clamp(p.z,-9.85f,11.93f);
            float bow=Mathf.InverseLerp(4,12,z);
            float stern=Mathf.InverseLerp(-5.3f,-8,z);
            float width=3.63f-1.79f*bow*bow-1.55f*stern;
            float starboard=z is >-5.37f and <-2.86f?2.60f:width;
            float ceiling=Mathf.Lerp(2.06f,2.66f,Mathf.InverseLerp(-1.5f,1,z));
            ceiling-=.97f*bow+.51f*Mathf.InverseLerp(1,3.5f,Mathf.Abs(p.x))*(1-bow);
            return new Vector3(Mathf.Clamp(p.x,-width,starboard),Mathf.Clamp(p.y,.02f,ceiling),z);
        }

        internal static bool Loads(Vector3 p,Vector3 inward) => Loads(p,inward,Sounder.Active);

        internal static bool Loads(Vector3 p,Vector3 inward,bool sounder)
        {
            if(sounder && p.z < -9.35f)
            {
                if(p.z < -17.7f || Mathf.Abs(p.x)>2.66f) return false;
            }
            else if(p.z < -10.18f || p.z < -5.3f && Mathf.Abs(p.x)>3.65f || p.z>12.7f && p.y>.22f) return false;
            return Vector3.Dot(inward,(Inside(p,false,sounder)-p).normalized)>.4f;
        }

        internal static float Clearance(Vector3 p,bool sounder)
        {
            float clearance=(p-Inside(p,false,sounder)).magnitude-.08f;
            if(p.x>2.57f && p.z is >-5.33f and <-2.87f && p.y>-.20f) return 0;
            // Leave a continuous joint beside each long edge of the glazing.
            if(p.z>1.27f)
            {
                float sill=Mathf.Lerp(.84f,.17f,Mathf.InverseLerp(1.28f,3.5f,p.z));
                float top=Mathf.Lerp(2.19f,1.61f,Mathf.InverseLerp(7.4f,13,p.z));
                float beam=3.98f-1.95f*Mathf.Pow(Mathf.InverseLerp(1,12.25f,p.z),1.85f);
                float rim=Mathf.Max(beam-.26f-Mathf.Abs(p.x),Mathf.Max(sill-p.y,p.y-top));
                clearance=Mathf.Min(clearance,Mathf.Max(0,rim));
            }
            return clearance;
        }

        internal static bool SternSeal(Vector3 point,Vector3 inward,float speed,out Vector3 seal)
        {
            seal=default;
            if(point.z is >-17.55f or <-17.95f || inward.z<.65f || speed*inward.z<16) return false;
            var rim=point+inward*((-17.596f-point.z)/inward.z);
            // The compression strips on the two jambs are 54 mm wide.
            if(rim.y is <.057f or >2.563f || Mathf.Abs(Mathf.Abs(rim.x)-1.927f)>.04f) return false;
            seal=rim;
            return true;
        }

        // Measured against the pressure collar's 14 mm lip, behind the
        // recessed starboard boarding aperture.
        internal static bool Seal(Vector3 point,Vector3 inward,float speed,out Vector3 seal)
        {
            seal=default;
            if(point.x<2.68f || point.x>4.42f || inward.x>-.65f || -inward.x*speed<16) return false;
            var rim=point+inward*((2.749f-point.x)/inward.x);
            var offset=new Vector2(rim.z+4.1f,rim.y-1.0215f);
            var core=new Vector2(Mathf.Clamp(offset.x,-.77f,.77f),Mathf.Clamp(offset.y,-.8905f,.8905f));
            if(Mathf.Abs((offset-core).magnitude-.147f)>.035f) return false;
            seal=rim;
            return true;
        }
    }
}
