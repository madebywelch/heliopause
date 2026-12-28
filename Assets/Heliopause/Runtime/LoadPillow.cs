using UnityEngine;
using static UnityEngine.Mathf;
using static Heliopause.FreightCase;

namespace Heliopause
{
    sealed partial class LoadSlings
    {
        // One sealed load, four lifting eyes and all six straps. The pin enters
        // the loop before the weight transfers, and leaves it after touchdown.
        const float PillowTime=6.4f, Suspend=.238f;
        internal Shipment PillowLoad => hung.Count==1 && hung[0].Kind==FreightKind.Pillow ? hung[0] : null;

        static Pose PillowPose(ShipPlan.Slings bay,Shipment tank,float share)
        {
            var target=bay.tray.center;
            float rise=Ease(Grips,Lifted,share), run=Ease(Lifted,Under,share);
            target.y=Lerp(bay.Rim-.045f,bay.Roof-.02f,Ease(Under,Latched,share))-Suspend;
            var centre=Vector3.Lerp(tank.Rest,target,run);
            centre.y=Lerp(tank.Rest.y,target.y,rise);
            return new Pose(centre,Quaternion.Slerp(tank.Turn,Quaternion.identity,rise));
        }

        Perch PillowGround(Pose at)
        {
            var spot=Perch.Capture(game,at.position,at.rotation);
            spot.Ground(Pillow.Above);
            return spot;
        }

        internal bool PillowSpot(out Pose at,Shipment skip=null)
        {
            at=default;
            if(game==null || !game.FreightLanded) return false;
            var pad=new Vector3(bay.Side*(bay.Flank+Pillow.Size.x*.5f+.15f),bay.Ground+Pillow.Above,bay.tray.center.z);
            return PillowGround(new Pose(pad,Quaternion.identity)).Locate(game,out at) && PillowClear(at,skip);
        }

        bool WithinRails(Pose at)
        {
            float x=bay.Side*at.position.x;
            return x>bay.Flank+Pillow.Size.x*.5f && x<Inner+2*Rail-.95f &&
                Abs(at.position.z-bay.tray.center.z)<.23f && Quaternion.Angle(at.rotation,Quaternion.identity)<9;
        }

        internal bool WaitingPillow()
        {
            foreach(var (job,_) in Waiting()) if(job.Kind==FreightKind.Pillow) return true;
            return false;
        }

        // Small boxes must not be placed inside a tank, including during
        // filling and draining when it is not a candidate for the winch.
        bool NearPillow(Vector3 point)
        {
            var ledger=game.Freight;
            for(int i=0;i<(ledger?.Capacity??0);i++)
                if(ledger[i] is { Kind:FreightKind.Pillow,Away:true } tank && tank.Spot.Locate(game,out var at))
                {
                    var local=Quaternion.Inverse(at.rotation)*(point-at.position);
                    if(Abs(local.x)<Pillow.Size.x*.5f+.28f && Abs(local.z)<Pillow.Size.z*.5f+.28f) return true;
                }
            return false;
        }

        // Check the whole travel corridor, not just a box-sized spot at the
        // far end. A degree of roll at the ship matters at this distance.
        bool PillowClear(Pose at,Shipment skip)
        {
            if(!WithinRails(at) || !ClearRun(at,skip)) return false;
            var half=Pillow.Size*.5f;
            float travel=bay.Rim-.045f-Suspend;
            for(int i=-1;i<=1;i++)
                for(int j=-1;j<=1;j++)
                {
                    var p=at.position+at.rotation*new Vector3(i*half.x,0,j*half.z);
                    if(p.y>travel-.005f || !PillowGround(new Pose(p,at.rotation)).Locate(game,out var land) ||
                        Abs(land.position.y-p.y)>.055f) return false;
                }
            // Terrain tiles are irregular even where the landing pads agree.
            for(int i=0;i<=8;i++)
                for(int j=-2;j<=2;j++)
                {
                    var p=new Vector3(Lerp(0,at.position.x+bay.Side*half.x,i/8f),travel,bay.tray.center.z+j*half.z*.5f);
                    if(!PillowGround(new Pose(p,Quaternion.identity)).Locate(game,out var ground) ||
                        ground.position.y>travel-.006f) return false;
                }
            return true;
        }

