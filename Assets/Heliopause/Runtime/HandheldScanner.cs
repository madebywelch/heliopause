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
        public bool Operating => receiver.Operating;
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

        void ClearAim()
        {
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
            if(game.Paused || game.AtTitle || game.InOrbit || game.Route.Active || game.Fauna==null)
            {
                Reset();
                return;
            }
            var eye=game.eyes.transform;
            ClearAim();
            if(Mouse.current?.rightButton.isPressed==true) Identify(game,new Ray(eye.position,eye.forward));
            var forward=game.Rotation*eye.forward;
            if(forward.x*forward.x+forward.z*forward.z<.0001f)
                forward=game.Rotation*game.transform.forward;
            Heading=Mathf.Repeat(Mathf.Atan2(forward.x,forward.z)*Mathf.Rad2Deg,360);
            receiver.Sweep(game,game.Fauna,dt,Heading,eye.position,true);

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

        void Identify(Expedition game,Ray ray)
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
            for(int i=0;i<game.Fauna.Count;i++)
            {
                var animal=game.Fauna[i];
                float distance=BodyHit(ray,animal);
                if(!(distance<limit)) continue;
                Distance=limit=distance;
                Name=animal.Name;
                Detail=receiver.Observe(animal);
                trunk=false;
            }

            // Only the simplified trunk physics shell can precede its bark mesh.
            if(!flora) flora=game.weather.GetComponent<FloraField>();
            if(trunk) limit=Mathf.Min(Range,limit+.04f);
            if(flora && flora.Identify(ray,limit,out var plant,out var variety,out float range))
            {
                Name=plant;
                Detail=variety;
                Distance=range;
            }
        }

        // Animals use instanced animation. Fit the torso and feeding head in
        // their current body frame, preserving the ray parameter in metres.
        static float BodyHit(Ray ray,in FaunaContact animal)
        {
            if(animal.Scale<=0) return float.PositiveInfinity;
            var inverse=Quaternion.Inverse(Quaternion.LookRotation(animal.Forward,animal.Normal));
            var start=inverse*(ray.origin-animal.Position)/animal.Scale;
            var direction=inverse*ray.direction/animal.Scale;
            float Part(Vector3 center,Vector3 radii)
            {
                var scale=new Vector3(1/radii.x,1/radii.y,1/radii.z);
                var o=Vector3.Scale(start-center,scale);
                var d=Vector3.Scale(direction,scale);
                float b=Vector3.Dot(o,d),k=d.sqrMagnitude,c=o.sqrMagnitude-1,h=b*b-k*c;
                if(h<0 || b>=0) return float.PositiveInfinity;
                return Mathf.Max(0,(-b-Mathf.Sqrt(h))/k);
            }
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
            if(!scannerArt) scannerArt=ScannerPortrait();
            float x=w-373,y=h-180;
            GUI.DrawTexture(new Rect(x,y,344,152),scannerArt);
            float cx=x+78,cy=y+76;
            Vector2 Point(float bearing,float radius)
            {
                float a=bearing*Mathf.Deg2Rad;
                return new Vector2(cx+Mathf.Sin(a)*radius,cy-Mathf.Cos(a)*radius);
            }
            var matrix=GUI.matrix;
            for(int i=6;i>=0;i--)
            {
                GUI.matrix=matrix*Matrix4x4.TRS(new Vector3(cx,cy),
                    Quaternion.Euler(0,0,scanner.Bearing-i*2),Vector3.one);
                Fill(-.8f,-51,1.6f,48,new Color(.4f,.93f,.83f,i==0?.88f:.35f-i*.05f));
            }
            GUI.matrix=matrix;
            // Place the focused animal last so a close group cannot cover it.
            for(int i=0;i<scanner.Count;i++)
            {
                int slot=(scanner.Focus+i+1)%scanner.Count;
                var target=scanner[slot];
                var p=Point(target.Bearing,51*target.Range/HandheldScanner.Range);
                bool focus=slot==scanner.Focus;
                float r=focus?3:1.6f;
                Fill(p.x-r,p.y-r,2*r,2*r,focus?amber:water);
            }
            float left=x+148;
            if(scanner.Aiming)
            {
                float mx=w*.5f,my=h*.5f;
                var tint=scanner.Name==null?frost:water;
                for(int i=-1;i<=1;i+=2)
                {
                    Fill(mx+i*9-5,my-2,10,4,Color.black);
                    Fill(mx-2,my+i*9-5,4,10,Color.black);
                    Fill(mx+i*9-4,my-1,8,2,tint);
                    Fill(mx-1,my+i*9-4,2,8,tint);
                }
                Text(left,y+21,"FIELD ID",13,water,120);
                Text(x+263,y+21,"64 m",13,muted,60,true);
                if(scanner.Name==null)
                {
                    Text(left,y+58,"Aim at a specimen",16,frost,176);
                    return;
                }
                Text(left,y+47,scanner.Name,scanner.Name.Length>14?15:18,frost,176);
                if(!string.IsNullOrEmpty(scanner.Detail))
                    Text(left,y+76,scanner.Detail,scanner.Detail.Length>21?12:14,water,176);
                Text(left,y+100,$"{scanner.Distance:0.0} m",15,amber,176);
                return;
            }
            Text(left,y+21,$"LIFE    {scanner.Count}",13,water,104);
            Text(x+263,y+21,"64 m",13,muted,60,true);
            if(scanner.Focus<0)
            {
                Text(left,y+56,"Scanning",20,frost,176);
                Text(left,y+92,"No visible contacts",14,muted,176);
                return;
            }
            var track=scanner[scanner.Focus];
            float relative=Mathf.DeltaAngle(0,track.Bearing);
            Text(left,y+47,track.Name,19,frost,176);
            Text(left,y+76,track.Activity,14,water,176);
            Text(left,y+100,$"{track.Range:0.0} m     {relative:R 000;L 000;000}°",15,amber,176);
        }

        // Shared inventory portrait and live instrument face. Keep the glass
        // clear for contacts and measurements from the current scan.
        static Texture2D ScannerPortrait()
        {
            const int width=688,height=304;
            var pixels=new Color32[width*height];
            for(int row=0;row<height;row++)
            for(int col=0;col<width;col++)
            {
                float x=(col+.5f)/2,y=(row+.5f)/2;
                float a=Mathf.Abs(x-172)-150,b=Mathf.Abs(y-76)-54;
                float rim=20-Mathf.Max(a,b);
                if(a>0 && b>0) rim=20-Mathf.Sqrt(a*a+b*b);
                if(rim<0) continue;

                float top=y/152,bevel=Mathf.Clamp01((6-rim)*.19f);
                var color=new Color(.18f,.235f,.25f)*(.69f+top*.54f+bevel*(top-.32f));
                if(rim<2 || rim>7 && rim<9) color*=.39f;
                if(rim<7 && x>32 && x<311 && (x<87 || x>256) && x%5<2) color*=.61f;
                float window=Mathf.Max(Mathf.Abs(x-232)-94,Mathf.Abs(y-76)-58);
                if(window<3) color*=window<0?1.16f:.39f;
                if(window<0)
                {
                    color=new Color(.014f,.043f,.053f)*(.78f+.47f*top);
                    color+=new Color(.014f,.027f,.033f)*Mathf.Clamp01((y-.38f*x-5)/14);
                    if(Mathf.Abs(y-106)<.55f && x>147 && x<317) color+=new Color(.047f,.102f,.098f);
                }
                float dx=x-78,dy=y-76;
                float r=Mathf.Sqrt(dx*dx+dy*dy);
                if(r<65)
                {
                    color=r<57?new Color(.02f,.079f,.087f)*(.55f+.8f*top):color*(r<60?.25f:1.46f);
                    if(r>60) color*=1+.35f*dy/65;
                    if(r>62 && Mathf.Abs(Mathf.Sin(42*Mathf.Atan2(dx,dy)))<.33f) color*=.48f;
                    if(Mathf.Abs(r-51)<.6f || Mathf.Abs(r-25.5f)<.5f)
                        color=new Color(.16f,.38f,.38f);
                    if(r>45 && r<51 && Mathf.Abs(Mathf.Sin(12*Mathf.Atan2(dx,dy)))<.19f)
                        color=new Color(.45f,.68f,.69f);
                    if(r<3 || dy>52 && dy<58 && Mathf.Abs(dx)<(59-dy)*.56f)
                        color=new Color(.93f,.97f,.94f);
                }
                float sx=Mathf.Abs(x-172)-156,sy=Mathf.Abs(y-76)-60;
                float d=sx*sx+sy*sy;
                if(d<22) color=d<11 && Mathf.Abs(sx+.67f*sy)>.7f
                    ?new Color(.49f,.54f,.54f)*(1+.18f*sy):new Color(.045f,.076f,.091f);
                color.a=1;
                pixels[row*width+col]=color;
            }
            return KitTexture(width,height,pixels,"Handheld life detector");
        }
    }
}
