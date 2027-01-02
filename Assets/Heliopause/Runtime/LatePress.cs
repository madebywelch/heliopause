using UnityEngine;

namespace Heliopause
{
    // A walker coasts on for a step after the line was read, and the aim slips off
    // the thing. The press that follows still means that thing, not the lamp in the
    // hand and not a call for the ship.
    public sealed partial class Expedition
    {
        const float LateUse=.6f, LateStep=1.2f, LateTurn=10;
        float lineSeen=float.NegativeInfinity;
        bool lateUse;
        (Slinging act,int row,Shipment job,string prompt,Vector3 eye,Vector3 way) lineSlings;

        // Right after Focus, before anything reads the button.
        void CatchLatePress(Hands k)
        {
            lateUse=false;
            var eye=eyes.transform;
            if(focus is not (Use.None or Use.Return))
            {
                lineSeen=Time.time;
                lineSlings=focus==Use.Freight && freightSlot<0 && slinging!=Slinging.None
                    ? (slinging,slingRow,SlingJob(slinging,slingRow),Prompt,eye.position,eye.forward) : default;
                return;
            }
            if(!k.Down(Act.Use) || focus!=Use.None || Prompt.Length!=0 || Time.time-lineSeen>LateUse) return;
            lateUse=true;
            var was=lineSlings;
            lineSlings=default;
            // The feet may have carried him off it. Whoever looked away meant to.
            // The box must still be the one he read about.
            if(was.act==Slinging.None || !Inventory.OnFoot(this) || !Outside || Build.Active ||
                (eye.position-was.eye).sqrMagnitude>LateStep*LateStep || Vector3.Angle(eye.forward,was.way)>LateTurn ||
                SlingJob(was.act,was.row)!=was.job) return;
            (focus,freightSlot,slinging,slingRow,Prompt)=(Use.Freight,-1,was.act,was.row,was.prompt);
        }

        // The box that hanging or letting down is about. The other two are about all of them.
        Shipment SlingJob(Slinging act,int row) => act switch
        {
            Slinging.Hang=>Freight?.CarriedBy(FreightPeer),
            Slinging.Drop=>Cargo.Slings?.Outer(row),
            _=>null
        };
    }
}
