using UnityEngine;

namespace Heliopause
{
    // Store boot strikes on the surface, independent of the ship pose and
    // camera. Only short offsets are converted back to floats for rendering.
    sealed class FloraPress
    {
        const int Capacity=8;
        readonly (double east,double north,float level,float time)[] marks=
            new (double,double,float,float)[Capacity];
        readonly Vector4[] prints=new Vector4[Capacity];
        int next,count;
        CharacterController motor;
        Transform ramp;
        BoxCollider guard;
        readonly Renderer[][] legs=new Renderer[4][];
        readonly Vector4[] supports=new Vector4[8];

        void Ship(BoardingSteps steps)
        {
            if(!ramp)
            {
                ramp=steps.transform.Find("Boarding ramp");
                guard=steps.transform.parent.Find("Rail").GetComponent<BoxCollider>();
                var gear=steps.GetComponent<LandingGear>();
                for(int i=0;i<legs.Length;i++)
                    legs[i]=System.Array.ConvertAll(gear.Parts(i),p=>p.GetComponent<Renderer>());
            }

            // The stowed deck covers the hatch. Keep its exclusion attached
            // through folding, telescoping, and the inverted escape position.
            var tip=steps.RampTip;
            var hinge=ramp.position;
            var span=tip-hinge;
            const float sole=.083f;
            float run=Mathf.Sqrt(Mathf.Max(.01f,span.sqrMagnitude-sole*sole));
            var axis=(span*run+new Vector3(-span.y,span.x,0)*sole).normalized;
            var normal=new Vector3(-axis.y,axis.x,0);
            // Both guards move symmetrically. Project a guard's actual rotated
            // box onto the deck normal instead of assuming fully raised rails.
            var rail=guard.transform;
            float top=Vector3.Dot(rail.position-hinge,normal)+.5f*(
                guard.size.y*Mathf.Abs(Vector3.Dot(normal,rail.up))+
                guard.size.z*Mathf.Abs(Vector3.Dot(normal,rail.forward)));
            Shader.SetGlobalVector("_FloraRamp",new Vector4(tip.x,tip.y,tip.z,1));
            Shader.SetGlobalVector("_FloraHinge",new Vector4(hinge.x,hinge.y,hinge.z,Mathf.Max(.15f,top+.028f)));
            Shader.SetGlobalVector("_FloraRampAxis",new Vector4(axis.x,axis.y,run,.635f));

            // Feet compress independently. Do not clear an empty footprint
            // when a strut has sheared off or retracted.
            for(int i=0;i<legs.Length;i++)
            {
                var parts=legs[i];
                if(!parts[0].gameObject.activeInHierarchy)
                {
                    supports[2*i]=Vector4.zero;
                    continue;
                }
                var bounds=parts[0].bounds;
                for(int j=1;j<parts.Length;j++) bounds.Encapsulate(parts[j].bounds);
                var center=bounds.center;
                supports[2*i]=new Vector4(center.x,center.y,center.z,1);
                supports[2*i+1]=bounds.extents+Vector3.one*.025f;
            }
            Shader.SetGlobalVectorArray("_FloraSupports",supports);
        }

        public void Step(Expedition game,Vector3 sole)
        {
            var offset=game.Rotation*sole;
            marks[next]=(game.Latitude*OceanWorld.Radius+offset.x,
                game.SurfaceAngle*OceanWorld.Radius+offset.z,game.Local.Position.y+offset.y,Time.time);
            next=(next+1)%Capacity;
            count=Mathf.Min(count+1,Capacity);
        }

        public void Apply(Expedition game,Quaternion inverse,double east,double north,float height)
        {
            int live=0;
            while(live<count)
            {
                var mark=marks[(next+Capacity-1-live)%Capacity];
                float age=Time.time-mark.time;
                if(age<0 || age>=2) break;
                var p=inverse*new Vector3((float)(mark.east-east),mark.level-height,(float)(mark.north-north));
                float t=4*age;
                prints[live++]=new Vector4(p.x,p.y,p.z,(1+t)*Mathf.Exp(-t));
            }
            count=live;
            if(live>0) Shader.SetGlobalVectorArray("_FloraPrints",prints);
            if(!motor) motor=game.GetComponent<CharacterController>();
            var feet=game.transform.position;
            bool walking=game.Outside && motor && (motor.enabled || game.Feet?.GravityWalk==true);
            Shader.SetGlobalVector("_FloraWalker",new Vector4(feet.x,feet.y,feet.z,walking?motor.height:0));
            Ship(game.steps);
            Shader.SetGlobalVector("_FloraContact",new Vector4(1,live,walking?motor.radius:0,0));
        }

        public void Reset()
        {
            count=next=0;
            Shader.SetGlobalVector("_FloraContact",Vector4.zero);
        }
    }
}
