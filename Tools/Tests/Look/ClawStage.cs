using System.Collections.Generic;
using UnityEngine;
using static UnityEngine.Mathf;
using Tool=Heliopause.Inventory.Tool;

namespace Heliopause
{
    // Nobody can own the multi-tool yet. For a picture it takes the place of a tool of today,
    // which goes on working out of sight. The hold, the tool, its belt picture and the
    // readouts for Dig and Build are the game's own. Those for Scan and Look are samples.
    [DefaultExecutionOrder(32000)]
    sealed class ClawStage : MonoBehaviour
    {
        internal HeldTools Tools;
        internal HeldTools.ClawMode Mode;
        internal bool Film;
        void LateUpdate() => Tools.StageClaw(Mode,Film);
    }

    public sealed partial class HeldTools
    {
        ClawRig staged;
        Panel letters;
        Pose[] hanging;

        internal static Tool Stand(ClawMode mode) => mode switch { ClawMode.Dig=>Tool.Mover, ClawMode.Scan=>Tool.Detector, ClawMode.Look=>Tool.Monocular, _=>Tool.Builder };

        internal void StageClaw(ClawMode mode,bool film)
        {
            if(Current!=(film?Tool.Mover:Stand(mode)) || !mount.gameObject.activeSelf) return;
            if(staged==null)
            {
                staged=ChangeClaw(mode,0);
                letters=new Panel(staged.Screen,game.avionics.Typeface,ink);
                // The earth flies to the nose that one sees.
                mover.Mouth.SetParent(staged.Mouth,false);
                mover.Mouth.localPosition=Vector3.zero;
            }
            items[(int)Current].localScale=Vector3.zero;
            ChangeClaw(mode,Time.deltaTime);
            staged.Fill(film?.35f:mode==ClawMode.Dig?Max(.35f,game.Cutter.Level):.6f);
            var at=game.Cutter.Place;
            staged.Tint(CrashPlume.Lit(CrashPlume.Tint(OceanWorld.World,at.x,at.y,0)));
            HoldClaw(1,Time.deltaTime);
            // The hose of today has pulled the free arm up. Let it hang as it did before.
            var left=cells.Left();
            left.Lent=false;
            left.Grip.Pose(0,0,1);
            var arm=new[]{ left.Grip.Elbow.parent,left.Grip.Elbow,left.Grip.Wrist };
            if(mode!=ClawMode.Dig) hanging=System.Array.ConvertAll(arm,t=>new Pose(t.localPosition,t.localRotation));
            else if(hanging!=null) for(int i=0;i<3;i++) { arm[i].SetLocalPositionAndRotation(hanging[i].position,hanging[i].rotation); arm[i].localScale=Vector3.one; }
            Letters();
            if(film && mode!=ClawMode.Dig) Sample(letters,mode);
            else if(mode==ClawMode.Dig) Draw(letters,game.Cutter);
            else if(mode==ClawMode.Build)
            {
                card.Mount.SetParent(mount,false);
                card.Mount.SetLocalPositionAndRotation(staged.Screen.localPosition,staged.Screen.localRotation);
                letters.Present();
            }
            else Sample(letters,mode);
            if(mode!=ClawMode.Build) card.Mount.localScale=Vector3.zero; else card.Mount.localScale=Vector3.one;
        }

        internal void Sample(Panel p,ClawMode mode)
        {
            void Head(string left,string right) { p.Text(-47,20,left,11,White,false,60); p.Text(28,20,right,10,Cyan,true,38); p.Bar(-47,14,94,.5f,Grid); }
            if(mode==ClawMode.Dig) { Head("DIG","2.0 m"); p.Text(-47,-3,"23.4 m³",15,White,false,80); p.Bar(-47,-22,94,5,Grid); p.Bar(-47,-22,55,5,Cyan); }
            if(mode==ClawMode.Build) { Head("BUILD","ROOM"); p.Text(-47,-3,"FITS",15,Cyan,false,80); p.Text(-47,-23,"STOCK 1230 kg",9,White,false,94); }
            if(mode==ClawMode.Scan)
            {
                Head("SCAN","64 m");
                var c=new Vector2(-24,-9);
                p.Circle(c,19,.8f,Grid); p.Circle(c,10,.6f,Grid); p.Line(c,c+new Vector2(12,14.7f),.9f,Cyan);
                p.Circle(c+new Vector2(-8,7),1,2,Cyan); p.Circle(c+new Vector2(9,-5),1,2,Amber);
                p.Text(4,-2,"IRON",11,Amber,false,44); p.Text(4,-18,"31 m",11,White,false,44);
            }
            if(mode==ClawMode.Look) { Head("LOOK","6 x"); p.Text(-47,-3,"412 m",15,White,false,80); p.Bar(-47,-22,94,.8f,Grid); p.Bar(28,-25,2,7,Cyan); }
            p.Present();
        }

        // A tool that stands by itself, with its letters.
        internal ClawRig Display(Transform parent,ClawMode mode,List<Panel> gone)
        {
            var rig=TakeClaw(parent);
            rig.Rest(mode);
            rig.Fill(.8f);
            Letters();
            var p=new Panel(rig.Screen,game.avionics.Typeface,ink);
            Sample(p,mode);
            gone.Add(p);
            return rig;
        }

        internal bool PrintClaw()
        {
            bool all=true;
            for(int i=0;i<4;i++)
            {
                var image=ClawPortrait((ClawMode)i);
                if(image) portraits[(int)Stand((ClawMode)i)]=image; else all=false;
            }
            return all;
        }
    }
}
