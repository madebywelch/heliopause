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

        internal static Vector3 Inside(Vector3 p,bool hatch,bool freight)
        {
            if(freight && p.z < -9.35f)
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

        internal static bool Loads(Vector3 p,Vector3 inward,bool freight)
        {
            if(freight && p.z < -9.35f)
            {
                if(p.z < -17.7f || Mathf.Abs(p.x)>2.66f) return false;
            }
            else if(p.z < -10.18f || p.z < -5.3f && Mathf.Abs(p.x)>3.65f || p.z>12.7f && p.y>.22f) return false;
            return Vector3.Dot(inward,(Inside(p,false,freight)-p).normalized)>.4f;
        }

        // Outermost linings and trim of the accommodation, measured from the
        // export at every metre from -11: half width of the deck and of the
        // walls, then the height overhead amidships and at the eaves.
        static readonly Vector4[] lining={
            new(.00f,.00f,.00f,.00f),new(2.25f,2.13f,2.10f,1.70f),new(2.25f,2.13f,2.11f,1.71f),new(2.26f,2.10f,2.11f,1.71f),
            new(2.95f,2.10f,2.11f,1.71f),new(3.79f,2.10f,2.11f,1.71f),new(3.96f,3.65f,2.15f,2.15f),new(3.96f,3.65f,2.15f,2.15f),
            new(3.96f,3.65f,2.15f,2.16f),new(3.96f,3.65f,2.15f,2.16f),new(3.96f,3.65f,2.51f,2.41f),new(3.96f,3.49f,2.64f,2.25f),
            new(3.96f,4.15f,2.73f,2.36f),new(3.94f,4.15f,2.80f,2.43f),new(3.94f,4.09f,2.84f,2.47f),new(3.93f,4.02f,2.85f,2.48f),
            new(3.89f,3.95f,2.85f,2.48f),new(3.82f,3.87f,2.83f,2.48f),new(3.72f,3.74f,2.78f,2.38f),new(3.56f,3.57f,2.70f,2.30f),
            new(3.39f,3.40f,2.89f,2.63f),new(3.17f,3.18f,2.85f,2.58f),new(2.89f,2.91f,2.69f,2.35f),new(2.49f,2.54f,2.47f,2.07f),
            new(1.75f,1.96f,2.27f,1.87f),new(.00f,.81f,.21f,.00f)
        };

        static float Lining(Vector3 p)
        {
            float t=Mathf.Clamp(p.z+11,0,lining.Length-1.001f);
            int i=(int)t;
            var at=Vector4.Lerp(lining[i],lining[i+1],t-i);
            float x=Mathf.Abs(p.x),ends=Mathf.Max(0,Mathf.Max(p.z-14,-10.4f-p.z));
            float Gap(float across,float below,float above) => new Vector3(Mathf.Max(0,across),Mathf.Max(0,Mathf.Max(below,above)),ends).magnitude;
            float roof=Mathf.Lerp(at.z,at.w,Mathf.InverseLerp(1.2f,3,x));
            return Mathf.Min(Gap(x-at.x,-.13f-p.y,p.y-.02f),Gap(x-at.y,-p.y,p.y-roof));
        }

        // Room behind a point on the skin before metal would show in the cabin.
        internal static float Clearance(Vector3 p,bool freight) =>
            Mathf.Min(Mathf.Min((p-Inside(p,false,freight)).magnitude-.08f,Lining(p)-.02f),Mathf.Min(Openings(p),freight ? Stern(p) : float.PositiveInfinity));

        // The hold stays open to the very end. Round its mouth the room behind the
        // skin is only what lies beside it, or bent ribs come out over the ramp.
        static float Stern(Vector3 p)
        {
            float beside=Mathf.Max(Mathf.Abs(p.x)-2.18f,Mathf.Max(.02f-p.y,p.y-2.65f));
            return p.z<-17 && beside>0 ? Mathf.Max(0,beside-.04f) : float.PositiveInfinity;
        }

        // Distance to the hatch and the glazing, which hold their shape.
        internal static float Openings(Vector3 p)
        {
            // Distance to the boarding recess, so that a fold runs out into its
            // frame instead of ending in a step.
            float hatch=Mathf.Max(Mathf.Max(2.57f-p.x,-.20f-p.y),Mathf.Max(-5.33f-p.z,p.z+2.87f));
            // Leave a continuous joint beside each long edge of the glazing,
            // which comes to a point aft on each side.
            const float tip=.35f;
            float open=Mathf.Sqrt(Mathf.InverseLerp(tip,1.28f,p.z));
            float sill=Mathf.Lerp(Mathf.Lerp(1.36f,.84f,open),.17f,Mathf.InverseLerp(1.28f,3.5f,p.z));
            float top=Mathf.Lerp(Mathf.Lerp(1.36f,2.19f,open),1.61f,Mathf.InverseLerp(7.4f,13,p.z));
            float beam=3.98f-1.95f*Mathf.Pow(Mathf.InverseLerp(1,12.25f,p.z),1.85f);
            float rim=Mathf.Max(Mathf.Max(beam-.26f-Mathf.Abs(p.x),tip-p.z),Mathf.Max(sill-p.y,p.y-top));
            return Mathf.Max(0,Mathf.Min(hatch,rim));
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
