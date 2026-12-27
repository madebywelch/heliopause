using UnityEngine;
using static UnityEngine.Mathf;

namespace Heliopause
{
    // What water does to a sealed suit and to a vehicle. Every number that
    // decides how it feels is here. Depths are metres of water over the feet
    // or the road, and nothing in this file knows where the water came from.
    //
    // A pressure suit is a sack of gas around a person. 128 kg of rider and
    // pack displace 121 litres, so a trimmed suit weighs about four kilograms
    // under water and settles to the bottom as slowly as a leaf. Sixteen
    // litres more in the suit make it float with the dome half out.
    internal static class Wading
    {
        internal const float Density=1025;
        internal const float SuitKg=128, GasLitres=16;
        const float Tall=1.76f;
        // Litres displaced up to a share of the wearer's height.
        static readonly (float share,float litres)[] Figure =
            { (0,0), (.10f,4), (.27f,17), (.48f,38), (.62f,62), (.83f,99), (.90f,107), (1,121) };
        // Legs leave the water between steps until it reaches the shins.
        const float Shin=.12f, Hip=.85f, LegWidth=.30f, TrunkWidth=.48f, Bluff=1.1f;
        // Newtons a wearer can put into a stride, and into the water by hand.
        const float Walk=190, Run=330, Scull=90, Sprint=160, Grip=1.1f;
        // Upright, a suit offers the water a third of a square metre from below.
        const float Plan=.35f, Prone=.35f;
        // A stretched swimmer drives with the whole body, not the hands alone.
        const float Kick=200, Dash=440;
        // The most a current takes along, as a share of the pace the wearer can
        // make there. Whoever swims against it always gets somewhere.
        const float Hold=.35f;
        internal const float Stroke=90;
        // Less water than this is only something to splash through.
        internal const float Shallow=.15f;
        // Seconds to fill or vent the suit, and what one filling costs.
        internal const float TrimSeconds=1.3f, TrimAir=4;
        // The regulator matches the water, so a breath holds more air with
        // depth. A suit is only called back from far beyond this.
        internal const float DeepestSuit=60;

        static float Smooth(float a,float b,float x) => SmoothStep(0,1,InverseLerp(a,b,x));

        internal static float Litres(float depth,float stature,float trim)
        {
            float share=Clamp01(depth/Max(.3f,stature)), litres=Figure[^1].litres;
            for(int i=1;i<Figure.Length;i++)
            {
                if(share>Figure[i].share) continue;
                var (a,b)=(Figure[i-1],Figure[i]);
                litres=Lerp(a.litres,b.litres,(share-a.share)/(b.share-a.share));
                break;
            }
            // The gas collects in the chest and the collar.
            return litres+GasLitres*trim*Smooth(.62f,.9f,share);
        }

        // Kilograms still carried by the boots. Negative floats.
        internal static float Load(float depth,float stature,float trim) =>
            SuitKg-Density*.001f*Litres(depth,stature,trim);

        static float Front(float depth) => LegWidth*Clamp(depth-Shin,0,Hip-Shin)+TrunkWidth*Clamp(depth-Hip,0,.95f);

        static float Pull(float area) => .5f*Density*Bluff*area;

        // The pace at which the drag of the water takes all that the legs and
        // hands can give, blended into the pace on dry ground. Boots push no
        // harder than their load, so a lighter world is slower to wade.
        internal static float Pace(float dry,float depth,float stature,float trim,float gravity,bool fast)
        {
            float drag=Pull(Front(depth));
            if(drag<=0) return dry;
            float push=Min(fast?Run:Walk,Grip*gravity*Max(0,Load(depth,stature,trim)))+
                (fast?Sprint:Scull)*Smooth(.9f,1.4f,depth);
            float wet=Sqrt(push/drag);
            return dry*wet/Sqrt(dry*dry+wet*wet);
        }

        // Stretched out and off the bottom.
        internal static float Swim(bool fast) => Sqrt((fast?Dash:Kick)/Pull(Prone));

        internal static Vector3 Carried(Vector3 flow,float pace) => Vector3.ClampMagnitude(flow,Hold*pace);

        // The share of a current that carries the wearer along. Planted boots
        // hold against it until the water has taken their weight.
        internal static float Swept(float speed,float depth,float load,float gravity)
        {
            float drag=Pull(Front(depth))*speed*speed;
            return drag<=0 ? 0 : drag/(drag+Grip*gravity*Max(0,load));
        }

        // How quickly the water lets a stride change, per second.
        internal static float Ease(float depth) => Lerp(14,1.8f,Smooth(.15f,1.3f,depth));

