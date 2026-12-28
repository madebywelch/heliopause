using UnityEngine;

namespace Heliopause
{
    // Ground heights are in metres relative to the ground below the cabin.
    // A foot can carry compression only. The keel and travel stops are rigid.
    internal sealed class LandingSupport
    {
        // Low points of the lift nozzles, forebody, keel, drive cradles and
        // chines, in ship coordinates. Keep the centre probe for sharp crests.
        internal static Vector3[] Stations => Kestrel.Active ? KestrelHull.Stations : legacyStations;
        static readonly Vector3[] legacyStations={
            new(0,-.49f,0),
            new(-1.49f,-.63f,3.22f),new(1.49f,-.63f,3.22f),
            new(-1.49f,-.63f,2.88f),new(1.49f,-.63f,2.88f),
            new(-1.15f,-.63f,3.40f),new(1.15f,-.63f,3.40f),
            new(-1.15f,-.63f,2.69f),new(1.15f,-.63f,2.69f),
            new(-1.60f,-.47f,3.94f),new(1.60f,-.47f,3.94f),
            new(-.62f,-.27f,5.22f),new(.62f,-.27f,5.22f),
            new(-1.41f,-.49f,-2.5f),new(1.41f,-.49f,-2.5f),
            new(-1.43f,-.49f,-3.90f),new(1.43f,-.49f,-3.90f),
            new(-1.45f,-.49f,-5.44f),new(1.45f,-.49f,-5.44f),
            new(-.49f,-.49f,-5.4f),new(.49f,-.49f,-5.4f),
            new(-1.32f,-.37f,-6.34f),new(1.32f,-.37f,-6.34f),
            // Lift nozzle lips and the outer edges of their forward floodlights.
            new(-2.95f,-.24f,-5.92f),new(2.95f,-.24f,-5.92f),
            new(-2.81f,-.24f,-6.17f),new(2.81f,-.24f,-6.17f),
            new(-2.72f,-.27f,-5.19f),new(2.72f,-.27f,-5.19f),
            new(-3.40f,-.12f,-5.94f),new(3.40f,-.12f,-5.94f),
            new(-3.20f,-.10f,-.35f),new(3.20f,-.10f,-.35f),
            // The bow and drive shoulders carry the load during steep impacts.
            new(-2.96f,-.08f,1.44f),new(2.96f,-.08f,1.44f),
            new(-1.83f,-.35f,3.97f),new(1.83f,-.35f,3.97f),
            new(-1.22f,.22f,6.10f),new(1.22f,.22f,6.10f),
            new(-.76f,.41f,6.84f),new(.76f,.41f,6.84f),
            new(-.39f,.49f,7.10f),new(.39f,.49f,7.10f),
            new(-3.43f,-.02f,-6.32f),new(3.43f,-.02f,-6.32f),
            new(-3.69f,.50f,-7.33f),new(3.69f,.50f,-7.33f),
            new(-3.55f,.54f,-7.54f),new(3.55f,.54f,-7.54f),
            new(-3.04f,.74f,-8.29f),new(3.04f,.74f,-8.29f),
            new(-.54f,.21f,-7.20f),new(.54f,.21f,-7.20f),
            // Outer edges of the canopy, chines, radiators and thrust cases.
            // Support must travel continuously from keel to crown in a roll.
            new(-.35f,.615f,7.16f),new(.35f,.615f,7.16f),
            new(-.40f,.89f,7.15f),new(.40f,.89f,7.15f),
            new(-1.09f,.68f,6.75f),new(1.09f,.68f,6.75f),
            new(-1.36f,.79f,6.5f),new(1.36f,.79f,6.5f),
            new(-1.77f,.63f,5.90f),new(1.77f,.63f,5.90f),
            new(-1.94f,.76f,5.53f),new(1.94f,.76f,5.53f),
            new(-.24f,2.63f,4.47f),new(.24f,2.63f,4.47f),
            new(-1.36f,2.58f,4.40f),new(1.36f,2.58f,4.40f),
            new(-1.38f,2.78f,4.05f),new(1.38f,2.78f,4.05f),
            new(-.64f,2.80f,4.07f),new(.64f,2.80f,4.07f),
            new(-2.05f,2.37f,3.98f),new(2.05f,2.37f,3.98f),
            new(-1.74f,2.68f,3.95f),new(1.74f,2.68f,3.95f),
            new(-2.85f,.39f,2.54f),new(2.85f,.39f,2.54f),
            new(-2.80f,.01f,2.55f),new(2.80f,.01f,2.55f),
            new(-3.07f,.02f,1.46f),new(3.07f,.02f,1.46f),
            new(-.46f,3.10f,.38f),new(.46f,3.10f,.38f),
            new(-3.34f,.13f,-.33f),new(3.34f,.13f,-.33f),
            new(-3.75f,1.79f,-5.76f),new(3.75f,1.79f,-5.76f),
            new(-3.61f,.10f,-6.33f),new(3.61f,.10f,-6.33f),
            new(-3.66f,2.20f,-6.51f),new(3.66f,2.20f,-6.51f),
            new(-2.48f,3.25f,-6.80f),new(2.48f,3.25f,-6.80f),
            new(-3.76f,2.03f,-7.25f),new(3.76f,2.03f,-7.25f),
            new(-3.80f,1.71f,-7.28f),new(3.80f,1.71f,-7.28f),
            new(-2.59f,3.16f,-7.43f),new(2.59f,3.16f,-7.43f),
            new(-3.77f,1.72f,-7.61f),new(3.77f,1.72f,-7.61f),
            new(-3.78f,.76f,-7.63f),new(3.78f,.76f,-7.63f),
            new(-3.67f,1.015f,-7.91f),new(3.67f,1.015f,-7.91f),
            new(-3.65f,1.87f,-7.91f),new(3.65f,1.87f,-7.91f),
            new(-3.52f,1.98f,-8.09f),new(3.52f,1.98f,-8.09f),
            new(-1.48f,2.10f,-8.09f),new(1.48f,2.10f,-8.09f),
            new(-3.28f,1.51f,-8.31f),new(3.28f,1.51f,-8.31f),
            new(-3.36f,.94f,-8.31f),new(3.36f,.94f,-8.31f)
        };
        // The selection changes before the outgoing scene's last frame.
        internal readonly float[] grade=new float[System.Math.Max(legacyStations.Length,KestrelHull.StationCapacity)];
        internal readonly float[] pad=new float[4];
        // A point of the hull, and the height of what stands below it.
        internal struct Crest
        {
            internal Vector3 Point,Normal;
            internal float Level;
        }
        // The highest inter-station contact and the rocks are rigid bearings,
        // including when comparing alternative roll and pitch angles at rest.
        internal readonly System.Collections.Generic.List<Crest> crests=new();
        // A boulder is below the hull or a shoe.
        internal bool onRock;
        internal float CrestFloor(Vector3 up) => CrestFloor(up,out _);
        internal float CrestFloor(Vector3 up,out Crest highest)
        {
            float floor=float.NegativeInfinity;
            highest=default;
            foreach(var crest in crests)
            {
                float level=crest.Level-Vector3.Dot(up,crest.Point);
                if(level<=floor) continue;
                floor=level;
                highest=crest;
            }
            return floor;
        }

