using UnityEngine;
using UnityEngine.InputSystem;

namespace Heliopause
{
    // Carries its own sweep history. Stowing it or losing the ship's
    // instrument bus cannot affect the other receiver.
    public sealed class HandheldScanner
    {
        readonly LifeDetector receiver=new();
        public const float Range=LifeDetector.IdentificationRange;
        public bool Operating => receiver.Operating || Aiming;
        public int Count => receiver.Count;
        public float Heading { get; private set; }
        public float Bearing => receiver.Bearing;
        public int Focus { get; private set; }=-1;
        public LifeDetector.Track this[int index] => receiver[index];

        public bool Aiming { get; private set; }
        public string Name { get; private set; }
        public string Detail { get; private set; }
        public float Distance { get; private set; }
        FloraField flora;
        uint? aimedAnimal;

        public void Forget(uint id)
        {
            receiver.Forget(id);
            if(aimedAnimal==id)
            {
                aimedAnimal=null;
                Name=Detail=null;
                Distance=0;
            }
            ChooseFocus();
        }

        void ClearAim()
        {
            aimedAnimal=null;
            Aiming=false;
            Name=Detail=null;
            Distance=0;
        }

        internal void Reset()
        {
            ClearAim();
            Focus=-1;
            receiver.Reset();
        }

        internal void Tick(Expedition game,float dt)
        {
            if(game.Paused || game.AtTitle)
            {
                Reset();
                return;
            }
            var eye=game.eyes.transform;
            bool surface=!game.InOrbit && !game.Route.Active && game.Fauna!=null;
            if(surface) ClearAim();
            else Reset();
            if(Mouse.current?.rightButton.isPressed==true && (surface || (game.Model && !game.Outside)))
                Identify(game,new Ray(eye.position,eye.forward),surface);
            if(!surface) return;
            var forward=game.Rotation*eye.forward;
            if(forward.x*forward.x+forward.z*forward.z<.0001f)
                forward=game.Rotation*game.transform.forward;
            Heading=Mathf.Repeat(Mathf.Atan2(forward.x,forward.z)*Mathf.Rad2Deg,360);
            receiver.Sweep(game,game.Fauna,dt,Heading,eye.position,true);

            ChooseFocus();
        }

        void ChooseFocus()
        {
            // Look toward any return to read it. Nearer wins a bearing tie.
            Focus=-1;
            float best=181;
            for(int i=0;i<Count;i++)
            {
                float angle=Mathf.Abs(Mathf.DeltaAngle(0,this[i].Bearing));
                if(angle>=best) continue;
                best=angle;
                Focus=i;
            }
        }

        void Identify(Expedition game,Ray ray,bool surface)
        {
            Aiming=true;
            float limit=Range;
            bool trunk=false;
            Physics.SyncTransforms();
            if(Physics.Raycast(ray,out var hit,limit,Physics.DefaultRaycastLayers,QueryTriggerInteraction.Ignore))
            {
                limit=hit.distance;
                trunk=hit.collider.TryGetComponent<FloraTrunk>(out _);
            }
            // The vessel stays in deck coordinates even during a transfer. Only
            // the living crown above the ceramic collar is a valid specimen.
            if(game.Model && !game.Outside)
            {
                float rangeToLeaves=Ellipsoid(ray.origin-new Vector3(2.11f,1.43f,5.88f),
                    ray.direction,new Vector3(.33f,.31f,.32f));
                if(rangeToLeaves<limit)
                {
                    Distance=limit=rangeToLeaves;
                    Name="Atrium fern";
                    Detail="Cultivated";
                    trunk=false;
                }
            }
            if(!surface) return;
            for(int i=0;i<game.Fauna.Count;i++)
            {
                var animal=game.Fauna[i];
                float distance=BodyHit(ray,animal);
                if(!(distance<limit)) continue;
                Distance=limit=distance;
                aimedAnimal=animal.Id;
                Name=animal.Name;
                Detail=receiver.Observe(animal);
                trunk=false;
            }

            if(game.Marine!=null)
                for(int i=0;i<game.Marine.Count;i++)
                {
                    var swimmer=game.Marine[i];
                    var inverse=Quaternion.Inverse(Quaternion.LookRotation(swimmer.Forward,swimmer.Up));
                    float distance=Ellipsoid(inverse*(ray.origin-swimmer.Position),inverse*ray.direction,swimmer.Body);
                    if(!(distance<limit)) continue;
                    Distance=limit=distance;
                    Name=swimmer.Name;
                    Detail=swimmer.Activity;
                    aimedAnimal=null;
                    trunk=false;
                }

            // Only the simplified trunk physics shell can precede its bark mesh.
            if(!flora) flora=game.weather.GetComponent<FloraField>();
            if(trunk) limit=Mathf.Min(Range,limit+.04f);
            if(flora && flora.Identify(ray,limit,out var plant,out var variety,out float range))
            {
                aimedAnimal=null;
                Name=plant;
                Detail=variety;
                Distance=range;
            }
        }

