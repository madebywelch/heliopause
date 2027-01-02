#if UNITY_EDITOR
using System;
using UnityEngine;

namespace Heliopause
{
    public static partial class WalkChecks
    {
        // Resume outside a hovering Swift, then walk from the sill into the cabin.
        static void Reboard()
        {
            var ship=game.Stance;
            game.Local.ManualEntry(ship.latitude,ship.angle,ship.height+.4f,Vector3.right*.1f);
            game.StopTurn(Quaternion.identity);
            body.position=Vector3.right*30;
            game.Fall.Begin(Vector3.zero);
            var saved=game.Fall.Capture();
            saved.Afoot=true;
            game.Fall.Resume(saved);
            game.Fall.Depart();
            Check(game.Hovering && game.Fall.Afoot && game.Outside,"still outside after loading away from Swift");
            Put(new Vector3(1.72f,.05f,0),-90);
            Step(Vector3.forward);
            var at=body.position;
            game.Fall.Depart();
            Check(feet.Grounded && !game.Fall.Active && !game.Outside && body.position==at &&
                !game.Fall.Capture().Present,$"back on Swift's deck without moving the player at {at:F3}");
        }

        static void SuitBreath()
        {
            var root=new GameObject("Breathing test");
            try
            {
                MeshRenderer Part(string name)
                {
                    var child=new GameObject(name);
                    child.transform.SetParent(root.transform);
                    return child.AddComponent<MeshRenderer>();
                }
                var chest=Part("Chest");
                var arm=Part("LeftArm");
                var suit=new SuitSkin(root.transform);
                var lungs=new Respiration(0);
                lungs.Step(.25f,0,0);
                // A sentinel detects redundant writes even when the colour is unchanged.
                arm.SetShaderUserValue(123u);
                suit.Show(lungs,0,false,1);
                uint breath=(uint)Mathf.RoundToInt(255*lungs.Swell*.5f);
                Check(breath>0 && chest.GetShaderUserValue()==(1u<<31 | 1u<<25 | breath) &&
                    arm.GetShaderUserValue()==123u,"only the chest follows a breath");
                suit.Show(lungs,1,false,1);
                Check(arm.GetShaderUserValue()==(1u<<31 | 255u<<8),"rain still reaches the sleeve");
            }
            finally { UnityEngine.Object.Destroy(root); }
        }

