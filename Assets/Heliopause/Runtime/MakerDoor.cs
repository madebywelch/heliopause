using UnityEngine;

namespace Heliopause
{
    // What the glass of a printer says, and what its buttons do just now.
    internal readonly struct DoorReading
    {
        internal readonly string Job, Note, Act, Store;
        internal readonly bool Warn;
        internal DoorReading(string job,string note,bool warn,string act,string store)
        {
            (Job,Note,Warn,Act,Store)=(job,note,warn,act,store);
        }
    }

    // The glass over the window of a printer. The ship's and the large one share it.
    // Millimetres from its middle, like every panel.
    internal sealed class MakerDoor
    {
        internal const float Wide=452, High=168;
        static readonly Rect use=new(-212,-72,204,46), store=new(8,-72,204,46);
        readonly Expedition game;
        readonly Panel panel;
        readonly Material ink;
        readonly Font type;
        string shown;

        internal MakerDoor(Expedition game,Transform mount)
        {
            this.game=game;
            type=game.avionics.Typeface;
            ink=new Material(game.avionics.Graphics);
            panel=new Panel(mount,type,ink);
            Font.textureRebuilt+=Rebuilt;
        }

        // The atlas moved, and the old places of the letters are wrong.
        void Rebuilt(Font font) { if(font==type) shown=null; }

        // In front of the glass, near enough to use it, with all of its middle in view.
        internal bool Legible
        {
            get
            {
                var eye=game.eyes.transform.position-panel.Mount.position;
                float ahead=-Vector3.Dot(eye,panel.Mount.forward);
                if(ahead<=.1f || ahead<Mathf.Abs(Vector3.Dot(eye,panel.Mount.right))*.55f) return false;
                var at=game.eyes.WorldToViewportPoint(panel.Mount.position);
                return at.z>0 && at.x is >.12f and <.88f && at.y is >.08f and <.92f;
            }
        }

        internal void Show(in DoorReading now,in MakerState state,bool aimed,bool full)
        {
            full&=aimed;
            string act=aimed?Hands.Print("E   "+now.Act):now.Act, box=now.Store==null?"":aimed?Hands.Print("F   "+now.Store):now.Store;
            int done=Mathf.RoundToInt(424*state.Done);
            string key=$"{now.Job}/{now.Note}/{act}/{box}/{done}/{aimed}/{full}/{now.Warn}";
            if(key==shown) return;
            type.RequestCharactersInTexture(now.Job+now.Note+act+box+"Hands full E",64);
            ink.mainTexture=type.material.mainTexture;
            shown=key;
            Instruments.KitPane(panel,new Rect(-Wide/2,-High/2,Wide,High));
            panel.Text(-212,46,now.Job,29,CabinLight.Porcelain,false,424);
            panel.Text(-212,13,now.Note,21,now.Warn?CabinLight.Cabin:CabinLight.Rain,false,424);
            if(state.Recipe!=0)
            {
                panel.Bar(-212,-7,424,7,CabinLight.Recess);
                if(done>0) panel.Bar(-212,-7,done,7,state.Starved?CabinLight.Cabin:CabinLight.Sounding);
            }
            if(full) panel.Text(-212,-57,"Hands full",23,CabinLight.Cabin,false,424);
            else
            {
                Instruments.KitButton(panel,use,now.Act,aimed,size:23);
                if(now.Store!=null) Instruments.KitButton(panel,store,box,false,size:23);
            }
            panel.Present();
        }

        internal void Dispose()
        {
            Font.textureRebuilt-=Rebuilt;
            panel.Dispose();
            Object.Destroy(ink);
        }
    }
}