        // One step of a sinking, floating or stroking suit, metres per second
        // up. The drag is solved at the end of the step and cannot overshoot.
        internal static float Rise(float speed,float depth,float stature,float trim,float gravity,float stroke,float dt)
        {
            float under=Clamp01(depth/stature);
            float carried=SuitKg*(1+.4f*under);
            // Arms need water over the shoulders, and a body that bobs in the
            // surface spends its swing on waves.
            stroke*=stroke>0 ? Smooth(1.05f,1.6f,depth) : under;
            speed+=dt*(stroke-gravity*Load(depth,stature,trim))/carried;
            if(under<1) speed*=Exp(-1.7f*under*dt);
            float drag=.5f*Density*.95f*Plan*under/carried;
            return speed/(1+dt*drag*Abs(speed));
        }

        // Seconds of air a second of breathing takes at this depth.
        internal static float Breath(float depth,float gravity,float ambient) =>
            1+Max(0,depth)*Density*gravity*.001f/Max(30,ambient);

        // A vehicle. The tyres and the closed frame hold up most of its
        // weight, so it treads lightly and slides long before it floats.
        internal static float TrikeLoad(float depth,float kilograms,VehicleSpec spec=null)
        {
            if(depth<=0) return 1;
            spec??=VehicleSpec.Trike;
            float wheel=Clamp01(depth/(2*spec.Radius));
            float litres=spec.Water.Tyres*wheel*wheel*(3-2*wheel)+spec.Water.Frame*Clamp01((depth-.28f)/.6f);
            return Max(.12f,1-Density*.001f*litres/Max(150,kilograms));
        }

        // Square metres of it in the way of the water, times its drag.
        internal static float TrikeFront(float depth,VehicleSpec spec=null)
        {
            spec??=VehicleSpec.Trike;
            return 1.3f*(spec.Water.Tread*Clamp(depth,0,2*spec.Radius)+spec.Water.Width*Clamp(depth-.3f,0,.65f));
        }

        // Deceleration at one metre per second. Grows with the square.
        internal static float TrikeDrag(float depth,float kilograms,VehicleSpec spec=null) =>
            depth<=0 ? 0 : .5f*Density*TrikeFront(depth,spec)/Max(150,kilograms);

        // A dead one is walked along by its rider. On a road that is easy. Under
        // water both of them drag, and boots that carry nothing hardly push.
        internal static float Shove(float depth,float gravity,VehicleSpec spec=null)
        {
            spec??=VehicleSpec.Trike;
            float dry=spec.Drive.Push, drag=Pull(Front(depth))+.5f*Density*TrikeFront(depth,spec);
            if(drag<=0) return dry;
            float push=Min(Run,Grip*gravity*Max(0,Load(depth,Tall,0)))+Scull*Smooth(.9f,1.4f,depth), wet=Sqrt(push/drag);
            return dry*wet/Sqrt(dry*dry+wet*wet);
        }

        // Water on hot windings. Relative to a motor's full working heat.
        internal static float Quench(float depth) => .35f*Smooth(.08f,.4f,depth);
    }

    // What the sea does to a print or a wheel track. Clearance is the height of
    // the ground over the moving water, negative under it.
    internal static class Scour
    {
        // Under more water than this a boot leaves nothing worth drawing.
        internal const float Deepest=.3f;

        // Share taken each second. A sheet that runs over sand takes a third
        // of a print on its way up and back. Sand it has just left slumps.
        internal static float Rate(float clearance) =>
            clearance<0 ? .12f : .015f*SmoothStep(0,1,InverseLerp(.05f,0,clearance));
    }

    // The slope of the surface is the pressure that moves the water below
    // it. Follow it at one place, so a passing crest tugs a wader forward
    // and back whatever draws the waves.
    internal struct Surge
    {
        internal Vector3 Velocity { get; private set; }

        internal void Step(Vector3 slope,float gravity,float dt)
        {
            slope=Vector3.ClampMagnitude(slope,.5f);
            Velocity=Vector3.ClampMagnitude((Velocity-slope*(gravity*dt))*Exp(-dt/1.4f),1.6f);
        }

        internal void Still() => Velocity=Vector3.zero;
    }

    // How far up the suit is wet. It drains and dries from the top down, so
    // the line walks back to the boots over a couple of minutes.
    internal struct Tideline
    {
        internal const float Dries=1.8f/110;
        internal float Height { get; private set; }

        internal void Follow(float depth,float dt) =>
            Height=depth>Height ? Min(2,depth) : Max(0,Height-Dries*Max(0,dt));
    }
}