        bool ClearRun(Pose at,Shipment skip)
        {
            var half=Pillow.Size*.5f;
            // The tank can arrive slightly skewed to the parked ship.
            var side=at.rotation*Vector3.right;
            var forward=at.rotation*Vector3.forward;
            float x=Abs(side.x)*half.x+Abs(forward.x)*half.z;
            float z=Abs(side.z)*half.x+Abs(forward.z)*half.z;
            var centre=new Vector3(at.position.x*.5f,bay.Rim-.045f-Suspend,bay.tray.center.z);
            float width=Abs(centre.x)+Max(half.x,x), depth=Max(half.z,Abs(at.position.z-centre.z)+z);
            if(Occupied(centre,width+.23f,depth+.23f)) return false;
            var ledger=game.Freight;
            for(int i=0;i<(ledger?.Capacity??0);i++)
            {
                var other=ledger[i];
                if(other==null || other==skip) continue;
                if(other.Stage==FreightStage.Slung) return false;
                if(!other.Away || !other.Spot.Locate(game,out var place)) continue;
                var gap=place.position-centre;
                var margin=other.Kind==FreightKind.Pillow ? half : Vector3.one*.28f;
                if(Abs(gap.x)<width+margin.x && Abs(gap.z)<depth+margin.z) return false;
            }
            var extent=new Vector3(width,half.y,depth);
            int count=Physics.OverlapBoxNonAlloc(root.TransformPoint(centre),extent,solids,root.rotation,
                Physics.DefaultRaycastLayers,QueryTriggerInteraction.Ignore);
            if(count==solids.Length) return false;
            for(int i=0;i<count;i++)
                if(solids[i].name!="Ocean island" && solids[i].transform!=game.transform) return false;
            return true;
        }

        bool PillowBlocked(Shipment job)
        {
            if(ClearRun(job.Stand,job)) return false;
            if(Time.time-asked>4) game.Tell("Clear the tank's path to resume the winch");
            asked=Time.time;
            return true;
        }

        string pillowId;
        float share;
        Stamp clevis,pin;
        Transform[] jaws,bolts;

        // The two outside slides run exactly over the two pairs of eyes.
        // Two travelling heads share each slide. Each pin passes through
        // the 44 mm loop only after the cheeks straddle it.
        void FitPillowRig()
        {
            if(jaws==null)
            {
                var cast=new FreightCasting();
                cast.Body(Lock,new(0,16,0),78,20,36,6,2);
                for(int side=-1;side<=1;side+=2)
                    cast.Body(Alloy,new(side*30,-5,0),12,40,32,5,2);
                clevis=new Stamp("Tank clevis",cast);
                cast.Body(Steel,new(0,-12,0),16,16,76,8,1,Quaternion.Euler(0,90,0));
                pin=new Stamp("Tank cross pin",cast);
                jaws=new Transform[4];
                bolts=new Transform[4];
                for(int i=0;i<jaws.Length;i++)
                {
                    jaws[i]=clevis.Instance(root);
                    bolts[i]=pin.Instance(jaws[i]);
                }
            }
            foreach(var jaw in jaws) jaw.gameObject.SetActive(true);
            for(int r=0;r<rows.Length;r++)
            {
                var row=rows[r];
                row.Yoke.gameObject.SetActive(false);
                for(int i=0;i<2;i++)
                {
                    bool edge=r==0 || r==rows.Length-1;
                    row.Runner[i].gameObject.SetActive(edge);
                    row.Line[i].gameObject.SetActive(edge);
                }
                row.Drawn=-1;
                row.Tight=0;
                row.Clack=0;
            }
            drawn=-1;
            tied=0;
        }

        void StowPillowRig()
        {
            pillowId=null;
            foreach(var jaw in jaws) jaw.gameObject.SetActive(false);
            foreach(var row in rows)
            {
                row.Yoke.gameObject.SetActive(true);
                row.X=bay.Side*Park;
                row.Drawn=-1;
                row.Tight=row.Drop=row.Reach=0;
                row.Idle=9;
                for(int i=0;i<2;i++)
                {
                    row.Runner[i].gameObject.SetActive(true);
                    row.Line[i].gameObject.SetActive(false);
                    row.Line[i].localRotation=Quaternion.identity;
                }
            }
            drawn=-1;
            tied=0;
        }