        static float Ellipsoid(Vector3 start,Vector3 direction,Vector3 radii)
        {
            var scale=new Vector3(1/radii.x,1/radii.y,1/radii.z);
            var o=Vector3.Scale(start,scale);
            var d=Vector3.Scale(direction,scale);
            float b=Vector3.Dot(o,d),k=d.sqrMagnitude,c=o.sqrMagnitude-1,h=b*b-k*c;
            if(h<0 || b>=0) return float.PositiveInfinity;
            return Mathf.Max(0,(-b-Mathf.Sqrt(h))/k);
        }

        // Animals use instanced animation. Fit the torso and feeding head in
        // their current body frame, preserving the ray parameter in metres.
        static float BodyHit(Ray ray,in FaunaContact animal)
        {
            if(animal.Scale<=0) return float.PositiveInfinity;
            var inverse=Quaternion.Inverse(Quaternion.LookRotation(animal.Forward,animal.Normal));
            var start=inverse*(ray.origin-animal.Position)/animal.Scale;
            var direction=inverse*ray.direction/animal.Scale;
            float Part(Vector3 center,Vector3 radii) => Ellipsoid(start-center,direction,radii);
            bool low=OceanWorld.Biome(animal.Species)!=0;
            float rest=Mathf.SmoothStep(0,1,Mathf.InverseLerp(.067f,1,animal.Rest));
            start.y+=rest*(low?.535f:.608f);
            float torso=low
                ?Part(new Vector3(0,.75f,-.04f),new Vector3(.255f,.248f,.806f))
                :Part(new Vector3(0,.99f,-.08f),new Vector3(.367f,.41f,.886f));
            if(low) torso=Mathf.Min(torso,Part(new Vector3(0,1.09f,.07f),new Vector3(.07f,.322f,.46f)));

            // Undo neck rotation about the same pivot as Fauna.shader. This
            // follows the muzzle out over the plant as the animal grazes.
            float watch=Mathf.Max(animal.Alarm,animal.Vigilance);
            float feed=animal.Graze*(1-watch)*(1-rest);
            float pitch=((low?48:57)*Mathf.Deg2Rad-.044f)*feed-.2f*watch+.296f*rest;
            float scan=Time.time*(.75f+.43f*Herd.Vigilance(animal.Id))+
                (animal.Id*2654435761u&65535)*17f/65535f;
            float yaw=(.105f+.118f*feed+.095f*watch)*Mathf.Sin(scan)+.045f*Mathf.Sin(3.1f*scan)
                -(.57f*watch+.46f*feed)*animal.Attention-.27f*Mathf.Clamp(animal.TurnRate*.44f,-1,1);
            var neck=low?new Vector3(0,.807f,.643f):new Vector3(0,.84f,.42f);
            var undo=Quaternion.Inverse(Quaternion.Euler(pitch*Mathf.Rad2Deg,-yaw*Mathf.Rad2Deg,0));
            start=neck+undo*(start-neck);
            direction=undo*direction;
            float head=low
                ?Part(new Vector3(0,.85f,.942f),new Vector3(.19f,.173f,.32f))
                :Part(new Vector3(0,1.34f,1.13f),new Vector3(.19f,.21f,.401f));
            return Mathf.Min(torso,head);
        }
    }

    public sealed partial class Instruments
    {
        void DrawScanner(float w,float h)
        {
            var scanner=game.Pack.Scanner;
            if(!scanner.Aiming) return;
            float mx=w*.5f,my=h*.5f;
            var tint=scanner.Name==null?frost:water;
            for(int i=-1;i<=1;i+=2)
            {
                Fill(mx+i*9-5,my-2,10,4,Color.black);
                Fill(mx-2,my+i*9-5,4,10,Color.black);
                Fill(mx+i*9-4,my-1,8,2,tint);
                Fill(mx-1,my+i*9-4,2,8,tint);
            }
        }
    }
}
