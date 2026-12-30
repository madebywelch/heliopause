using System;
using System.Collections;
using System.Collections.Generic;
using UnityEditor;
using UnityEngine;
using static Heliopause.FreightCase;

namespace Heliopause
{
    // A concept, not a part of the game: what hp-h921g would look like when a pilot lets the
    // relay go beside Swift. HELIOPAUSE_SHIP=Swift HELIOPAUSE_LOOK_VIEWS=tether-satellite
    public static partial class LookViews
    {
        // The case is the freight case of the game. A leaf covers one long side of it and
        // turns out about the upright edge, so both together are as wide as three cases.
        const float LeafWide=.44f, LeafTall=.30f;

        static Transform Relay(Transform parent,float open)
        {
            var root=FreightCase.Build(parent);
            root.name="Relay";
            FreightCase.Grip(root,1);
            Material Coat(string label,HullFinish.Kind kind,uint hex,float rough) =>
                HullFinish.Create(label,kind,HullFinish.Place.Case,HullFinish.Rgb(hex),HullFinish.Rgb(hex),0,rough,0);
            var paints=new[]{ Coat("Leaf backing",HullFinish.Kind.Composite,0x34383a,.6f), Coat("Leaf frame",HullFinish.Kind.Metal,0xaab2b4,.34f),
                FreightCase.Lens("Leaf cell",0x141b2c,.86f,0), Coat("Leaf latch",HullFinish.Kind.Paint,0xe07230,.4f),
                Coat("Leaf silver",HullFinish.Kind.Metal,0xd8dad6,.3f), Coat("Leaf wire",HullFinish.Kind.Rubber,0x9c2a1c,.6f),
                Coat("Spring brass",HullFinish.Kind.Metal,0xc9a45a,.36f), Coat("Cloth tape",HullFinish.Kind.Cloth,0xc9c2ae,.9f) };
            const int Back=0, Frame=1, Cell=2, Latch=3, Silver=4, Wire=5, Brass=6, Tape=7;
            var up=Quaternion.Euler(-90,0,0);
            var across=Quaternion.Euler(0,90,0);
            // One leaf runs from its hinge at zero along +X, cells towards -Z.
            var c=new FreightCasting();
            float w=LeafWide*1000, h=LeafTall*1000;
            c.Body(Back,new(w/2+8,0,2),w-6,h-6,4,5,1);
            for(int s=-1;s<=1;s+=2)
            {
                c.Body(Frame,new(w/2+8,s*(h/2-4),0),9,12,w,2.5f,1,across);
                c.Body(Frame,new(w/2+8+s*(w/2-4),0,0),9,12,h-10,2.5f,1,up);
                c.Body(Back,new(w/2+8+s*w*.22f,0,7),12,7,h-12,2.5f,1,up);
                // Rivets in the corners, and the tab a glove pulls.
                for(int k=-1;k<=1;k+=2) c.Body(Silver,new(w/2+8+s*(w/2-4),k*(h/2-4),-6.5f),6,6,3,3,1);
            }
            c.Body(Latch,new(w+18,0,0),26,58,5,8,2);
            c.Body(Back,new(w+20,0,-3),9,34,2,4,.8f);
            const int cols=5, rows=3;
            float cw=(w-22)/cols, ch=(h-22)/rows;
            for(int i=0;i<cols;i++) for(int j=0;j<rows;j++)
            {
                // Laid by hand: none is quite true to the next.
                float lean=.35f*Mathf.Sin(i*5.1f+j*3.7f);
                var at=new Vector3(8+11+cw*(i+.5f),(j-(rows-1)*.5f)*ch,-2);
                var q=Quaternion.Euler(lean,lean*.8f,lean);
                c.Body(Cell,at,cw-4,ch-4,3,5,.7f,q);
                for(int b=-1;b<=1;b+=2) c.Body(Silver,at+new Vector3(b*cw*.22f,0,-1.8f),2.2f,ch-3,.8f,.6f,.2f,q);
            }
            // Three knuckles and a wound spring.
            for(int k=-1;k<=1;k++)
            {
                c.Body(Frame,new(0,k*105,4),15,15,44,7.5f,1.5f,up);
                c.Body(Frame,new(14,k*105,5),26,40,4,4,1);
            }
            for(int k=0;k<9;k++) c.Body(Brass,new(0,-66+k*3.4f,4),19,19,2.4f,9.5f,.8f,up);
            for(int k=0;k<9;k++) c.Body(Brass,new(0,38+k*3.4f,4),19,19,2.4f,9.5f,.8f,up);
            var leaf=new Stamp("Relay leaf",c,paints);
            for(int s=0;s<2;s++)
            {
                // The front one opens to the left, the back one to the right. Both face the front.
                var hinge=new GameObject("Hinge").transform;
                hinge.SetParent(root,false);
                hinge.localPosition=new Vector3(s==0?-.252f:.252f,-.03f,s==0?-.10f:.10f);
                hinge.localRotation=s==0 ? Quaternion.Euler(0,180-open,0)*Quaternion.Euler(0,0,180) : Quaternion.Euler(0,open-180,0);
                leaf.Instance(hinge);
            }

            // On the lid: a cross of four blades cut from a steel rule, and what holds them.
            c.Body(Back,new(0,208,0),92,92,16,12,3,up);
            c.Body(Frame,new(0,219,0),50,50,12,25,3,up);
            c.Body(Latch,new(0,227,0),16,16,6,8,2,up);
            for(int k=0;k<4;k++)
            {
                var turn=Quaternion.Euler(0,45+90*k,0);
                var lift=turn*Quaternion.Euler(-24,0,0);
                c.Body(Brass,new Vector3(0,216,0)+lift*new Vector3(0,0,175),13,1.2f,300,.6f,.2f,lift);
                c.Body(Tape,new Vector3(0,216,0)+lift*new Vector3(0,0,322),15,2.4f,16,1.1f,.4f,lift);
                c.Body(Silver,new Vector3(0,219,0)+turn*new Vector3(0,0,30),7,7,8,3.5f,1,up);
            }
            // Two straps of cloth tape where somebody was not sure of the bolts.
            for(int s=-1;s<=1;s+=2) c.Body(Tape,new(s*34,217,0),14,2,104,.9f,.3f);
            // The leads run from the leaves over the edge of the lid.
            for(int s=-1;s<=1;s+=2)
            {
                var p=new Vector3(s*254,40,s*96);
                Vector3 a=p,b=new(s*250,190,s*50),d=new(s*120,240,s*20),e=new(s*40,214,0);
                var last=a;
                for(int i=1;i<=22;i++)
                {
                    float t=i/22f,u=1-t;
                    var next=u*u*u*a+3*u*u*t*b+3*u*t*t*d+t*t*t*e;
                    c.Body(Wire,(last+next)*.5f,5,5,(next-last).magnitude+2,2.5f,.6f,Quaternion.LookRotation(next-last));
                    last=next;
                }
            }
            new Stamp("Relay aerial",c,paints).Instance(root);
            return root;
        }

