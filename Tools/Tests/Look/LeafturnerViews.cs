using System;
using System.Collections;
using System.IO;
using Unity.Mathematics;
using UnityEngine;

namespace Heliopause
{
    // A Leafturner under the hole in the roof of a lava tube. It walks up to a willow leaf,
    // lifts the tip, shreds, lets go and ducks. Motion JPEG:
    // ffmpeg -f mjpeg -framerate 30 -i leafturner-film.txt
    // The leaf belongs to this view only.
    public static partial class LookViews
    {
        [LookView("leafturner")]
        static IEnumerator Leafturner(Vector3 spot,Vector3 light)
        {
            deadline+=600;
            LeafturnerFooting();
            CaveQuiet();
            var tube=CaveOf(1,out _);
            yield return CaveArrive(tube,false);
            game.Pack.Stow();
            foreach(var part in game.GetComponentsInChildren<Renderer>()) part.enabled=false;
            var up=Quaternion.Inverse(game.Rotation)*Vector3.up;
            var hole=new double3(tube.x+tube.hole.x,tube.floor+tube.hole.y,tube.z+tube.hole.z);
            CaveLook(CaveIn(tube,tube.length-13,-.4f,1.6f),hole-new double3(0,3,0),60);
            yield return CaveWait(120);

            // Nearly level floor below the hole.
            bool Floor(Vector3 from,out RaycastHit hit)
            {
                foreach(var h in Physics.RaycastAll(from+up*.4f,-up,2,~0,QueryTriggerInteraction.Ignore))
                    if(!h.collider.transform.IsChildOf(game.transform)) { hit=h; return true; }
                hit=default;
                return false;
            }
            // Where the beam through the hole meets the floor.
            var sun=Quaternion.Inverse(game.Rotation)*SolarSystem.Observe(game).Direction;
            var below=Physics.Raycast(Place(hole.x,hole.z,(float)hole.y),-sun,out var beam,12,~0,QueryTriggerInteraction.Ignore)?beam.point:
                Place(hole.x,hole.z,(float)CaveChecks.Along(tube,tube.length-10).y);
            var side=Vector3.ProjectOnPlane(sun,up).normalized;
            if(side.sqrMagnitude<.5f) side=Vector3.Cross(up,Vector3.forward).normalized;
            Vector3 front=Vector3.Cross(side,up).normalized,centre=below;
            float best=float.PositiveInfinity;
            var random=new System.Random(3);
            for(int i=0;i<3000;i++)
            {
                var at=below+side*(float)(random.NextDouble()*3-1.5)+front*(float)(random.NextDouble()*3-1.5);
                if(!Floor(at,out var a)) continue;
                float rough=0;
                for(int k=0;k<8;k++)
                    rough=Mathf.Max(rough,Floor(a.point+Quaternion.AngleAxis(45*k,up)*side*.07f,out var b)?Mathf.Abs(Vector3.Dot(b.point-a.point,up)):1);
                bool lit=!Physics.Raycast(a.point+up*.02f,sun,30,~0,QueryTriggerInteraction.Ignore);
                float score=rough+(lit?0:.1f);
                if(score<best) (best,centre)=(score,a.point);
            }
            if(best>.2f) throw new InvalidOperationException($"No floor for the Leafturner, best {best}");
            Vector3 On(float ahead,float right=0)
            {
                var p=centre+front*ahead+side*right;
                return Floor(p,out var hit)?hit.point:p;
            }
            Vector3 Lie(float ahead) => Vector3.Cross(On(ahead+.012f)-On(ahead-.012f),On(ahead,.012f)-On(ahead,-.012f)).normalized;

            var build=FaunaModels.Build(FaunaKinds.Leafturner);
            float size=build.Size;
            var animal=new FaunaContact {Species=FaunaKinds.Leafturner,Id=5,Scale=size,FullScale=size,Travel=Vector2.up,Up=up,Maturity=1,Vitality=1};
            var models=new FaunaModels();
            var rig=new FaunaRig(build);
            rig.MeshAt(0);
            var twin=new LeafturnerMotion(rig.Skeleton,animal.Id);
            var rows=new Vector4[3*rig.Skeleton.Length];
            var leaf=new Mesh{name="Willow leaf"};
            var dress=new Material(Shader.Find("Universal Render Pipeline/Lit")){name="Wet leaf",enableInstancing=false};
            dress.SetColor("_BaseColor",new Color(.23f,.085f,.028f));
            dress.SetFloat("_Smoothness",.72f);
            const float walks=4,feels=.9f,lifts=walks+feels,eats=lifts+LeafturnerMotion.Lifting,ducks=eats+.3f,ends=ducks+3.2f;
            const float step=1f/30,pace=LeafturnerMotion.Pace;
            float tipAt=LeafturnerMotion.Lip.z*size+.0001f; // Before the animal, which stops at 0

            Vector3 Pose(float t,float clock)
            {
                float gone=Mathf.Min(t,walks),at=pace*(gone-walks);
                animal.Position=On(at);
                animal.Normal=Lie(at);
                animal.Forward=front;
                animal.Speed=t<walks?pace:0;
                animal.Phase=2*Mathf.PI*at/(LeafturnerMotion.Stride*size);
                bool lifting=t>=lifts && t<eats;
                (animal.Act,animal.ActAge)=lifting?(FaunaAct.Shove,t-lifts):t>=ducks && t<ducks+1.3f?(FaunaAct.Freeze,t-ducks):(FaunaAct.Free,0);
                twin.Advance(in animal,clock);
                twin.Write(rows);
                var head=Matrix4x4.identity;
                for(int k=0;k<3;k++) head.SetRow(k,rows[3*LeafturnerMotion.Head+k]);
                var turn=Quaternion.LookRotation(Vector3.ProjectOnPlane(front,animal.Normal),animal.Normal);
                return animal.Position+turn*(head.MultiplyPoint3x4(LeafturnerMotion.Lip+new Vector3(0,.012f,0))*size);
            }
            // The tip rides on the scoop, the rest of the leaf stays where it lies.
            void Bend(Vector3 lip,float t)
            {
                const int along=48,across=8;
                const float length=.085f,wide=.0065f,bend=.034f;
                float carried=Mathf.SmoothStep(0,1,(t-lifts-.9f)/.5f)*Mathf.SmoothStep(1,0,(t-eats+.35f)/.35f);
                float meets=Vector3.Dot(lip-centre,front);
                float high=Mathf.Max(0,Vector3.Dot(lip-On(Vector3.Dot(lip-centre,front)),up))*carried;
                var points=new Vector3[2*(along+1)*(across+1)];
                var faces=new int[12*along*across];
                int n=points.Length/2,f=0;
                for(int i=0;i<=along;i++)
                {
                    float s=(float)i/along,ahead=tipAt+length*s,slip=1-Mathf.Clamp01((ahead-meets)/bend);
                    float half=wide*Mathf.Pow(Mathf.Sin(Mathf.PI*Mathf.Pow(Mathf.Clamp(s,.004f,.985f),.72f)),.8f);
                    for(int j=0;j<=across;j++)
                    {
                        float q=2f*j/across-1,aside=half*q+.004f*Mathf.Sin(3*s);
                        float curl=.0011f+.10f*half*q*q+.0004f*Mathf.Sin(40*s+3*q)-.00045f*Mathf.Exp(-60*q*q);
                        points[i*(across+1)+j]=points[n+i*(across+1)+j]=On(ahead,aside)+up*(curl+high*slip*slip*(1.5f-.5f*slip));
                    }
                }
                for(int i=0;i<along;i++)
                for(int j=0;j<across;j++)
                {
                    int a=i*(across+1)+j,b=a+1,c=a+across+1,d=c+1;
                    foreach(int k in new[]{a,c,b,b,c,d}) faces[f++]=k;
                    foreach(int k in new[]{a,b,c,b,d,c}) faces[f++]=n+k;
                }
                leaf.Clear();
                leaf.vertices=points;
                leaf.triangles=faces;
                leaf.RecalculateNormals();
            }
            void Show(float t,float clock)
            {
                Bend(Pose(t,clock),t);
                Graphics.RenderMesh(new RenderParams(dress){shadowCastingMode=UnityEngine.Rendering.ShadowCastingMode.On,receiveShadows=true},leaf,0,Matrix4x4.identity);
                float close=Mathf.SmoothStep(0,1,(t-walks+.6f)/1.6f)*Mathf.SmoothStep(1,0,(t-ducks+.3f)/1.2f);
                var mark=animal.Position+up*.0035f+front*Mathf.Lerp(.003f,.0065f,close);
                var from=Quaternion.AngleAxis(Mathf.Lerp(-18,-34,close),up)*side;
                game.eyes.nearClipPlane=.01f;
                game.eyes.fieldOfView=Mathf.Lerp(14,10.5f,close);
                game.eyes.transform.SetPositionAndRotation(mark+from*.125f+up*.034f,Quaternion.LookRotation(mark-(mark+from*.125f+up*.034f),up));
                models.Look(game.eyes);
                models.Draw(in animal,true,clock);
                models.Flush();
            }

            var image=new Texture2D(1280,720,TextureFormat.RGB24,false);
            using var film=File.Create(Path.Combine(Folder,"leafturner-film.txt"));
            Log($"leafturner at {centre}, floor within {best:F3}, sun {sun}");
            try
            {
                for(int i=-90;i*step<ends;i++)
                {
                    float t=Mathf.Max(0,i*step);
                    CaveTick(i%30==0);
                    Show(t,20+i*step);
                    yield return Frames(1);
                    if(i<0) continue;
                    Grab(image);
                    var frame=image.EncodeToJPG(93);
                    film.Write(frame,0,frame.Length);
                    foreach(var (label,when) in new[]{("walk",2f),("lift",lifts+3.6f),("duck",ducks+.8f)})
                        if(i==Mathf.RoundToInt(when/step)) Save("leafturner-"+label);
                }
            }
            finally
            {
                UnityEngine.Object.Destroy(image);
                UnityEngine.Object.Destroy(leaf);
                UnityEngine.Object.Destroy(dress);
                rig.Dispose();
                models.Dispose();
                game.enabled=true;
            }
        }