        // Force units are the parked load on one strut of an empty ship. The
        // gas is charged for local gravity before a descent, so every world
        // parks that ship on the deck datum. Freight takes it lower.
        static float Spring=>LandingGear.UnloadedTravel;
        internal static float Stop=>LandingGear.LoadedStop+.02f;
        internal float load=1;
        // Metres that the freight moves the load centre along the deck.
        internal float trim;
        // And to starboard. All on one side leans her that way.
        internal float list;
        // The parked load on one leg against the mean of all four. A ship that
        // balances ahead of the middle of its gear has its fore struts charged
        // higher, so it stands level all the same.
        internal static float Charge(int i)
        {
            var feet=LandingGear.Feet;
            float half=(feet[0].z-feet[2].z)*.5f;
            return 1+Fleet.Active.Balance*(feet[i].z-Midships)/(half*half);
        }

        internal static float Midships => (LandingGear.Feet[0].z+LandingGear.Feet[2].z)*.5f;

        // Sealed nitrogen follows a polytropic curve, so the last third of
        // the stroke carries many times the parked load. The oil column takes
        // up the remainder of the cylinder behind the mechanical stop.
        internal readonly struct Gas
        {
            const float Index=1.2f;
            readonly float column,charge;
            Gas(float column,float spring)
            {
                this.column=column;
                charge=1/(Mathf.Pow(1-spring/column,-Index)-1);
            }
            internal static Gas Charged => new(1.3f*(Spring-LandingGear.LoadedStop),Spring);
            internal static Gas Of(Undercarriage gear) => new(1.3f*(gear.UnloadedTravel-gear.LoadedStop),gear.UnloadedTravel);
            float Left(float stroke) => Mathf.Max(.02f,1-stroke/column);
            internal float Load(float stroke) => Load(stroke,out _);
            internal float Load(float stroke,out float rate)
            {
                rate=0;
                if(stroke<=0) return 0;
                float left=Left(stroke), pressure=charge*Mathf.Pow(left,-Index);
                rate=Index*pressure/(column*left);
                return pressure-charge;
            }
            internal float Energy(float stroke) => stroke<=0 ? 0 :
                charge*(column/(Index-1)*(Mathf.Pow(Left(stroke),1-Index)-1)-stroke);
        }

