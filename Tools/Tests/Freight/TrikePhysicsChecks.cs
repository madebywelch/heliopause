using UnityEngine;

namespace Heliopause
{
    public static partial class FreightChecks
    {
        static void TrikePhysics()
        {
            // Use the production integration order, including the 0020
            // coast rule on both ignition states as a fixed reference.
            float Distance(float start,float gravity,bool powered,bool brake=false,bool previous=false)
            {
                float v=start,run=0;
                const float dt=.01f;
                for(int i=0;i<5000 && v!=0;i++)
                {
                    v=previous?Mathf.MoveTowards(v,0,3.3f*dt):
                        CargoTrike.Roll(v,0,gravity,false,dt,powered,brake);
                    run+=v*dt;
                }
                return v==0?run:float.NaN;
            }
            // Same bike on four planets. At zero drive a grade must work
            // against uphill momentum, through rest, into downhill motion.
            for(int world=0;world<OceanWorld.WorldCount;world++)
            {
                float g=(float)(OceanWorld.Mu(world)/(OceanWorld.Radius*OceanWorld.Radius));
                foreach(float start in new[]{2f,9f})
                {
                    float old=Distance(start,g,false,previous:true);
                    float on=Distance(start,g,true),off=Distance(start,g,false);
                    float stop=Distance(start,g,true,true);
                    Require(stop>0 && stop<on && on<old*.85f && off>old &&
                        Mathf.Abs(Distance(-start,g,true)+on)<.001f &&
                        CargoTrike.Roll(start,0,g,false,.01f,true)<start-.033f,
                        $"{OceanWorld.Name(world)} from {start} m/s, 0020 {old:F2} m, motor {on:F2} m, " +
                        $"coast {off:F2} m, brake {stop:F2} m");
                }
                float down=.34f*g,load=.94f*g;
                float uphill=.75f,downhill=0,flat=2,metal=2,roadRun=0,deckRun=0;
                for(int i=0;i<400;i++)
                {
                    uphill=CargoTrike.Roll(uphill,-down,load,false,.01f);
                    downhill=CargoTrike.Roll(downhill,down,load,false,.01f);
                    flat=CargoTrike.Roll(flat,0,g,false,.01f);
                    metal=CargoTrike.Roll(metal,0,g,true,.01f);
                    roadRun+=flat*.01f;
                    deckRun+=metal*.01f;
                }
                Require(uphill<0 && downhill>0 && roadRun>0 && roadRun<deckRun && deckRun<8 &&
                    CargoTrike.Roll(.0001f,0,g,false,.01f)==0 &&
                    CargoTrike.Roll(.04f,0,g,false,.01f,true)>0 &&
                    CargoTrike.Roll(0,down,load,false,.01f,true)>0 &&
                    CargoTrike.Roll(0,down,load,false,.01f,true,true)==0 &&
                    CargoTrike.Roll(-2,-down,load,false,.01f)==-CargoTrike.Roll(2,down,load,false,.01f),
                    $"{OceanWorld.Name(world)} rollback and four seconds of coast, terrain {roadRun:F2} m, deck {deckRun:F2} m");
            }

            // At a tilted seam the ray on the lower plate is already
            // displaced along the slope. The tyre must still sit on the lip.
            float worstGap=0;
            for(int degrees=0;degrees<=35;degrees++)
            {
                float a=degrees*Mathf.Deg2Rad;
                var axis=new Vector3(0,-Mathf.Sin(a),Mathf.Cos(a));
                float step=.041f/axis.z;
                float past=-step*axis.y;
                float rise=CargoRamp.EdgeRise(past,axis);
                worstGap=Mathf.Max(worstGap,Mathf.Abs(rise-step));
                worstGap=Mathf.Max(worstGap,Mathf.Abs(CargoRamp.EdgeRise(past+.17f,axis)));
            }
            Require(worstGap<.0001f,"continuous tyre contact across all 36 ramp grades");

            // One rear wheel crosses the step while the other still rides
            // the upper plate. Compare camera tilt to the old point contact.
            foreach(int hz in new[]{30,60,120})
            {
                float peak=0,previous=0;
                var seat=new CargoTrike.RiderSeat();
                for(int i=-hz/4;i<hz;i++)
                {
                    float past=2.55f*i/hz;
                    float drop=past<0?0:.041f-CargoRamp.EdgeRise(past,Vector3.forward);
                    float roll=drop/(2*TrikeModel.HalfTrack);
                    seat.Sample(new Vector3(0,-drop*.25f,past),new Vector3(roll,1,0).normalized,1f/hz);
                    peak=Mathf.Max(peak,Mathf.Abs(seat.Up.x-previous));
                    previous=seat.Up.x;
                }
                float oldStep=.041f/(2*TrikeModel.HalfTrack);
                Require(peak<oldStep*.31f && Mathf.Abs(previous-oldStep)<.0002f &&
                    Mathf.Abs(seat.Heave)<.0001f,
                    $"seat settles at {hz} Hz, peak roll step {peak*Mathf.Rad2Deg:F3} degrees");
            }
        }
    }
}