        // Every claw that stands must stay on its spot of ground, walking, turning and lifting.
        static void LeafturnerFooting()
        {
            var build=FaunaModels.Build(FaunaKinds.Leafturner);
            using var rig=new FaunaRig(build);
            rig.MeshAt(0);
            var bones=rig.Skeleton;
            int legs=(bones.Length-LeafturnerMotion.Legs)/3;
            var rows=new Vector4[3*bones.Length];
            var was=new Vector3[legs];
            foreach(var (label,speed,turn,act) in new[]{("walks",.006f,0f,FaunaAct.Free),("turns",.006f,.5f,FaunaAct.Free),("lifts",0f,0f,FaunaAct.Shove),("ducks",0f,0f,FaunaAct.Freeze)})
            {
                var mind=new LeafturnerMotion(bones,5);
                var a=new FaunaContact {Species=FaunaKinds.Leafturner,Id=5,Scale=build.Size,Travel=Vector2.up,Speed=speed,TurnRate=turn,Act=act};
                float slip=0,lip=9,peak=0,least=99,yaw=0;
                Vector3 place=Vector3.zero;
                for(int i=0;i<400;i++)
                {
                    float t=i/60f;
                    if(i>0) { yaw+=turn/60; place+=Quaternion.Euler(0,yaw*Mathf.Rad2Deg,0)*Vector3.forward*(speed/60/build.Size); }
                    a.Phase=2*Mathf.PI*t*speed/(LeafturnerMotion.Stride*build.Size)+.7f;
                    a.ActAge=t;
                    mind.Advance(in a,20+t);
                    mind.Write(rows);
                    int down=0;
                    for(int leg=0;leg<legs;leg++)
                    {
                        int k=LeafturnerMotion.Legs+3*leg+2;
                        var claw=bones[k].Pivot+new Vector3(rows[3*k].w,rows[3*k+1].w,rows[3*k+2].w);
                        var at=place+Quaternion.Euler(0,yaw*Mathf.Rad2Deg,0)*claw;
                        bool stands=claw.y<.0005f;
                        if(stands) down++;
                        if(i>60 && stands && was[leg].y<.0005f) slip=Mathf.Max(slip,(at-was[leg]).magnitude);
                        was[leg]=at;
                    }
                    if(i>60) least=Mathf.Min(least,down);
                    var head=Matrix4x4.identity;
                    for(int k=0;k<3;k++) head.SetRow(k,rows[3*LeafturnerMotion.Head+k]);
                    float y=head.MultiplyPoint3x4(LeafturnerMotion.Lip).y;
                    (lip,peak)=(Mathf.Min(lip,y),Mathf.Max(peak,y));
                }
                string line=FormattableString.Invariant($"{label}: at least {least} of {legs} claws stand, most slip {slip*build.Size*1e6f:F1} micrometres a frame, scoop {lip*build.Size*1000:F2} to {peak*build.Size*1000:F2} mm above the floor");
                Debug.Log("LOOK leafturner "+line);
                File.AppendAllText(Path.Combine(Folder,"leafturner-footing.txt"),line+"\n");
            }
        }
    }
}