        internal float Height(Vector3 up,int mask,out float energy,float guess=float.NegativeInfinity) =>
            Height(up,mask,grade,pad,CrestFloor(up),load,trim,out energy,guess,list);

        internal static float FlatHeight(Vector3 up,int mask) =>
            Height(up,mask,null,null,float.NegativeInfinity,1,Fleet.Active.Balance,out _);

        // Lowest height of the hull alone, with no help from the struts.
        internal float Belly(Vector3 up) => Belly(up,grade,CrestFloor(up));

        static float Belly(Vector3 up,float[] grade,float floor)
        {
            float baseY=LandingGear.Feet[0].y;
            for(int i=0;i<Stations.Length;i++)
                floor=Mathf.Max(floor,(grade==null?0:grade[i])+baseY-Vector3.Dot(up,Stations[i]));
            return floor;
        }

        static float Height(Vector3 up,int mask,float[] grade,float[] pad,float floor,float load,float trim,out float energy,
            float guess=float.NegativeInfinity,float list=0)
        {
            if(up.y<=0) mask=0;
            var feet=LandingGear.Feet;
            float baseY=feet[0].y;
            floor=Belly(up,grade,floor);

            // Find the free spring equilibrium, then enforce the hard stops.
            // A foot beyond its free length carries nothing.
            System.Span<float> spring=stackalloc float[4], charge=stackalloc float[4];
            int count=0;
            for(int i=0;i<4;i++)
            {
                float surface=pad==null?0:pad[i];
                if((mask&(1<<i))==0 || !float.IsFinite(surface)) continue;
                float contact=surface+baseY-Vector3.Dot(up,feet[i]);
                floor=Mathf.Max(floor,contact+Stop*up.y);
                charge[count]=Charge(i);
                spring[count++]=contact+Spring*up.y;
            }
            // The combined force falls steadily with height and curves one
            // way, so Newton steps from below close on the root without
            // overshooting it. A guess above the root lands below it first.
            var gas=Gas.Charged;
            float weight=4*load, height=Mathf.Max(floor,guess);
            for(int pass=0;pass<40;pass++)
            {
                float force=-weight,rate=0;
                for(int i=0;i<count;i++)
                {
                    force+=charge[i]*gas.Load(spring[i]-height,out float slope);
                    rate+=charge[i]*slope;
                }
                float next=rate>0 ? Mathf.Max(floor,height+force/rate) : floor;
                float step=Mathf.Abs(next-height);
                height=next;
                // Each step squares the error, so the last one is exact.
                if(step<1e-4f) break;
            }

            energy=weight*(height+(Midships+trim)*up.z+list*up.x);
            for(int i=0;i<count;i++) energy+=charge[i]*gas.Energy(spring[i]-height);
            return height;
        }

