using UnityEngine;
using UnityEngine.InputSystem;

namespace Heliopause
{
    // A virtual pointer keeps the OS mouse locked. Entering or leaving
    // instrument focus never warps the mouse or feeds a warp delta to look.
    public sealed class HelmPointer
    {
        public bool Free { get; private set; }
        Vector2 cursor;
        bool hot;

        public void Release()
        {
            Free=false;
            hot=false;
        }

        public string Use(Expedition game,Mouse mouse,Keyboard keyboard)
        {
            var camera=game.eyes;
            bool free=keyboard!=null && keyboard.leftAltKey.isPressed && mouse!=null;
            bool changed=free!=Free;
            Free=free;
            var bounds=camera.pixelRect;
            if(!free || changed) cursor=bounds.center;
            else
            {
                cursor+=mouse.delta.ReadValue();
                cursor.x=Mathf.Clamp(cursor.x,bounds.xMin,bounds.xMax-1);
                cursor.y=Mathf.Clamp(cursor.y,bounds.yMin,bounds.yMax-1);
            }
            var ray=camera.ScreenPointToRay(cursor);
            var target=game.avionics.PointAt(camera.transform.position,ray.direction,
                mouse!=null && mouse.leftButton.wasPressedThisFrame,
                mouse!=null && mouse.leftButton.isPressed && !changed);
            hot=target!=null;
            return target;
        }

        public void Draw(float scale)
        {
            if(!Free || scale<=0) return;
            float x=cursor.x/scale;
            float y=(Screen.height-cursor.y)/scale;
            var restore=GUI.color;
            var white=Texture2D.whiteTexture;
            GUI.color=new Color(.01f,.04f,.06f,.9f);
            GUI.DrawTexture(new Rect(x-9,y-2,18,4),white);
            GUI.DrawTexture(new Rect(x-2,y-9,4,18),white);
            GUI.color=hot ? new Color(1,.70f,.25f) : Color.white;
            GUI.DrawTexture(new Rect(x-8,y-1,16,2),white);
            GUI.DrawTexture(new Rect(x-1,y-8,2,16),white);
            GUI.color=restore;
        }
    }
}