        // The sling that held it: its frame run out to the side, the yoke open and the webbing slack.
        static void EmptySling(int number)
        {
            var slings=game.Cargo.Slings;
            var bay=slings.Bay;
            var row=((Array)Get(slings,"rows")).GetValue(number);
            Set(row,"X",1.36f);
            Set(row,"Drop",1f);
            Set(row,"Idle",-1e6f);
            Call(slings,"Lay",row,number,0,bay.Row(number));
            var under=(List<Vector2>)Get(row,"Under");
            under.Clear();
            for(int i=-3;i<=3;i++) under.Add(new Vector2(i*.24f,bay.Rim-.05f-.21f*(1-i*i/12f)));
            Set(row,"Tight",.86f);
            Call(slings,"Across",row,number,bay.Row(number));
            Set(row,"Tight",0f);
            Set(row,"Drawn",0f);
            Set(row,"Hung",0);
        }

        // Thick cloud over a part of the land ahead, and a gap beside it.
        static bool Banked(double a,double b,float bearing,float cover)
        {
            float most=0, least=1;
            foreach(double metres in new[]{120000d,180000,250000,330000})
                foreach(float side in new[]{-.35f,0,.35f})
                {
                    var p=Along(a,b,bearing+side,metres);
                    var f=game.weather.Airflow.Front(p.latitude,p.angle);
                    if(f.Hazard.Hurricane>0) return false;
                    (most,least)=(Mathf.Max(most,f.Coverage),Mathf.Min(least,f.Coverage));
                }
            return most>cover && least<cover*.5f;
        }