        // Find the bearing point at the current rotation. Average equal
        // contacts so a flat four-foot arrival produces no arbitrary roll.
        internal Vector3 Contact(Vector3 up,int mask,float floor,out int section,out Vector3 sample)
        {
            const float tie=.003f;
            float baseY=LandingGear.Feet[0].y;
            float deepest=float.NegativeInfinity;
            var center=Vector3.zero;
            int count=0;
            sample=default;
            section=0;
            for(int i=0;i<Stations.Length;i++)
            {
                var point=Stations[i];
                float level=grade[i]+baseY-Vector3.Dot(up,point);
                if(level<floor-tie) continue;
                if(level>deepest) { deepest=level; sample=point; }
                center+=point;
                count++;
            }
            if(count>0) return center/count;
            for(int i=0;i<4;i++)
            {
                if((mask&(1<<i))==0 || !float.IsFinite(pad[i])) continue;
                var foot=LandingGear.Feet[i];
                float level=pad[i]+baseY-Vector3.Dot(up,foot);
                if(level<=deepest) continue;
                deepest=level;
                sample=foot;
                section=i+2;
            }
            if(section==0) return sample=Stations[0];
            for(int i=0;i<4;i++)
            {
                if((mask&(1<<i))==0) continue;
                var foot=LandingGear.Feet[i];
                float level=pad[i]+baseY-Vector3.Dot(up,foot);
                if(level<deepest-tie) continue;
                float travel=Mathf.Clamp((floor-level)/Mathf.Max(.01f,up.y),Stop,Spring);
                center+=foot-Vector3.up*travel;
                count++;
            }
            return center/count;
        }

        // Who bears the ship at this height: the four shoes and the belly, as shares
        // of the whole, and the middle of the skin that touches.
        internal bool Loads(Vector3 up,int mask,float height,System.Span<float> share,out Vector3 belly)
        {
            float baseY=LandingGear.Feet[0].y, sum=0, skin=0;
            belly=Vector3.zero;
            var gas=Gas.Charged;
            for(int i=0;i<4;i++)
            {
                share[i]=0;
                if((mask&(1<<i))==0 || !float.IsFinite(pad[i]) || up.y<=0) continue;
                float stroke=pad[i]+baseY-Vector3.Dot(up,LandingGear.Feet[i])+Spring*up.y-height;
                sum+=share[i]=Charge(i)*gas.Load(stroke)/(4*load);
            }
            for(int i=0;i<Stations.Length+crests.Count;i++)
            {
                bool own=i<Stations.Length;
                var point=own ? Stations[i] : crests[i-Stations.Length].Point;
                float level=own ? grade[i]+baseY : crests[i-Stations.Length].Level;
                float near=Mathf.Clamp01(1-(height-level+Vector3.Dot(up,point))/.1f);
                belly+=near*point;
                skin+=near;
            }
            share[4]=skin>0 ? Mathf.Max(1-sum,sum>0 ? 0 : 1) : 0;
            if(skin>0) belly/=skin;
            sum+=share[4];
            if(!(sum>.01f)) return false;
            for(int i=0;i<5;i++) share[i]/=sum;
            return true;
        }

        // Minimize gravity plus spring energy over roll and pitch. An equal
        // change in height at each axle keeps diagonal failures unbiased.
        internal Vector3 Rest(int mask)
        {
            var feet=LandingGear.Feet;
            float ratio=(feet[1].x-feet[0].x)/(feet[0].z-feet[2].z);
            var best=Vector3.up;
            float height=Height(best,mask,out float minimum);
            float step=.12f;
            for(int pass=0;pass<20 && step>.00025f;pass++)
            {
                var start=best;
                for(int i=-1;i<=1;i++)
                for(int j=-1;j<=1;j++)
                {
                    if(i==0 && j==0) continue;
                    float x=start.x+i*step,z=start.z+j*step*ratio;
                    float square=1-x*x-z*z;
                    if(square<.59f) continue;
                    var up=new Vector3(x,Mathf.Sqrt(square),z);
                    float trial=Height(up,mask,out float energy,height);
                    if(energy>=minimum) continue;
                    best=up;
                    height=trial;
                    minimum=energy;
                }
                if(best==start) step*=.5f;
            }
            return best;
        }
    }
}
