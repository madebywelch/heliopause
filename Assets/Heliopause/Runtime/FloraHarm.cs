using UnityEngine;

namespace Heliopause
{
    // Stature, stem and flesh of one line at full size, in metres. Soft runs
    // from timber at 0 to herbs at 1. Fungi have no fibre at all and lie beyond.
    internal readonly struct FloraBody
    {
        internal readonly float Height, Stem, Pulp, Soft, Stiff;

        internal FloraBody(float height,float stem,float pulp,float soft,float stiff)
        {
            Height=height;
            Stem=stem;
            Pulp=pulp;
            Soft=soft;
            Stiff=stiff;
        }

        internal static readonly FloraBody Fungus=new(.16f,.009f,.064f,2,1);

        // Kilonewtons at bumper height that fold the stem, from its bending
        // moment. Green timber fails at 50 MPa, a fleshy stalk at a few kPa.
        internal float Hold(float scale)
        {
            float r=Stem*scale;
            return 50000*Mathf.Exp(-9*Mathf.Min(1,Soft))*.785f*r*r*r/.4f;
        }

        // What a vehicle can bring to bear. Grip, and momentum spent over a metre.
        internal static float Push(float kilograms,float gravity,float speed) =>
            kilograms*(.8f*gravity+.5f*speed*speed)*.001f;

        internal const float Shove=8; // Kilonewtons behind a full sweep
    }

    // One plant after everything that has passed over it. Worked out from the
    // marks under its root and the shared clock, so it needs no state of its own.
    internal struct FloraHarm
    {
        // Spans of the plant's own life. A sedge lives twelve minutes, a fern
        // forty. Pace stretches the whole course of decay and return.
        internal const float Pace=1, Dry=1, Crumble=2, Gone=3, Back=4.5f;

        internal float set,lean,recover,hinge,dead,lost;
        internal int since,struck;
        internal byte way;
        internal bool snapped;

        internal readonly bool Any => set+lean>0 || dead>0 || lost>0;
        internal readonly bool Dead => dead>0;

        // Pressure on the glass, independent of the sweep above it.
        internal static bool Cracked(in FloraTread.Mark mark,uint site) =>
            mark.press>FloraTread.Tread+120*OceanWorld.Hash(site);

        static float Ease(float from,float to,float x)
        {
            float t=Mathf.Clamp01((x-from)/(to-from));
            return t*t*(3-2*t);
        }

        internal static FloraHarm From(in FloraTread.Mark m,in FloraBody body,float scale,float water,float life,uint site,int now)
        {
            var harm=default(FloraHarm);
            if(!m.Live) return harm;
            float span=life*Pace*FloraTread.Ticks, idle=Mathf.Max(0,now-m.last)/span;
            if(idle>=Back) return harm;
            float luck=.78f+.44f*((site&1023)*.618034f%1), other=(site&1023)*.754878f%1;
            float press=m.press/(float)FloraTread.Full, sweep=m.sweep/(float)FloraTread.Full;
            float stem=body.Stem*scale, height=body.Height*scale, thick=2*Mathf.Max(stem,body.Pulp*scale);

            // A tyre bursts thick soft tissue. A thin blade only lies down.
            float burst=press*body.Soft*Ease(.003f,.010f,thick)/.35f;
            // A stem laid flat bends round its own length. Young shoots are
            // greener than old wood and stretch farther before they snap.
            bool yields=body.Hold(scale)<=FloraBody.Shove*Mathf.Max(press,sweep);
            float under=Ease(.16f,.34f,height)*Mathf.Min(1,1.5f*sweep);
            float strain=1.57f*stem/Mathf.Max(.01f,height);
            float limit=.045f*Mathf.Pow(.01f/Mathf.Max(.002f,stem),.6f)*(.85f+.3f*water)/(body.Stiff*body.Stiff);
            // A woody stem slips aside from a boot. Only a wheel stands on it.
            float stamp=m.press>FloraTread.Tread?press:press*Mathf.Min(1,body.Soft);
            float snap=yields?Mathf.Max(1.5f*stamp,under)*strain/limit:0;
            // Even grass wears out. Wet turf shears off its roots sooner.
            float crush=Mathf.Max(burst,snap)*luck;
            float turf=luck/(FloraTread.Pass*Mathf.Lerp(5,3,water)), worn=m.Trod(life)*turf;
            bool scorched=(m.way&FloraTread.Scorched)!=0;

            (harm.since,harm.struck)=(m.last,m.Struck(life));
            harm.way=(byte)(m.way&(FloraTread.Headings-1));
            float down=yields?Mathf.Max(Ease(.10f,.52f,stamp),under):.12f*under;
            if(crush+worn<1 && !scorched)
            {
                worn=Mathf.Min(1,worn);
                harm.set=down*(.12f+.3f*worn)*(1-Ease(.6f,1.4f,idle));
                harm.lean=down-harm.set;
                harm.recover=FloraTread.Ticks*Mathf.Lerp(4,150,body.Soft)*(.8f+.5f*water)*(1+2*worn);
                return harm;
            }
            if(idle>=Gone)
            {
                harm.lost=1-Ease(Gone,Back,idle);
                return harm;
            }
            harm.snapped=snap>burst;
            // What wore out lived until the wheel that was one too many.
            if(crush<1 && !scorched)
            {
                float last=m.Trod(life)>m.wear?0:m.fresh*turf;
                if(crush+worn-last<1) harm.struck=m.last;
                else if(crush<.1f) harm.struck=m.last-m.tired;
            }
            float rot=Mathf.Max(0,now-harm.struck)/span;
            harm.set=Mathf.Max(down,scorched?.8f:0);
            harm.dead=Mathf.Clamp((rot+(scorched?.8f*Dry:0))/Gone,.001f,1);
            // The belly folds a stem at its own height, the wheel at the root.
            // A woody stub is left even then.
            if(harm.snapped || press<.3f) harm.hinge=(press<.5f?.13f:.07f)+.11f*other;
            // Trodden to bits, then rotted away. What a plate took down with it
            // into loose ground is gone at once.
            harm.lost=m.press==FloraTread.Buried && m.trod>7*FloraTread.Pass ? 1 : 1-(1-.97f*Ease(1.5f,2.8f,worn))*(1-Ease(Crumble,Gone,rot));
            return harm;
        }

        internal readonly float Lie(double now) => lean<=0 ? set :
            set+lean*Mathf.Exp(-(float)System.Math.Max(0,now*FloraTread.Ticks-since)/recover);

        // The pose a scanner's ray meets.
        internal readonly Quaternion Lay(Quaternion rotation,double now)
        {
            float a=way*(2*Mathf.PI/FloraTread.Headings);
            return Quaternion.AngleAxis(84*Lie(now),new Vector3(Mathf.Cos(a),0,-Mathf.Sin(a)))*rotation;
        }

        // Shares the exact integers of one float with the mutation. Six bits
        // each for the fold, its heading and decay, three for the hinge.
        internal readonly float Pack(float mutation,double now) => mutation+
            4*(Mathf.RoundToInt(63*Mathf.Clamp01(Lie(now)))+64*(way+64*(Mathf.Min(7,Mathf.RoundToInt(hinge/.06f))+8*
                (dead>0?1+Mathf.RoundToInt(62*dead):0))));
    }
}
