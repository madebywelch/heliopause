using UnityEngine;
using UnityEngine.Rendering;

namespace Heliopause
{
    // A through-hole has two mouths. The outer one follows the contact on
    // the crushed skin. Inside, gas crosses the liner at the same station.
    sealed class PressureVent
    {
        readonly HullDamage damage;
        readonly Mesh volume;
        readonly Material mist;
        readonly RenderParams draw;
        // How far foam has closed the hole that is being drawn.
        float choke;
        static readonly int Vent = Shader.PropertyToID("_Vent");
        static readonly int Earth = Shader.PropertyToID("_VentEarth");
        static readonly int Frost = Shader.PropertyToID("_VentFrost");
        static readonly int Long = Shader.PropertyToID("_VentLong");

        public PressureVent(HullDamage hull)
        {
            damage = hull;
            var shader = Resources.Load<Shader>("PressureVent");
            if (!shader)
            {
                Debug.LogError("Missing pressure vent shader", hull);
                return;
            }
            mist = new Material(shader);
            volume = CoreUtils.CreateCubeMesh(new Vector3(-1,-1,-.24f),Vector3.one);
            draw = new RenderParams(mist) { matProps = new MaterialPropertyBlock(),
                shadowCastingMode = ShadowCastingMode.Off, receiveShadows = false, lightProbeUsage = LightProbeUsage.Off };
        }

        public void Draw()
        {
            if (!mist || !damage || damage.Debris || damage.LeakCount == 0 || !damage.LocalHull) return;
            for (int i=0; i<damage.LeakCount; i++)
            {
                var leak = damage.Leaks[i];
                // Outside there is on both faces of an open door.
                if (damage.Carried(leak) != Vector3.zero) continue;
                float gain = damage.VentFlow(leak,out float delta);
                float flow = Mathf.Sign(delta), rime = Rime(delta,damage.Outside);
                bool glass = leak.Pane != HullDamage.Pane.None;
                if (glass && gain < .001f) continue;
                var mouth = damage.MouthOf(leak);
                choke = mouth?.Choke ?? 0;
                // Foam in one half of a tear leaves the other half blowing.
                var open = choke > 0 ? mouth.Leaking : Vector3.zero;
                float strength = gain * Mathf.Clamp01(leak.Rate/18) * (1-choke*choke*choke);
                Mouth(leak.Point+open,-leak.Normal,1.17f,strength,flow,leak,rime);
                var inside = glass ? leak.Point : Liner(damage.ObservedHull,leak.Point,leak.Hatch,damage.skin.Plating);
                var axis = glass ? leak.Normal : (inside-leak.Point).normalized;
                if (axis.sqrMagnitude < .001f) axis = leak.Normal;
                if (mouth?.Front == true) inside = mouth.Inner;
                Mouth(inside+open,axis,.86f,strength,-flow,leak,rime,damage.EarthAt(leak));
            }
            choke = 0;
        }

        // Moist air that rushes out into thin air freezes on the edge it passes.
        // On the ground, and once the room is empty, the metal is bare.
        static float Rime(float delta,float outside) => Mathf.InverseLerp(25,4,outside)*Mathf.Clamp01(delta/30);

        internal void DrawOutside(Transform deck,HullDamage.Opening hole,float delta,float outside)
        {
            if(!mist) return;
            float gain=HullDamage.Gain(hole,delta);
            if(gain<.001f) return;
            Mouth(deck.TransformPoint(hole.Point),-deck.TransformDirection(hole.Normal),1.17f,
                gain*Mathf.Clamp01(hole.Rate/18),Mathf.Sign(delta),hole,Rime(delta,outside));
        }

        // Dimensions match the pressure deck, engineering bay and console
        // surfaces in Shipyard.Collision. Never project onto the windscreen.
        internal static Vector3 Liner(ShipType ship,Vector3 point,bool hatch,HullPlating plating)
        {
            // A blow bends the lining of the room inward, and the leak moves with it.
            if(ship.Walls is HullWalls walls)
            {
                if(!hatch && walls.OnLeaf(point)) return walls.LeafInside(point);
                var at=walls.Inside(point,hatch);
                return at+(plating?.Buckled(at) ?? Vector3.zero);
            }
            if (hatch) return new Vector3(1.76f,point.y,point.z);
            bool bay = point.z < -4.5f;
            float width = bay ? .95f : 1.62f;
            float y = Mathf.Clamp(point.y,bay ? .028f : .012f,bay ? 2 : 2.26f);
            float z = Mathf.Clamp(point.z,bay ? -5.82f : -4.2f,bay ? -4.6f : 3.45f);
            if (point.z > 3.45f && point.y < 1.1f) z = 3;
            return new Vector3(Mathf.Clamp(point.x,-width,width),y,z);
        }

        void Mouth(Vector3 point,Vector3 axis,float length,float strength,float flow,in HullDamage.Opening hole,float rime,Color earth=default)
        {
            var up = Vector3.ProjectOnPlane(hole.Gash.Along,axis);
            // A tear blows along the whole of its length.
            float more = Mathf.Max(0,up.magnitude-hole.Gash.Wide);
            if (up.sqrMagnitude < 1e-8f) up = Mathf.Abs(axis.y) > .93f ? Vector3.forward : Vector3.up;
            var pose = Matrix4x4.TRS(point,Quaternion.LookRotation(axis,up),new Vector3(.23f,.23f+more,length));
            // A negative radius marks glass, which leaves no opaque depth.
            float gap=hole.Gash.Wide/.23f;
            if(hole.Pane!=HullDamage.Pane.None)
                gap=hole.Gash.Any ? -gap : -(.03f+.095f*hole.Size)/.23f;
            draw.matProps.SetVector(Vent,new Vector4(strength,flow,gap,choke));
            draw.matProps.SetFloat(Frost,rime);
            draw.matProps.SetFloat(Long,more/(.23f+more));
            draw.matProps.SetVector(Earth,earth);
            Graphics.RenderMesh(draw,volume,0,pose);
        }

        public void Dispose()
        {
            if (volume) Object.Destroy(volume);
            if (mist) Object.Destroy(mist);
        }
    }
}