        static IEnumerator Satellite()
        {
            deadline+=1800;
            var hud=game.GetComponent<Instruments>();
            hud.enabled=false;
            Helmet(false);
            var line=(Spacewalk)Walk;
            Transform relay=null;
            // The waist, the relay and how it lies, where to look, and the sun: how high it stands
            // and how far to the right of the view.
            Vector3 at=new(-5.6f,-1.2f,-2.9f), sat=new(-4.52f,-1.12f,-1.40f), turn=new(6,60,-7), look=new(-1.6f,-1.42f,.9f);
            const float sun=.24f, aside=-110;
            // The place by its name, whether the gloves are on the line, and how much cloud lies ahead.
            var shots=new (string name,string place,bool haul,float cloud)[]
            {
                ("e","c",false,0f),
                ("f","c",true,0f),
                ("g","g",false,.5f),
                ("h","h",false,.6f),
            };
            string chosen=Environment.GetEnvironmentVariable("HELIOPAUSE_LOOK_SHOTS")??"";
            foreach(var s in shots)
            {
                if(chosen.Length>0 && !chosen.Contains(s.name)) continue;
                OceanWorld.World=0;
                var spot=Scout("tether-satellite-"+s.place,sun-.03f,sun+.03f,aside,(a,b,bearing)=>
                    Sees(a,b,bearing,y=>y>60,160000,220000,300000) && Height(a,b)>0 &&
                    Forecast(a,b,60000,f=>f.Storm<.4f && f.Hazard.Hurricane==0) &&
                    (s.cloud==0 || Banked(a,b,bearing,s.cloud)));
                BinarySystem.Reset(spot.Epoch);
                game.Local.ManualEntry(spot.Latitude,spot.Angle,145000,Vector3.zero);
                Set("Path",game.Local.Exit());
                Set("InOrbit",true);
                game.weather.Airflow.Seek(SkyClock,145000,OceanWorld.Point(spot.Latitude,spot.Angle));
                var to=look-at;
                float heading=Mathf.Atan2(to.x,to.z);
                game.StopTurn(Quaternion.Euler(0,(spot.Bearing-heading)*Mathf.Rad2Deg,0));
                if(Phase=="Aboard")
                {
                    Stand(new Vector3(1.1f,.05f,0),90,0);
                    yield return Frames(300);
                    Call(game,"RequestHatch",true);
                    yield return Until("an open hatch",()=>game.HatchAperture>.99f,900);
                    if(Phase!="Adrift") line.Begin(Vector3.zero);
                }
                line.Line.Trail(Lifeline.Rail.Hatch,(HullShape)Get(Walk,"hull"),at);
                Set(Walk,"frame",Quaternion.identity);
                Set(Walk,"neck",1f);
                for(int i=0;i<150;i++)
                {
                    Set(Walk,"at",at);
                    Set(Walk,"speed",Vector3.zero);
                    var gaze=Quaternion.LookRotation(look-game.eyes.transform.position).eulerAngles;
                    Set(Walk,"yaw",Mathf.DeltaAngle(0,gaze.y));
                    Set(Walk,"pitch",Mathf.DeltaAngle(0,gaze.x));
                    Press();
                    yield return Frames(1);
                }
                for(int i=0;i<34 && s.haul;i++)
                {
                    Press(UnityEngine.InputSystem.Key.F);
                    yield return Frames(1);
                }
                if(!relay) relay=Relay(null,168);
                relay.SetPositionAndRotation(sat,Quaternion.Euler(turn));
                EmptySling(3);
                Log($"satellite {s.name} {Phase} sun {Quaternion.Inverse(game.Rotation)*SolarSystem.Observe(game).Direction:F2} at {spot.Latitude:F3} {spot.Angle:F3} way {Way:F1} corners {(int)Get(Cord,"Corners")} steps stowed {game.steps.Stowed}");
                game.enabled=false;
                Time.timeScale=0;
                game.eyes.fieldOfView=62;
                game.eyes.transform.rotation*=Quaternion.Euler(0,0,-7);
                yield return Frames(60);
                while(ShaderUtil.anythingCompiling) yield return Frames(1);
                yield return Frames(3);
                Save("satellite-"+s.name);
                Time.timeScale=1;
                game.enabled=true;
                yield return Frames(2);
            }
        }
    }
}