        void ShowPillow(Shipment tank,float dt,bool decides)
        {
            if(pillowId!=tank.Id)
            {
                pillowId=tank.Id;
                FitPillowRig();
                share=tank.Haul;
                if(share>=1 && !tank.Leaving)
                {
                    // Restore a tied load immediately on save restore and when
                    // a distant ship first comes within sight.
                    tied=1;
                    foreach(var row in rows) row.Tight=1;
                    rows[0].Clack=2;
                }
            }
            share=decides ? tank.Haul : MoveTowards(share,tank.Haul,dt*1.2f/PillowTime);
            var at=PillowPose(bay,tank,share);
            int kind=Pillow.Kind(tank.Origin);
            PillowShape.Draw(root.TransformPoint(at.position),root.rotation*at.rotation,kind,tank.Grams);

            float drop=Ease(0,.055f,share)*Down(share);
            float outboard=Ease(.055f,.207f,share);
            float lowered=Ease(.207f,.255f,share);
            float closed=Ease(.255f,Grips,share);
            bool stowed=share>=1 && !tank.Leaving;
            // Unthread both long bands before drawing back the cross straps.
            float wrap=MoveTowards(rows[0].Tight,stowed || tied>0 ? 1 : 0,dt/.42f);
            tied=MoveTowards(tied,stowed && wrap>=1 ? 1 : 0,dt/.5f);
            Moving=!stowed || tied<1;
            for(int r=0;r<rows.Length;r++)
            {
                var row=rows[r];
                float z=bay.Row(r);
                row.Drop=drop;
                row.Tight=wrap;
                row.X=0;
                if(r==0 || r==rows.Length-1)
                {
                    int sz=r==0 ? -1 : 1;
                    for(int s=0;s<2;s++)
                    {
                        int sx=s==0 ? -1 : 1;
                        int index=(sz<0 ? 0 : 2)+s;
                        var grip=at.position+at.rotation*PillowShape.Grip(sx,sz,kind,tank.Grams);
                        float x=Lerp(sx*Park,grip.x,outboard);
                        // Both heads can be outboard. The outer one sets the
                        // slide extension, whichever side the ship loads from.
                        if(x*bay.Side>row.X*bay.Side) row.X=x;
                        var carriage=new Vector3(x,Yoke(drop),z+sz*Gauge);
                        var jaw=Vector3.Lerp(carriage-Vector3.up*.058f,grip,lowered);
                        var turn=Quaternion.Slerp(Quaternion.identity,at.rotation,lowered);
                        jaws[index].SetLocalPositionAndRotation(jaw,turn);
                        bolts[index].localPosition=Vector3.right*(sx*.066f*(1-closed));
                        row.Runner[s].localPosition=new(bay.Side*x,0,bay.Side*sz*Gauge);
                        var wire=row.Line[s];
                        var cable=jaw+turn*Vector3.up*.025f-carriage;
                        var local=new Vector3(bay.Side*cable.x,cable.y,bay.Side*cable.z);
                        wire.SetLocalPositionAndRotation(row.Runner[s].localPosition,Quaternion.FromToRotation(Vector3.down,local));
                        wire.localScale=new(1,local.magnitude,1);
                    }
                }
                Slides(row,z);
                if(row.Drawn==wrap) continue;
                row.Drawn=wrap;
                Contour(row.Under,false,z-bay.tray.center.z,kind,tank.Grams,wrap);
                Across(row,r,z);
            }
            float latch=share<Grips ? 0 : share<Latched ? 1 : 2;
            if(rows[0].Clack!=latch)
            {
                if(own && game.sounds && Near && Moving) game.Clamp(latch>rows[0].Clack);
                rows[0].Clack=latch;
            }
            if(drawn==tied) return;
            drawn=tied;
            for(int i=0;i<2;i++)
            {
                Vector3 a=bay.eyes[2*rows.Length+i], b=bay.eyes[2*rows.Length+2+i];
                Contour(points,true,a.x-bay.tray.center.x,kind,tank.Grams,tied);
                Draw(along[i],ends[i],new(a.z,a.y),new(b.z,b.y),points,tied,p=>new Vector3(a.x,p.y,p.x),Vector3.right);
            }
        }

        // Contact is sampled across the curved underside, including the welds.
        // Cross straps lie next to the skin, the long pair one web thickness lower.
        void Contour(System.Collections.Generic.List<Vector2> path,bool lengthwise,float offset,int kind,int grams,float tight)
        {
            path.Clear();
            if(tight<=0) return;
            float centre=lengthwise ? bay.tray.center.z : bay.tray.center.x;
            float low=Yoke(0)-Suspend-(lengthwise ? .007f : .0035f)-.04f*Sin(PI*tight);
            for(int i=-32;i<=32;i++)
                path.Add(new Vector2(centre,low)+PillowShape.Contact(lengthwise,offset,i/32f,kind,grams));
        }
    }
}
