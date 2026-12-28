namespace Heliopause
{
    // A key that is held, or for tired hands pressed once and pressed again.
    internal struct Latch
    {
        bool on, was;

        internal bool Read(bool held,bool once,bool stop)
        {
            if(held && !was) on=!on;
            was=held;
            if(stop || !once) on=false;
            return once ? on : held;
        }
    }

    public sealed partial class Expedition
    {
        Latch closer;
        Station zoomedAt;
        int zoomFrame=-1;
        bool zoomed;

        // The game stands still behind the menu, so nothing else would turn a
        // new width of the view into a picture.
        internal void ShowView()
        {
            if(Paused && !AtTitle && !Lost && !Pack.Open) eyes.fieldOfView=ViewAngle;
        }

        // Several readers ask in the same frame, and one click is one click.
        // At the helm the button also frees the view and has to be held.
        internal bool Zooming
        {
            get
            {
                if(zoomFrame==UnityEngine.Time.frameCount) return zoomed;
                zoomFrame=UnityEngine.Time.frameCount;
                bool moved=zoomedAt!=Seat;
                zoomedAt=Seat;
                return zoomed=closer.Read(Hands.Held(Act.Inspect) && Cutter?.Ready!=true,Settings.zoomToggle && Seat!=Station.Helm && !Exterior,moved);
            }
        }
    }
}
