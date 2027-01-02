using System;
using System.Collections;
using System.IO;
using Unity.Collections;
using UnityEngine;
using UnityEngine.InputSystem;
using Tool=Heliopause.Inventory.Tool;

namespace Heliopause
{
    public static partial class LookViews
    {
        [LookView("belt-draw")]
        static IEnumerator BeltDraw(Vector3 spot,Vector3 light)
        {
            game.Settings.music=0;
            yield return Home();
            game.Wear(Outfit.Field);
            Helmet(false);
            game.Settings.hud=true;
            game.GetComponent<Instruments>().enabled=true;
            var belt=new[]{Tool.Grip,Tool.Foam,Tool.Lamp,Tool.Cartridge,Tool.Builder,Tool.None};
            var pack=game.Pack;
            void ResetBelt()
            {
                pack.Reset();
                pack.Store.Clear();
                for(int i=0;i<5;i++) pack.Store.Slots[i]=ItemStack.Of(belt[i]);
                pack.Store.Revision++;
                Set(game,"suitSeconds",(double)Outfits.Of(game.Outfit).Tank*.5);
            }
            var sun=SolarSystem.Observe(game).Direction;
            float yaw=Mathf.Atan2(-sun.x,-sun.z)*Mathf.Rad2Deg+40;
            var start=spot-Quaternion.Euler(0,yaw,0)*Vector3.forward*5;
            ResetBelt();
            Place(start,yaw);
            Face(yaw,8);
            yield return Frames(60);
            Time.captureDeltaTime=1f/30;
            float volume=AudioListener.volume;
            if(!AudioRenderer.Start()) throw new InvalidOperationException("No audio");
            AudioListener.volume=game.Settings.volume;
            Debug.Log($"LOOK belt Hz {AudioSettings.outputSampleRate} {AudioSettings.speakerMode}");
            try
            {
                IEnumerator Film(string label,int[] keys,int gap)
                {
                    ResetBelt();
                    using var film=File.Create(Path.Combine(Folder,label+".mjpeg.txt"));
                    using var sound=new BinaryWriter(File.Create(Path.Combine(Folder,label+".pcm.txt")));
                    for(int frame=-15;frame<keys.Length*gap+15;frame++)
                    {
                        if(frame>=0 && frame%gap==0 && frame/gap<keys.Length) Press(Key.Digit1+keys[frame/gap]);
                        else Press();
                        yield return Frames(1);
                        int n=AudioRenderer.GetSampleCountForCaptureFrame();
                        using var buffer=new NativeArray<float>(2*n,Allocator.Temp);
                        if(n==0 || !AudioRenderer.Render(buffer)) throw new InvalidOperationException("Missing audio");
                        foreach(float sample in buffer) sound.Write((short)Mathf.Clamp(sample*32767,-32768,32767));
                        film.Write(Jpeg());
                        if(label=="belt" && frame>=0 && frame%gap==17) Save("belt-"+frame/gap+"-"+pack.Held);
                    }
                }
                // Six presses, ending with the second press of Builder to stow.
                int[] six={0,1,2,3,4,4};
                yield return Film("belt",six,24);
                // Ten changes in five seconds.
                yield return Film("ten",new[]{0,2,0,1,2,0,4,0,2,0},15);
                // The other version for Robert: the hand alone, whatever it holds.
                var silent=new Takes("None",0);
                object steel=Part<Takes>(game.sounds,"steel"), glass=Part<Takes>(game.sounds,"glass");
                Set(game.sounds,"steel",silent);
                Set(game.sounds,"glass",silent);
                yield return Film("hand",six,24);
                Set(game.sounds,"steel",steel);
                Set(game.sounds,"glass",glass);
            }
            finally { AudioRenderer.Stop(); AudioListener.volume=volume; }
            var roots=Part<Transform[]>(game.Tools,"items");
            // First vertex inside the view frustum. Does not test occlusion.
            bool Seen(Tool tool)
            {
                if(tool==Tool.None || game.Tools.Current!=tool) return false;
                foreach(var filter in roots[(int)tool].GetComponentsInChildren<MeshFilter>())
                {
                    if(!filter.sharedMesh || !filter.sharedMesh.isReadable || !filter.GetComponent<Renderer>().enabled) continue;
                    var matrix=game.eyes.projectionMatrix*game.eyes.worldToCameraMatrix*filter.transform.localToWorldMatrix;
                    foreach(var p in filter.sharedMesh.vertices)
                    {
                        var v=matrix*new Vector4(p.x,p.y,p.z,1);
                        if(v.w>0 && Mathf.Abs(v.x)<v.w && Mathf.Abs(v.y)<v.w && Mathf.Abs(v.z)<v.w) return true;
                    }
                }
                return false;
            }
            using var table=new StreamWriter(Path.Combine(Folder,"belt.csv"));
            var hud=game.GetComponent<Instruments>();
            var relay=Part<AudioSource>(game.sounds,"relay");
            var glove=Part<AudioSource>(game.sounds,"claw");
            var waiting=Part<bool[]>(game.Hands,"waiting");
            table.WriteLine("walk,quick,from,to,mark,oldGone,seen,held,settled,sound,ready");
            foreach(bool walk in new[]{false,true})
            foreach(bool quick in new[]{false,true})
            for(int a=0;a<6;a++)
            for(int b=0;b<6;b++)
            {
                if(a==b) continue;
                ResetBelt();
                Place(start,yaw);
                Face(yaw,8);
                void Step(int slot)
                {
                    if(slot==5) { if(walk) Press(Key.W); else Press(); }
                    else if(walk) Press(Key.W,Key.Digit1+slot);
                    else Press(Key.Digit1+slot);
                }
                Step(5);
                yield return Frames(8);
                Step(a);
                yield return Frames(1);
                Step(5);
                yield return Frames(quick?1:8);
                int mark=-1,gone=-1,seen=-1,held=-1,up=-1,soundAt=-1,ready=-1;
                var previous=(OneShots.Shot[])OneShots.Recent.Clone();
                // A bottle is consumed by its shortcut. It returns automatically.
                bool expiry=a==3 && b==5;
                for(int i=0;i<(expiry?45:10);i++)
                {
                    Step(i>0 || expiry?5:b==5?a:b);
                    yield return Frames(1);
                    var shown=Part<(Tool item,int slot,GripMode mode,bool level)>(hud,"visorHand");
                    if(mark<0 && shown.item==belt[b] && shown.slot==(b==5?-1:b)) mark=i;
                    for(int j=0;j<previous.Length;j++)
                    {
                        var shot=OneShots.Recent[j];
                        if(soundAt<0 && (shot.source==relay || shot.source==glove) && shot.until!=previous[j].until)
                            soundAt=i;
                    }
                    // First unblocked action binding. Targets and resources are separate.
                    Act action=b switch { 0=>Act.Dig, 1=>Act.Click, 4=>Act.Place, _=>Act.Use };
                    if(ready<0 && pack.Held==belt[b] && (b==3 || b==5 ||
                        !waiting[(int)action] && !game.Hands.ToolInput &&
                        (b!=1 || game.Tools.Spout))) ready=i;
                    if(gone<0 && !Seen(belt[a])) gone=i;
                    if(seen<0 && Seen(belt[b])) seen=i;
                    if(held<0 && pack.Held==belt[b]) held=i;
                    if(up<0 && game.Tools.Current==belt[b] && (b==5 ||
                        Part<float>(game.Tools,"lift")>=1 && Part<float>(game.Tools,"change")>=1)) up=i;
                }
                table.WriteLine($"{walk},{quick},{belt[a]},{belt[b]},{mark},{gone},{seen},{held},{up},{soundAt},{ready}");
            }
            Press();
            Time.captureDeltaTime=0;
        }
    }
}
