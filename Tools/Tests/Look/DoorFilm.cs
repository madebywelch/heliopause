#if UNITY_EDITOR
using System;
using System.Collections;
using System.Collections.Generic;
using System.IO;
using System.Reflection;
using UnityEngine;

namespace Heliopause
{
    // Films the engineering door as a player sees it, with the game, the camera
    // meter and the room images all running. A flash is light that jumps for a
    // frame or two and comes back. It uses nothing newer than the door itself,
    // so an older copy of the game can be filmed the same way.
    public static class DoorFilm
    {
        const BindingFlags Hidden=BindingFlags.Instance|BindingFlags.Public|BindingFlags.NonPublic;
        const int Wide=640, High=360, Cell=10;

        static IEnumerator Frames(int count)
        {
            for(int i=0;i<count;i++) yield return null;
        }

        public static IEnumerator Visit(Expedition game,string folder,Func<RenderTexture> screen,Func<double> dusk)
        {
            Time.captureDeltaTime=1f/60;
            var into=new Texture2D(Wide,High,TextureFormat.RGB24,false);
            void Stand(Vector3 feet,float yaw)
            {
                var body=game.GetComponent<CharacterController>();
                body.enabled=false;
                game.transform.position=feet;
                body.enabled=true;
                Physics.SyncTransforms();
                typeof(Expedition).GetField("yaw",Hidden).SetValue(game,yaw);
                typeof(Expedition).GetField("pitch",Hidden).SetValue(game,3f);
            }
            Color32[] Grab()
            {
                var source=screen();
                var small=RenderTexture.GetTemporary(Wide,High,0,RenderTextureFormat.ARGB32);
                source.filterMode=FilterMode.Bilinear;
                var prior=RenderTexture.active;
                if(SystemInfo.graphicsUVStartsAtTop) Graphics.Blit(source,small,new Vector2(1,-1),Vector2.up);
                else Graphics.Blit(source,small);
                RenderTexture.active=small;
                into.ReadPixels(new Rect(0,0,Wide,High),0,0);
                RenderTexture.active=prior;
                RenderTexture.ReleaseTemporary(small);
                return into.GetPixels32();
            }
            static float[] Cells(Color32[] picture)
            {
                var cells=new float[Wide/Cell*(High/Cell)];
                for(int i=0;i<picture.Length;i++)
                    cells[i/Wide/Cell*(Wide/Cell)+i%Wide/Cell]+=(.299f*picture[i].r+.587f*picture[i].g+.114f*picture[i].b)/(Cell*Cell);
                return cells;
            }
            var places=new (string name,Vector3 from,Vector3 to,float yaw,float turn)[]{
                ("cabin-near",new(.1f,.045f,-4.6f),new(.1f,.045f,-4.6f),180,0),
                ("cabin-far",new(.2f,.045f,-2.4f),new(.2f,.045f,-2.4f),180,0),
                ("engine-near",new(.1f,.045f,-6.6f),new(.1f,.045f,-6.6f),0,0),
                ("engine-far",new(0,.045f,-8.4f),new(0,.045f,-8.4f),0,0),
                ("walk-aft",new(.05f,.045f,-4.4f),new(.05f,.045f,-7.4f),180,0),
                ("walk-forward",new(.05f,.045f,-7.4f),new(.05f,.045f,-4.0f),0,0),
                ("turn-lobby",new(.2f,.045f,-4.3f),new(.2f,.045f,-4.3f),150,90)};
            float worst=0;
            foreach(var (hour,lit) in new[]{("day",true),("dusk",true),("dark",false)})
            {
                if(hour=="dusk") BinarySystem.Reset(BinarySystem.Time+dusk());
                if(!lit) foreach(string circuit in new[]{"Cabin","Deck","Galley"}) game.systems.Toggle(circuit);
                foreach(var (name,from,to,yaw,turn) in places)
                {
                    if(game.Bay.Door.Open) game.Bay.Door.Toggle();
                    Stand(from,yaw);
                    yield return Frames(130);
                    var film=new List<Color32[]>();
                    var cells=new List<float[]>();
                    for(int f=0;f<200;f++)
                    {
                        // Open, walk through or turn, then shut it behind you.
                        if(f is 4 or 120) game.Bay.Door.Toggle();
                        float t=Mathf.SmoothStep(0,1,Mathf.InverseLerp(40,110,f));
                        Stand(Vector3.Lerp(from,to,t),yaw+turn*t);
                        yield return null;
                        yield return new WaitForEndOfFrame();
                        film.Add(Grab());
                        cells.Add(Cells(film[^1]));
                    }
                    int flashes=0, at=1, most=0, jump=1;
                    float step=0, strongest=0;
                    for(int f=1;f<cells.Count-2;f++)
                    {
                        float mean=0;
                        int flashing=0;
                        for(int c=0;c<cells[f].Length;c++)
                        {
                            float up=cells[f][c]-cells[f-1][c];
                            mean+=up;
                            foreach(int later in new[]{1,2})
                            {
                                float back=cells[f+later-1][c]-cells[f+later][c];
                                if(up*back<=0 || Mathf.Min(Mathf.Abs(up),Mathf.Abs(back))<6 ||
                                    Mathf.Abs(cells[f+later][c]-cells[f-1][c])>3) continue;
                                flashing++;
                                strongest=Mathf.Max(strongest,Mathf.Min(Mathf.Abs(up),Mathf.Abs(back)));
                                break;
                            }
                        }
                        mean=Mathf.Abs(mean)/cells[f].Length;
                        if(mean>step) { step=mean; jump=f; }
                        flashes+=flashing;
                        if(flashing>most) { most=flashing; at=f; }
                    }
                    worst=Mathf.Max(worst,step);
                    Debug.Log(FormattableString.Invariant($"LOOK film {hour} {name}: largest whole picture step {step:F2} in frame {jump}, {flashes} flashing cells, most {most} in frame {at}, strongest {strongest:F1}"));
                    if(most>=20) Sheet("flash",at);
                    if(step>=2) Sheet("step",Mathf.Max(jump,1));
                    void Sheet(string what,int frame)
                    {
                        var sheet=new Texture2D(4*Wide,High,TextureFormat.RGB24,false);
                        for(int i=0;i<4;i++) sheet.SetPixels32(i*Wide,0,Wide,High,film[Mathf.Min(frame-1+i,film.Count-1)]);
                        File.WriteAllBytes(Path.Combine(folder,$"film-{hour}-{name}-{what}.png"),sheet.EncodeToPNG());
                        UnityEngine.Object.Destroy(sheet);
                    }
                }
            }
            UnityEngine.Object.Destroy(into);
            Debug.Log(FormattableString.Invariant($"LOOK film worst whole picture step {worst:F2}"));
            // Plain walking through the frame moves the picture by about six.
            if(worst>7) Debug.LogError("The light jumps at the engineering door");
        }
    }
}
#endif
