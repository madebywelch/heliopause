using System;
using System.Collections;
using UnityEditor;
using UnityEngine;
using UnityEngine.InputSystem;

namespace Heliopause
{
    // Takes the pictures that ChatStage asks for.
    public static partial class LookViews
    {
        static void ChatSize(int width,int height)
        {
            var sizes=Type.GetType("UnityEditor.GameViewSizes,UnityEditor");
            var instance=typeof(ScriptableSingleton<>).MakeGenericType(sizes).GetProperty("instance",Static).GetValue(null);
            var group=sizes.GetProperty("currentGroup",Instance).GetValue(instance);
            var kind=Type.GetType("UnityEditor.GameViewSizeType,UnityEditor");
            var size=Activator.CreateInstance(Type.GetType("UnityEditor.GameViewSize,UnityEditor"),Enum.Parse(kind,"FixedResolution"),width,height,"Chat "+width);
            group.GetType().GetMethod("AddCustomSize",Instance).Invoke(group,new[]{size});
            view.GetType().GetProperty("selectedSizeIndex",Instance).SetValue(view,(int)group.GetType().GetMethod("GetTotalCount",Instance).Invoke(group,null)-1);
        }

        static IEnumerator Chat(Vector3 light)
        {
            deadline+=2400;
            var hud=game.GetComponent<Instruments>();
            hud.enabled=true;
            typeof(Instruments).GetProperty("ShowFps").SetValue(hud,false);
            IEnumerator Both(string label)
            {
                foreach(var (w,h) in new[]{(2974,1466),(1280,800)})
                {
                    ChatSize(w,h);
                    yield return Frames(40);
                    while(ShaderUtil.anythingCompiling) yield return Frames(1);
                    yield return Frames(10);
                    Save($"{label}-{w}x{h}");
                }
            }
            void Stand()
            {
                float lit=light.x>0?1:-1,sunward=Mathf.Atan2(light.x,light.z)*Mathf.Rad2Deg;
                Place(new Vector3(lit*15,0,-4),sunward+140);
            }
            yield return new ChatStage
            {
                game=game,Both=Both,Frames=Frames,Tap=Tap,Press=Press,Stand=Stand
            }.Play();
        }
    }
}