        // HELIOPAUSE_WALK_PART=Boarding HELIOPAUSE_SHIP=Swift HELIOPAUSE_FREIGHT_TEST=walk
        // EXIT_SAVE is a disposable directory containing shot 0173 as Journey.sav.
        static void Boarding()
        {
            var hull=game.Hull;
            if(hull==ShipType.Swift) SuitBreath();
            var root=Environment.GetEnvironmentVariable("EXIT_SAVE");
            if(hull==ShipType.Swift && root!=null)
            {
                var save=new JourneyStore(root).Latest;
                game.RestoreJourney(save,save.Now);
            }
            else
            {
                Open();
                game.steps.Settle(1,false,game.steps.Incline,game.steps.Reach);
            }
            Physics.SyncTransforms();
            if(Environment.GetEnvironmentVariable("HELIOPAUSE_REBOARD")=="1")
            {
                Reboard();
                return;
            }
            var tip=game.steps.RampTip;
            var door=hull.Entry;
            var pose=game.Rotation;
            Say($"{hull.Name} tip {tip:F3} tilt {pose.eulerAngles:F2} feet {body.position:F3} radius {motor.radius} ladder {game.steps.Laddered}");
            int trips=0,catches=0;
            void Travel(string label,Vector3 start,float yaw,bool fast,bool back,bool hop,Func<Vector3,bool> arrived)
            {
                trips++;
                if(back) yaw+=180;
                Put(start,yaw);
                int slow=0;
                int limit=Mathf.CeilToInt(600/game.Load.Pace);
                float crawl=Mathf.Min(.05f,.35f*game.Load.Pace);
                for(int i=0;i<limit;i++)
                {
                    var before=body.position;
                    body.rotation=feet.Facing(yaw);
                    Step(back?Vector3.back:Vector3.forward,fast,hop && i==13);
                    if(hull==ShipType.Swift && label.StartsWith("flank") && body.position.x*Mathf.Sign(start.x)<door.Seal)
                        throw new Exception($"Entered the hull on {label} at {body.position}");
                    if(!feet.OnRungs && arrived(body.position)) return;
                    slow=!feet.OnRungs && (body.position-before).magnitude<Tick*crawl?slow+1:0;
                    if(slow<12 && i+1<limit) continue;
                    catches++;
                    var p=body.position;
                    string near="";
                    foreach(var c in Physics.OverlapCapsule(p+body.up*motor.radius,p+body.up*(motor.height-motor.radius),motor.radius+.035f,
                        Physics.DefaultRaycastLayers,QueryTriggerInteraction.Ignore))
                        if(c!=motor) near+=" "+c.name;
                    Say($"stop {label} yaw {yaw} fast {fast} back {back} hop {hop} at {p:F4} grounded {feet.Grounded} gravity {feet.GravityWalk} frame {i} near{near}");
                    return;
                }
            }
            foreach(int load in new[]{0,1,2})
            {
                if(load==2)
                {
                    if(hull!=ShipType.Swift) break;
                    var pack=game.Pack.Store;
                    while(pack.Take(Inventory.Tool.Cartridge)) {}
                    while(pack.Add(Inventory.Tool.Steel)) {}
                }
                else if(load==1)
                {
                    var pack=game.Pack.Store;
                    for(int n=0;n<20;n++) pack.Add(Inventory.Tool.Steel);
                    while(pack.Add(Inventory.Tool.Cartridge)) {}
                }
                foreach(bool level in new[]{false,true})
                {
                    game.StopTurn(level?Quaternion.identity:pose);
                    Physics.SyncTransforms();
                    int prior=catches,count=trips;
                    float side=door.Out;
                    if(game.steps.Laddered)
                    {
                        Travel("out",hull.Side.Landing,side*90,false,false,false,p=>p.y<tip.y+.15f);
                        Travel("in",tip+new Vector3(side*.55f,.10f,0),-side*90,false,false,false,p=>p.y>hull.Side.Landing.y-.15f && p.x*side<door.Seal);
                    }
                    else
                    foreach(bool fast in new[]{false,true})
                    foreach(var (z,angle,back,hop) in new[]{(0f,0f,false,false),(.34f,0f,false,false),(-.34f,0f,false,false),
                        (.12f,-12f,false,false),(-.12f,12f,false,false),(.32f,13f,false,false),(-.32f,-13f,false,false),(0f,0f,true,false),(0f,0f,false,true)})
                    {
                        Travel($"out {z}",hull.Side.Landing+Vector3.forward*z,side*(90+angle),fast,back,hop,p=>p.x*side>tip.x*side+.35f);
                        Travel($"in {z}",tip+new Vector3(side*.38f,.12f,z),side*(-90-angle),fast,back,hop,p=>p.x*side<door.Inside-.04f);
                    }
                    foreach(int flank in new[]{-1,1})
                    foreach(int sign in new[]{-1,1})
                    {
                        float x=hull.Size.x*.5f+.4f;
                        Travel($"flank {flank}",new Vector3(flank*x,tip.y+.15f,door.Z-sign*2),sign==1?-flank*10:180+flank*10,true,false,false,p=>(p.z-door.Z)*sign>1.9f);
                    }
                    Say($"{hull.Name} level {level} load {game.Load.Kg} catches {catches-prior}/{trips-count}");
                }
            }
            Check(catches==0,$"{hull.Name} catches {catches}/{trips}");
        }
    }
}
#endif
