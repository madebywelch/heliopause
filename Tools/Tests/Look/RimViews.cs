using System;
using System.Collections;
using System.IO;
using UnityEditor;
using UnityEngine;
using UnityEngine.InputSystem;

namespace Heliopause
{
    // Out of a dug pit with the eyes of the wearer as a film, then once more with
    // pictures from the side. Says for every frame how the gloves lie on the ground.
    // ffmpeg -f mjpeg -framerate 60 -i rim-hold-film.txt -pix_fmt yuv420p rim-hold.mp4
    public static partial class LookViews
    {
        static Outfit climber=Outfit.Field;

        [LookView("rim-hold")]
        static IEnumerator RimHold(Vector3 spot,Vector3 light)
        {
            deadline+=600;
            yield return Home();
            game.Wear(climber);
            game.Pack.Reset();
            bool sleeves=Only=="power-sleeves";
            if(!sleeves) game.Pack.Use(game,game.Pack.GripIndex);
            var (_,yaw)=ClawLight();
            var start=new Vector3(-15*Mathf.Sign(game.Hull.Port.Seat.x),0,-4);
            if(sleeves)
            {
                Helmet(false);
                Resize(1920,1080);
                Place(start+Vector3.back*7,yaw);
                Face(yaw,82);
                yield return Frames(90);
                for(int i=1;i<=12;i++) { Face(yaw-i*4,82); yield return Frames(1); }
                Save("sleeves-1-standing");
                yield return TakeMultiTool();
                SetMode(HeldTools.ClawMode.Dig);
                Face(yaw,81);
                yield return Frames(60);
                Squeeze(UnityEngine.InputSystem.LowLevel.MouseButton.Left);
                for(int i=0;i<36;i++) { Face(yaw+i,81); Press(); yield return Frames(1); }
                Save("sleeves-2-digging");
                Squeeze(null);
                Press();
                yield return Frames(12);
            }
            Place(start,yaw);
            yield return Frames(60);
            var p=game.Rotation*Ground(start);
            var centre=new Unity.Mathematics.double3(game.Latitude*OceanWorld.Radius+p.x,
                game.Local.Position.y+p.y-1.34,game.SurfaceAngle*OceanWorld.Radius+p.z);
            if(!GroundLedger.Submit(new GroundChange(GroundKind.Dig,GroundForm.Plane,centre,default,2,0,(uint)game.EcologyTime)))
                throw new InvalidOperationException("Pit rejected");
            yield return Frames(120);
            float prior=Time.captureDeltaTime;
            Time.captureDeltaTime=1f/60;
            if(sleeves)
            {
                // Start the normal hoist on a reachable section of the actual rim.
                var motor=game.GetComponent<CharacterController>();
                for(int j=0;j<72;j++)
                {
                    float way=yaw+j*5;
                    var forward=Quaternion.Euler(0,way,0)*Vector3.forward;
                    for(float r=1.1f;r<2.4f;r+=.05f)
                    {
                        var feet=Ground(start+forward*r)+Vector3.up*.04f;
                        if(!Ledge.Find(feet,Vector3.up,forward,.38f,1.32f,motor.radius,1.3f,out var lip)
                            || lip.Stand.y-feet.y<.8f) continue;
                        Stand(feet,way,61);
                        Call(game.Feet,"Reach",lip);
                        yield return Frames(14);
                        if((float)Get(game.Feet,"clasp")<=0) throw new InvalidOperationException("Missed grip");
                        Save("sleeves-3-rim");
                        yield return Frames(90);
                        Time.captureDeltaTime=prior;
                        game.Pack.Reset();
                        yield break;
                    }
                }
                throw new InvalidOperationException("No reachable edge");
            }
            var skin=new Mesh();
            // Lowest point of a glove over the ground below it, in mm, and its middle in the view.
            (float gap,Vector2 seen) Glove(Transform wrist)
            {
                var hand=wrist.Find("Working hand");
                if(!hand || !hand.gameObject.activeSelf) return (9999,-Vector2.one);
                var drawn=hand.GetComponent<SkinnedMeshRenderer>();
                drawn.BakeMesh(skin,true);
                var place=Matrix4x4.TRS(hand.position,hand.rotation,Vector3.one);
                var up=game.transform.up;
                var points=skin.vertices;
                float least=10;
                var middle=Vector3.zero;
                int n=0;
                for(int i=0;i<points.Length;i+=7,n++)
                {
                    var at=place.MultiplyPoint3x4(points[i]);
                    middle+=at;
                    if(Physics.Raycast(at+up*1.2f,-up,out var ground,3,Physics.DefaultRaycastLayers,QueryTriggerInteraction.Ignore))
                        least=Mathf.Min(least,Vector3.Dot(at-ground.point,up));
                }
                var view=game.eyes.WorldToViewportPoint(middle/n);
                return (least*1000,view.z>0 ? view : -Vector2.one);
            }
            var image=new Texture2D(1280,720,TextureFormat.RGB24,false);
            bool climbed=false;
            for(int go=0;go<2;go++)
            {
                climbed=false;
                int held=0, shown=0, sunk=0;
                float deepest=0;
                for(int j=0;j<12 && !climbed;j++)
                {
                    float way=yaw+j*30;
                    Press();
                    Place(start,way);
                    Face(way,28);
                    yield return Frames(20);
                    using var film=go==0 ? File.Create(Path.Combine(Folder,"rim-hold-film.txt")) : null;
                    int after=0, frame=0;
                    for(int i=0;i<200 && after<45;i++)
                    {
                        if(i==65 && !climbed) Press(Key.W,Key.Space); else if(after==0) Press(Key.W); else Press();
                        yield return Frames(1);
                        if(film!=null && i>30) { Grab(image); film.Write(image.EncodeToJPG(92)); }
                        float clasp=(float)Get(game.Feet,"clasp");
                        if(clasp>0)
                        {
                            climbed=true;
                            frame++;
                            var (a,left)=Glove(game.Feet.LeftWrist);
                            var (b,right)=Glove(game.Feet.RightWrist);
                            bool In(Vector2 v) => v.x is >0 and <1 && v.y is >0 and <1;
                            bool down=clasp>=1;
                            if(down && a<25 && b<25) { held++; if(In(left) && In(right)) shown++; }
                            if(Mathf.Min(a,b)<-15) sunk++;
                            deepest=Mathf.Min(deepest,Mathf.Min(a,b));
                            Debug.Log(FormattableString.Invariant($"RIM {go} {frame} clasp {clasp:F2} gap {a:F0} {b:F0} mm view {left.x:F2},{left.y:F2} {right.x:F2},{right.y:F2}"));
                            if(go==0 && frame is 4 or 10 or 16 or 22 or 28) Save("rim-hold-eyes-"+frame);
                            if(go==1 && frame is 3 or 6 or 12 or 24)
                            {
                                var body=game.transform;
                                var look=body.position+body.up*1.05f+body.forward*.35f;
                                Helmet(true);
                                yield return Still("rim-hold-side-"+frame,look+body.right*1.9f+body.up*.55f+body.forward*.9f,look,body.up,48);
                                Helmet(false);
                            }
                        }
                        else if(climbed) after++;
                    }
                }
                if(!climbed) throw new InvalidOperationException("Missed pit rim");
                Debug.Log(FormattableString.Invariant($"RIM {go} held {held/60f:F2} s, in view {shown/60f:F2} s, frames in soil {sunk}, deepest {deepest:F0} mm"));
            }
            Press();
            Time.captureDeltaTime=prior;
        }
    }
}
