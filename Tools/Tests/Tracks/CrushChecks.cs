#if UNITY_EDITOR
using System;
using System.Collections;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using UnityEngine;
using Object=UnityEngine.Object;

namespace Heliopause
{
    // What a wheel, a boot and a ship do to the plants under them. Drives the
    // rig of the rut checks. HELIOPAUSE_LOOK_VIEWS=crush-checks measures,
    // crush-lane and crush-kinds photograph every world before and after.
    public static partial class RutChecks
    {
        static readonly string[] Worlds={"tide","ochre","lumen","frost"};
        static FloraField Flora => game.weather.GetComponent<FloraField>();

        static IEnumerator Crush()
        {
            // The pilot is still in the seat.
            if(Wanted("crush-ship")) yield return Touchdown();
            if(Wanted("crush-checks")) yield return CrushRules();
            for(int world=0;world<4;world++)
            {
                if(Wanted("crush-kinds") || Wanted("crush-kinds-"+Worlds[world])) yield return Kinds(world);
                if(Wanted("crush-lane") || Wanted("crush-lane-"+Worlds[world])) yield return Lane(world);
                if(Wanted("crush-trail") || Wanted("crush-trail-"+Worlds[world])) yield return Trail(world);
            }
            if(Wanted("crush-drive")) yield return LongDrive();
            if(Wanted("crush-ride")) yield return RideThrough();
        }

        // The densest mixed growth beside a landing.
        static bool Meadow(int world,out LandingSite site,out Vector2 stand)
        {
            OceanWorld.World=world;
            var random=new System.Random(77+world);
            site=default;
            stand=default;
            float best=0;
            for(int k=0,found=0;k<300000 && found<20;k++)
            {
                double x=Math.Round((random.NextDouble()-.5)*100000)*4,z=Math.Round((random.NextDouble()-.5)*100000)*4;
                float score=0;
                for(int i=-2;i<=2 && score>=0;i++)
                for(int j=-2;j<=2;j++)
                {
                    float y=OceanWorld.Height(x+i*4,z+j*4);
                    var normal=new Vector3(OceanWorld.Height(x+i*4-2,z+j*4)-OceanWorld.Height(x+i*4+2,z+j*4),4,
                        OceanWorld.Height(x+i*4,z+j*4-2)-OceanWorld.Height(x+i*4,z+j*4+2)).normalized;
                    if(y<3 || normal.y<.97f) { score=-1; break; }
                    var h=Habitat.Sample(x+i*4,z+j*4,y,normal);
                    score+=(h.Suitable(3)?h.Abundance(3):0)+(h.Suitable(2)?h.Abundance(2):0)+1.5f*(h.Suitable(1)?h.Abundance(1):0);
                }
                if(score<=best) continue;
                for(int t=0;t<40;t++)
                {
                    int a=(int)x+4*random.Next(-14,15),b=(int)z+4*random.Next(-14,15);
                    if((a-x)*(a-x)+(b-z)*(b-z)<32*32 || !LandingSite.Survey(world,a,b,OceanWorld.Height(a,b),out var near,out _)) continue;
                    (best,site,stand)=(score,near,new((float)(x-a),(float)(z-b)));
                    found++;
                    break;
                }
            }
            return best>0;
        }

        static IEnumerator Skip(double seconds)
        {
            BinarySystem.Advance(seconds);
            yield return frames(110);
        }

        // A few patches are looked at again in each frame.
        static IEnumerator Settled()
        {
            var seen=(-1,-1);
            for(int i=0;i<20 && seen!=Flora.Census();i++)
            {
                seen=Flora.Census();
                yield return frames(90);
            }
        }

        static Vector2 Side(Vector2 way) => new(way.y,-way.x);

        static Rig Pass(Vector2 from,Vector2 way,float length,float pace,bool reverse=false)
        {
            var rig=new Rig(from,Mathf.Atan2(way.x,way.y)*Mathf.Rad2Deg){speed=pace};
            rig.Go(pace,0,length/Mathf.Abs(pace));
            return rig;
        }

        static IEnumerator Kinds(int world)
        {
            string name=Worlds[world];
            if(!Meadow(world,out var site,out var stand)) throw new InvalidOperationException("No meadow on "+name);
            yield return Park(site);
            yield return Sun(38);
            Stand(stand);
            yield return frames(120);
            game.enabled=false;
            var flora=Flora;
            for(int kind=1;kind<=4;kind++)
            {
                if(!flora.Largest(kind,stand,26,out var at,out float size,out string species)) { Log($"{name} has no kind {kind} nearby"); continue; }
                var plant=new Vector2(at.x,at.z);
                var light=game.Rotation*-RenderSettings.sun.transform.forward;
                var way=new Vector2(light.z,-light.x).normalized;
                Stand(plant-way*6);
                yield return frames(30);
                float back=kind switch{1=>2.3f+1.1f*size,4=>1.1f,_=>1.35f}, up=kind==1?1.25f:.8f;
                // Look across the way that the trike goes.
                var eye=On(plant-Side(way)*back-way*.35f*back,up);
                var target=On(plant,kind==1?.35f*size:.10f);
                string label=$"crush-{name}-{kind}-{species.ToLowerInvariant().Replace(' ','-')}";
                yield return shot(label+"-a-before",eye,target,46);
                // A herb goes under the starboard tyre, a shrub under the belly.
                var line=kind==1?plant:plant-Side(way)*TrikeModel.HalfTrack;
                int broken=flora.Broken;
                Pass(line-way*4,way,8,4);
                yield return frames(3);
                yield return shot(label+"-b-one-pass",eye,target,46);
                Log($"{label} size {size:F2}: {flora.Describe(at)}, {flora.Broken-broken} plants broken on 8 m");
            }
            game.enabled=true;
        }

        static IEnumerator Lane(int world)
        {
            string name=Worlds[world];
            if(!Meadow(world,out var site,out var stand)) throw new InvalidOperationException("No meadow on "+name);
            yield return Park(site);
            yield return Sun(38);
            var light=game.Rotation*-RenderSettings.sun.transform.forward;
            var way=new Vector2(light.z,-light.x).normalized;
            var side=Side(way);
            Stand(stand-way*9-side*2);
            yield return frames(140);
            game.enabled=false;
            IEnumerator Shoot(string step)
            {
                yield return shot($"crush-lane-{name}-{step}",On(stand-way*4.6f-side*1.7f,1.68f),On(stand+way*1.2f),62);
                if(step[0] is '0' or '1' or '4') yield return shot($"crush-lane-{name}-{step}-above",On(stand-way*3.4f,5.2f),On(stand+way*1.0f),62);
            }
            yield return Shoot("0-before");
            Pass(stand-way*8,way,20,5);
            yield return frames(3);
            yield return Shoot("1-one-pass");
            Pass(stand-way*8,way,20,5);
            yield return frames(3);
            yield return Shoot("2-two-passes");
            yield return Skip(420);
            yield return Shoot("3-seven-minutes-later");
            for(int i=0;i<9;i++) { Pass(stand-way*8+side*(.05f*(i%3-1)),way,20,5); yield return frames(1); }
            yield return Shoot("4-eleven-passes");
            Log($"lane {name}: {Flora.Broken} broken, {Flora.tread.Count} tiles");
            yield return Skip(1500);
            yield return Shoot("5-half-an-hour-later");
            game.enabled=true;
        }

        static IEnumerator LongDrive()
        {
            if(!Meadow(0,out var site,out var stand)) throw new InvalidOperationException("No meadow");
            yield return Park(site);
            yield return Sun(38);
            var light=game.Rotation*-RenderSettings.sun.transform.forward;
            var way=new Vector2(light.z,-light.x).normalized;
            Stand(stand+Side(way)*5);
            yield return frames(160);
            var rig=new Rig(stand-way*15,Mathf.Atan2(way.x,way.y)*Mathf.Rad2Deg+6){speed=5};
            for(int i=0;i<20 && rig.Go(6,i%10<5?-2.4f:2.4f,.25f);i++) yield return frames(1);
            Vector2 end=rig.rear,back=-rig.Ahead;
            Stand(end+Side(way)*9);
            // The plants stream around the walker. Wait for the last of them.
            yield return frames(180);
            yield return shot("crush-drive-standing",On(end+back*1.5f,1.7f),On(end+back*10),64);
            yield return shot("crush-drive-above",On(end-back*1.5f,8),On(end+back*10),64);
            yield return shot("crush-drive-from-ship-height",On(end+back*14+Side(way)*9,22),On(end+back*12),62);
            // The same ground after a save, a new field and a load.
            yield return frames(150);
            var state=new JourneyRecord();
            Flora.Capture(state);
            int size=0;
            foreach(var text in state.Trodden) size+=text.Length;
            var before=Flora.Census();
            Flora.tread.Clear();
            Flora.Regrown();
            yield return frames(110);
            yield return shot("crush-drive-standing-erased",On(end+back*1.5f,1.7f),On(end+back*10),64);
            Require(Flora.Census()==(0,0),"without its marks the whole meadow stands");
            Flora.Restore(state);
            yield return frames(110);
            yield return shot("crush-drive-standing-loaded",On(end+back*1.5f,1.7f),On(end+back*10),64);
            var after=Flora.Census();
            Require(before.dead>0 && Mathf.Abs(after.dead-before.dead)<=1 && Mathf.Abs(after.bent-before.bent)<=3,
                $"a load brings back {after.dead} dead and {after.bent} bent plants of {before}, {size} characters in the save");
            game.enabled=true;
        }

        // Four hundred metres out and across itself in the rain, then the same
        // ground after a walk away and a load.
        static IEnumerator Trail(int world)
        {
            string name=Worlds[world];
            if(!Meadow(world,out var site,out var stand)) throw new InvalidOperationException("No meadow on "+name);
            yield return Park(site);
            yield return Sun(38);
            if(!game.weather.DebugPanel.Set(game,WeatherPreset.Rain)) throw new InvalidOperationException("Rain unavailable");
            var light=game.Rotation*-RenderSettings.sun.transform.forward;
            var way=new Vector2(light.z,-light.x).normalized;
            Stand(stand);
            yield return frames(200);
            game.enabled=false;
            var rig=new Rig(stand,Mathf.Atan2(way.x,way.y)*Mathf.Rad2Deg){speed=6};
            float gone=0;
            int walked=0,refused=0;
            for(;gone<400 && refused<40;walked++)
            {
                var home=stand-rig.rear;
                float bar=9*Mathf.Sin(gone*.05f);
                if(home.magnitude>38) bar=Mathf.Clamp(Vector2.SignedAngle(home,rig.Ahead)*.6f,-22,22);
                var was=rig.rear;
                if(!rig.Go(8,bar,4f/60)) { refused++; rig.yaw+=40; rig.speed=2; continue; }
                gone+=(rig.rear-was).magnitude;
                Stand(rig.rear-rig.Ahead*3);
                yield return frames(1);
            }
            Log($"trail {name}: {gone:F0} m, {Flora.Broken} broken, {Flora.tread.Count} tiles, {refused} times no ground, {rig.ticks*PerMicro/rig.steps:F1} us a frame");
            Vector2 end=rig.rear,back=-rig.Ahead;
            Stand(end+Side(way)*7);
            yield return frames(180);
            yield return shot($"crush-trail-{name}-rain-standing",On(end+back*1.5f,1.7f),On(end+back*9),64);
            yield return shot($"crush-trail-{name}-rain-above",On(end-back*1.5f,9),On(end+back*10),64);
            yield return Settled();
            var before=Flora.Census();
            var state=new JourneyRecord();
            var watch=Stopwatch.StartNew();
            Flora.Capture(state);
            watch.Stop();
            int size=0;
            foreach(var text in state.Trodden) size+=text.Length;
            Flora.tread.Clear();
            Flora.Regrown();
            yield return Settled();
            Flora.Restore(state);
            yield return Settled();
            var after=Flora.Census();
            Require(before.dead>0 && Mathf.Abs(after.dead-before.dead)<=1 && Mathf.Abs(after.bent-before.bent)<=1+before.bent/50,
                FormattableString.Invariant($"{name} loads {after.dead} dead and {after.bent} bent plants of {before}, {size} characters, saved in {watch.Elapsed.TotalMilliseconds:F1} ms"));
            yield return shot($"crush-trail-{name}-rain-loaded",On(end+back*1.5f,1.7f),On(end+back*9),64);
            game.enabled=true;
        }

        static IEnumerator Mount(Vector2 at,float yaw)
        {
            var trike=game.Trike;
            if(trike.Riding)
            {
                trike.ReleaseRider();
                yield return frames(3);
            }
            game.enabled=false;
            var rig=new Rig(at,yaw);
            rig.Go(0,0,.02f);
            trike.Root.SetPositionAndRotation(rig.Position,rig.Rotation);
            Stand(new Vector2(rig.rear.x,rig.rear.y)-rig.Ahead);
            game.eyes.transform.position=rig.Position+rig.Rotation*new Vector3(1.4f,1.3f,0);
            game.eyes.transform.LookAt(rig.Position+rig.Rotation*new Vector3(0,.6f,0));
            Physics.SyncTransforms();
            game.Mount(game.Trike);
            game.enabled=true;
            Require(trike.Riding,"the rider mounts in the meadow");
            yield return frames(3);
            Press(UnityEngine.InputSystem.Key.I);
            yield return frames(1);
            Press();
        }

        // Holds the moment. Photographs take a hundred frames.
        static IEnumerator Still(string label,Vector3 eye,Vector3 target,float fov)
        {
            float step=Time.captureDeltaTime;
            Time.captureDeltaTime=1e-6f;
            yield return shot(label,eye,target,fov);
            Time.captureDeltaTime=step;
        }

        static IEnumerator RideThrough()
        {
            if(!Meadow(0,out var site,out var stand)) throw new InvalidOperationException("No meadow");
            yield return Park(site);
            yield return Sun(38);
            var light=game.Rotation*-RenderSettings.sun.transform.forward;
            var way=new Vector2(light.z,-light.x).normalized;
            Stand(stand);
            yield return frames(140);
            var flora=Flora;
            yield return Mount(stand-way*9,Mathf.Atan2(way.x,way.y)*Mathf.Rad2Deg);
            var trike=game.Trike;
            int taken=0;
            float fastest=0;
            for(int i=0;i<130 && taken<2;i++)
            {
                int broken=flora.Broken;
                Press(UnityEngine.InputSystem.Key.W);
                yield return frames(1);
                fastest=Mathf.Max(fastest,trike.Speed);
                if(flora.Broken==broken || trike.Speed<2.5f || flora.Shreds<6) continue;
                yield return frames(3);
                var root=trike.Root;
                yield return Still($"crush-ride-{taken}-behind",root.TransformPoint(-1.7f,1.0f,-3.0f),root.TransformPoint(0,.25f,-.7f),56);
                yield return Still($"crush-ride-{taken}-saddle",root.TransformPoint(0,1.72f,.05f),root.TransformPoint(-.5f,.1f,-3.2f),68);
                taken++;
                yield return frames(20);
            }
            Log($"ride: {flora.Broken} broken, top speed {fastest:F1} m/s, {flora.Shreds} shreds");
            Press(UnityEngine.InputSystem.Key.Space);
            yield return frames(60);
            // The same tree as a sapling and as it is.
            foreach(float girth in new[]{.10f,.17f,.34f})
            {
                if(!flora.Stunt(girth,out var tree)) throw new InvalidOperationException("No tree nearby");
                yield return frames(8);
                var toward=way;
                float run=6;
                for(int k=0;k<36;k++)
                {
                    toward=new Vector2(Mathf.Sin(k*.1745f),Mathf.Cos(k*.1745f));
                    bool open=true;
                    for(float s=-run;s<3 && open;s+=.5f)
                    {
                        open=Find(tree.x+toward.x*s,tree.z+toward.y*s,out var hit) && hit.normal.y>.9f && hit.collider.name=="Ocean island";
                        if(open && s<-.9f) open=!Physics.CheckSphere(hit.point+Vector3.up*1.1f,.8f,Physics.DefaultRaycastLayers,QueryTriggerInteraction.Ignore);
                    }
                    if(open) break;
                }
                yield return Mount(new Vector2(tree.x,tree.z)-toward*run,Mathf.Atan2(toward.x,toward.y)*Mathf.Rad2Deg);
                int felled=flora.Felled;
                float meet=0,past=-9,slowest=99;
                for(int i=0;i<150;i++)
                {
                    Press(UnityEngine.InputSystem.Key.W);
                    yield return frames(1);
                    var p=trike.Root.position;
                    past=Vector2.Dot(new Vector2(p.x-tree.x,p.z-tree.z),toward);
                    if(past<-1.25f) meet=trike.Speed;
                    else slowest=Mathf.Min(slowest,trike.Speed);
                    if(past>-.9f && past<-.4f && flora.Felled>felled && meet>0 && girth==.10f)
                    {
                        yield return Still("crush-ride-sapling-a-hit",trike.Root.TransformPoint(-3.2f,1.3f,-1.2f),trike.Root.TransformPoint(0,.7f,1),60);
                        meet=-meet;
                    }
                    if(past>3) break;
                }
                Press(UnityEngine.InputSystem.Key.Space);
                yield return frames(70);
                yield return shot($"crush-ride-tree-{100*girth*.47f:F0}cm",On(new Vector2(tree.x,tree.z)-toward*1f+Side(toward)*3.6f,1.5f),On(new Vector2(tree.x,tree.z)+toward*.8f,.4f),62);
                bool over=past>1;
                Log($"tree of {100*girth*.47f:F0} cm met at {Mathf.Abs(meet):F1} m/s, slowest {slowest:F1}, ended {past:F1} m past it, {flora.Felled-felled} felled");
                Require(over==(girth<.3f) && flora.Felled-felled==(girth<.3f?1:0),girth<.3f?"a sapling goes over and the trike drives on":"a grown trunk stops the trike as before");
            }
            Press();
        }

        // Come down on the lift jets from seven metres into standing growth.
        static IEnumerator Touchdown()
        {
            if(!Meadow(0,out var site,out _)) throw new InvalidOperationException("No meadow");
            yield return Park(site);
            yield return Sun(38);
            game.Local.ManualEntry(site.East/OceanWorld.Radius,site.North/OceanWorld.Radius,site.Deck+7,Vector3.zero);
            typeof(Expedition).GetProperty("InOrbit").SetValue(game,false);
            game.StopTurn(site.Pose);
            yield return frames(30);
            if(!game.GearDown)
            {
                Press(UnityEngine.InputSystem.Key.L);
                yield return frames(1);
                Press();
            }
            var before=Flora.Census();
            var jets=new List<Vector4>();
            float blast=0;
            for(int i=0;i<900 && game.Hovering;i++)
            {
                // Catch the ship on its lift jets, then let it down.
                if(i is 10 or 130) Press(UnityEngine.InputSystem.Key.Space);
                if(i is 60 or 190) Press(UnityEngine.InputSystem.Key.C);
                typeof(Expedition).GetProperty("EngineOn").SetValue(game,i<400);
                typeof(Expedition).GetProperty("EngineSpool").SetValue(game,i<400?1f:0f);
                Shader.GetGlobalVectorArray(EngineWash.JetMouth,jets);
                foreach(var jet in jets) blast=Mathf.Max(blast,jet.w);
                yield return frames(1);
            }
            Press();
            yield return frames(90);
            var after=Flora.Census();
            Log($"landing: {before} before, {after} after, {Flora.tread.Count} tiles, hovering {game.Hovering}, strongest jet {blast:F2}, {Flora.tread.Singed()} singed cells");
            yield return shot("crush-ship-landed",On(new Vector2(12,-13),3.4f),On(new Vector2(0,-3)),62);
            yield return shot("crush-ship-foot",On(new Vector2(6.5f,-10),1.5f),On(new Vector2(2.6f,-8)),58);
            yield return shot("crush-ship-jets",On(new Vector2(7,1),1.7f),On(new Vector2(1.5f,-1)),62);
            Require(after.dead>before.dead && Flora.tread.Singed()>0,"feet crush and lift jets singe what the ship comes down on");
        }

        static void CrushMarks()
        {
            uint seed=OceanWorld.Seed(0);
            const byte rear=150, push=200;
            FloraTread Lane(int passes,int gap=40)
            {
                var ground=new FloraTread();
                for(int i=0;i<passes;i++)
                    for(int k=0;k<20;k++) ground.Strip(0,seed,1000+k*.5,-500,1000.5+k*.5,-500,.10f,rear,push,FloraTread.Way(1,0),1000+i*gap);
                return ground;
            }
            var one=Lane(1).Look(0,seed,1005,-500.01,0);
            var many=Lane(400).Look(0,seed,1005,-500.01,0);
            Require(one.Live && one.press is >120 and <=rear && one.wear is >9 and <17 && one.way==16,"one pass leaves one pass of wear and points east");
            Require(many.wear==255 && Lane(400).Count==Lane(1).Count,"four hundred passes take the ground of one");
            Require(!Lane(1).Look(0,seed,1005,-499.2,0).Live && !Lane(1).Look(0,seed,1005,-500.01+OceanWorld.Radius*.1,0).Live,"the lane is as wide as its tyre");

            FloraBody grass=new(.36f,0,0,1,1), herb=new(.42f,.011f,0,1,1), fern=new(1.25f,.031f,0,.26f,1), tree=new(8.4f,.235f,0,0,1);
            float Life(float minutes) => 60*minutes;
            FloraHarm Harm(FloraTread ground,FloraBody body,float scale,float life,double later=0) =>
                FloraHarm.From(ground.Look(0,seed,1005,-500.01,0),body,scale,.6f,life,7,1000+(int)(later*FloraTread.Ticks));
            var fresh=Harm(Lane(1),grass,1,Life(12));
            Require(!fresh.Dead && fresh.Lie(250)>.9f && fresh.Lie(250+600)<.3f && fresh.Lie(250+600)>.05f,
                FormattableString.Invariant($"grass lies at {fresh.Lie(250):F2} and is back to {fresh.Lie(850):F2} after ten minutes"));
            int dies=1;
            while(dies<40 && !Harm(Lane(dies,1),grass,1,Life(12)).Dead) dies++;
            int bare=dies;
            while(bare<80 && Harm(Lane(bare,1),grass,1,Life(12)).lost<.9f) bare++;
            Require(dies is >=3 and <=8 && bare>dies && bare<=16,$"grass dies on pass {dies} and the lane is bare on pass {bare}");
            var crushed=Harm(Lane(1),herb,1,Life(20));
            Require(crushed.Dead && !crushed.snapped && crushed.hinge==0,"a soft herb dies under one tyre");
            var boot=new FloraTread();
            boot.Disc(0,seed,1005,-500.01,.15f,FloraTread.Load(.42f),0,false,1000);
            Require(Harm(boot,FloraBody.Fungus,1,Life(8)).Dead && !Harm(boot,grass,1,Life(12)).Dead,"a boot kills a fungus and only bends the grass");
            for(uint site=0;site<200;site++)
                if(FloraHarm.From(boot.Look(0,seed,1005,-500.01,.4f),fern,.95f,.6f,Life(40),site,1000) is { Dead:true } or { set:>.05f })
                    throw new InvalidOperationException("A boot beside a grown shrub broke it");

            var belly=new FloraTread();
            belly.Strip(0,seed,1000,-500,1010,-500,.5f,0,push,16,1000);
            var broken=Harm(belly,fern,.95f,Life(40));
            Require(broken.Dead && broken.snapped && broken.hinge>.1f && !Harm(belly,fern,.24f,Life(40)).Dead,"a grown shrub snaps at the belly, a thin one springs back");
            Require(!Harm(belly,grass,.4f,Life(12)).Any,"low grass passes beneath the belly");
            float thin=.18f, thick=.30f;
            Require(tree.Hold(thin)<FloraBody.Push(414,9.8f,6) && tree.Hold(thick)>FloraBody.Push(520,9.8f,9) && tree.Hold(.16f)>FloraBody.Push(414,9.8f,1),
                FormattableString.Invariant($"a trike folds a {200*.235f*thin:F0} cm stem at speed but not at walking pace, and never one of {200*.235f*thick:F0} cm"));

            // Decay and return on the plant's own clock.
            var life=Life(20);
            Require(Harm(Lane(1),herb,1,life,.1*life).dead<.05f && Harm(Lane(1),herb,1,life,2.9*life).lost>.9f &&
                Harm(Lane(1),herb,1,life,3.9*life) is { Dead:false, lost:>.2f and <.8f } && !Harm(Lane(1),herb,1,life,4.6*life).Any,
                "a dead herb dries, rots after three lifetimes and has grown back after four and a half");

            // Weeks of visits by trikes, boots and a ship, hours or minutes
            // apart. No visit may green or rebuild what an earlier one killed.
            var dice=new System.Random(5);
            int visits=0,revived=0;
            string examples="";
            foreach(var (body,name,size,minutes) in new[]{(grass,"grass",1f,12f),(herb,"herb",1f,20f),(fern,"fern",.95f,40f),(FloraBody.Fungus,"fungus",1f,7.5f)})
            for(int run=0,wrong=0;run<400;run++)
            {
                var ground=new FloraTread();
                int t=1000;
                FloraHarm State() => FloraHarm.From(ground.Look(0,seed,1005,-500.01,0),body,size,.6f,Life(minutes),(uint)run,t);
                for(int k=0;k<24;k++)
                {
                    int rest=(int)(FloraTread.Ticks*20*Math.Exp(6.3*dice.NextDouble()));
                    t+=rest;
                    var old=State();
                    bool walk=dice.Next(4)==0;
                    if(walk) ground.Disc(0,seed,1005,-500.01,.15f,FloraTread.Load(.42f),0,false,t);
                    else for(int q=dice.Next(1,5);q>0;q--) ground.Strip(0,seed,1000,-500,1010,-500,.10f,rear,push,16,t);
                    var then=State();
                    visits++;
                    // The last third of regrowth is a living plant again.
                    if(old.lost<=then.lost+.36f && (!old.Dead || then.Dead && then.dead>=old.dead-.02f)) continue;
                    revived++;
                    if(wrong++<2) examples+=FormattableString.Invariant($", {name} {rest/FloraTread.Ticks} s after the last, {(walk?"boot":"wheel")}: dead {old.dead:F2} lost {old.lost:F2} became dead {then.dead:F2} lost {then.lost:F2}");
                }
            }
            // The same for a shrub that two passes hit in neighbouring cells.
            var wide=new FloraTread();
            wide.Strip(0,seed,1000,-500,1010,-500,.5f,0,200,16,1000);
            FloraHarm Crown(int t) => FloraHarm.From(wide.Look(0,seed,1005,-500.4,.4f),fern,.95f,.6f,Life(40),7,t);
            int hour=1000+FloraTread.Ticks*3600;
            var dry=Crown(hour);
            wide.Strip(0,seed,1000,-500.3,1010,-500.3,.5f,0,230,16,hour);
            Require(dry.dead>.4f && Crown(hour).dead>=dry.dead,"a second pass beside the first leaves a dry shrub dry");
            Require(revived==0,$"{visits} visits to old ground bring {revived} dead plants back{examples}");

            // Two trikes, in either order.
            void Cross(FloraTread ground,bool first)
            {
                for(int k=0;k<20;k++)
                    if(first) ground.Strip(0,seed,1000+k*.5,-500,1000.5+k*.5,-500,.10f,140,200,16,1000+k);
                    else ground.Strip(0,seed,1005,-505+k*.5,1005,-504.5+k*.5,.10f,90,160,0,1010+k);
            }
            FloraTread a=new(),b=new();
            Cross(a,true); Cross(a,false);
            Cross(b,false); Cross(b,true);
            int apart=0;
            for(double x=1000;x<1010;x+=.2) for(double z=-505;z<-495;z+=.2)
            {
                FloraTread.Mark p=a.Look(0,seed,x,z,0),q=b.Look(0,seed,x,z,0);
                if(p.press!=q.press || p.sweep!=q.sweep || p.last!=q.last || p.herb!=q.herb || p.shrub!=q.shrub || p.wear!=q.wear) apart++;
            }
            Require(apart==0,"two crossing tracks agree whichever arrives first");

            // Ten kilometres of new ground, then the record of it.
            var trail=new FloraTread();
            var watch=Stopwatch.StartNew();
            for(int i=0;i<20000;i++) trail.Strip(0,seed,i*.5,3000,i*.5+.5,3000,.5f,120,200,16,4000+i/4);
            watch.Stop();
            Require(trail.Count<=FloraTread.Capacity,$"ten kilometres hold {trail.Count} tiles of {FloraTread.Capacity}, at most {FloraTread.Bytes/1024} KB, {watch.Elapsed.TotalMilliseconds*1000/20000:F1} us a strip");
            var records=new List<byte[]>();
            trail.Write(records,9000,128*1024);
            records.Clear();
            watch.Restart();
            trail.Write(records,9000,128*1024);
            watch.Stop();
            int packed=0;
            foreach(var record in records) packed+=record.Length;
            Log($"ten kilometres pack into {packed} bytes, {records.Count} records, in {watch.Elapsed.TotalMilliseconds:F1} ms");
            records.Clear();
            var lane=Lane(3);
            lane.Write(records,1200,100000);
            var copy=new FloraTread();
            Require(records.Count==1 && copy.Read(records[0],51200),"a record reads back on another clock");
            var (was,now)=(lane.Look(0,seed,1005,-500.01,0),copy.Look(0,seed,1005,-500.01,0));
            Require(was.press==now.press && was.wear==now.wear && was.way==now.way && now.last-was.last==50000 && was.shrub>0 && was.shrub==now.shrub && was.tired==now.tired && was.trod==now.trod,
                $"and keeps loads, wear and ages in {records[0].Length} bytes for ten metres");
            var torn=(byte[])records[0].Clone();
            Array.Resize(ref torn,torn.Length/2);
            Require(!new FloraTread().Read(torn,1200) && !new FloraTread().Read(new byte[64],1200),"a torn record is refused");
        }

        static void CrushPackets()
        {
            CrushPacket(VehicleKind.Trike,0x99a);
            CrushPacket(VehicleKind.Drover,0x9aa9);
        }

        static void CrushPacket(VehicleKind ride,ushort press)
        {
            var sent=new FloraPassage();
            sent.Begin(FloraPassage.Kind.Wheels,2,OceanWorld.Seed(2),32*1000,-32*4000,800,ride);
            sent.steps[sent.count++]=new FloraPassage.Step{yaw=32};
            for(int i=0;i<18;i++) sent.steps[sent.count++]=new FloraPassage.Step{east=11,north=11,yaw=(byte)(32+i%3),sweep=190,press=press,wait=1};
            using var stream=new MemoryStream();
            using var writer=new BinaryWriter(stream);
            CrewTread.Write(writer,sent);
            byte[] bytes=stream.ToArray();
            var got=new FloraPassage();
            // The session drops a packet that ends early.
            bool Read(byte[] data)
            {
                try { return CrewTread.Read(new BinaryReader(new MemoryStream(data)),got); }
                catch(IOException) { return false; }
            }
            Require(Read(bytes),"a passage reads back");
            FloraTread mine=new(),theirs=new();
            sent.Lay(mine);
            got.Lay(theirs);
            int marks=0;
            for(double x=998;x<1010;x+=.25) for(double z=-4002;z<-3990;z+=.25)
            {
                var (p,q)=(mine.Look(2,sent.seed,x,z,0),theirs.Look(2,sent.seed,x,z,0));
                if(!p.Equals(q)) throw new InvalidOperationException("Peers disagree at "+x+", "+z);
                if(p.Live) marks++;
            }
            Require(marks>150,$"{ride}: both ends derive the same {marks} cells from {bytes.Length} bytes for {18*11*1.4142f/32:F1} m");
            var bad=(byte[])bytes.Clone();
            bad[1]=9;
            var odd=(byte[])bytes.Clone();
            odd[0]=0x20;
            Array.Resize(ref bytes,bytes.Length-1);
            Require(!Read(bad) && !Read(odd) && !Read(bytes),"a wrong world, an unknown vehicle and a short packet are refused");
        }

        static IEnumerator Burden(string label,Rig rig)
        {
            var timing=new FrameTiming[1];
            double gpu=0,cpu=0;
            int n=0;
            for(int i=0;i<200;i++)
            {
                if(rig!=null)
                {
                    rig.Go(9,9,1f/60);
                    game.eyes.transform.position=rig.Position+Vector3.up*1.6f;
                }
                FrameTimingManager.CaptureFrameTimings();
                yield return frames(1);
                if(i<40 || FrameTimingManager.GetLatestTimings(1,timing)==0 || timing[0].gpuFrameTime<=0) continue;
                gpu+=timing[0].gpuFrameTime;
                cpu+=timing[0].cpuMainThreadFrameTime;
                n++;
            }
            if(n>0) Log($"cost {label}: gpu {gpu/n:F2} ms, main thread {cpu/n:F2} ms on {SystemInfo.graphicsDeviceName}");
        }

        static IEnumerator CrushRules()
        {
            CrushMarks();
            CrushPackets();
            foreach(int w in new[]{0,1,2,3}) for(int s=0;s<4;s++) for(int v=0;v<3;v++)
            {
                var body=FloraGeometry.Body(FloraLineage.For(w,s,v));
                Log($"body {FloraLineage.For(w,s,v).Name}: height {body.Height:F2} stem {1000*body.Stem:F0} pulp {1000*body.Pulp:F0} mm soft {body.Soft:F2} holds {body.Hold(1):F2} kN");
                if(!(body.Height>.05f) || body.Hold(1)<0) throw new InvalidOperationException("Unmeasured plant");
            }
            if(!Meadow(0,out var site,out var stand)) throw new InvalidOperationException("No meadow");
            yield return Park(site);
            Stand(stand);
            yield return frames(140);
            game.enabled=false;
            var way=Vector2.up;
            var flora=Flora;
            int broken=flora.Broken;
            Pass(stand-way*6,way,12,5);
            float toll=flora.Toll();
            var census=flora.Census();
            Require(flora.Broken>broken && census.dead>0 && census.bent>census.dead,
                FormattableString.Invariant($"twelve metres break {flora.Broken-broken} plants, bend {census.bent} and take {toll:F0} J from the trike"));
            long waste=flora.Waste(60);
            Require(waste==0,$"drawing trampled plants leaves no garbage ({waste} bytes)");
            // Five kilometres round and round on the same meadow.
            var tour=new Rig(stand+new Vector2(-6,0),0){speed=9};
            tour.Go(9,9,20);
            tour.ticks=tour.steps=0;
            int tiles=flora.tread.Count;
            long heap=GC.GetAllocatedBytesForCurrentThread();
            tour.Go(9,9,500);
            heap=GC.GetAllocatedBytesForCurrentThread()-heap;
            Log($"tour {tour.steps*.15f:F0} m: {flora.tread.Count} tiles after {tiles}, {tour.ticks*PerMicro/tour.steps:F1} us a frame with the ruts, {heap} bytes allocated");
            Require(flora.tread.Count<=tiles+6,"traffic on one loop adds no ground");
            yield return Burden("standing in crushed growth",null);
            yield return Burden("driving through growth at 9 m/s",tour);
            game.enabled=true;
        }
    }

    internal sealed partial class FloraTread
    {
        internal int Singed()
        {
            int count=0;
            foreach(var tile in tiles.Values) foreach(var m in tile.marks) if((m.way&Scorched)!=0) count++;
            return count;
        }
    }

    public sealed partial class FloraField
    {
        internal int Shreds => shreds.Count;

        // Bytes that a run of whole frames leaves behind, seen by the player.
        internal long Waste(int frames)
        {
            Refresh(true,game.eyes);
            long heap=GC.GetAllocatedBytesForCurrentThread();
            for(int i=0;i<frames;i++) Refresh(true,game.eyes);
            return GC.GetAllocatedBytesForCurrentThread()-heap;
        }

        // Give the nearest standing tree this scale for good.
        internal bool Stunt(float scale,out Vector3 at)
        {
            at=default;
            float best=float.PositiveInfinity;
            Patch home=null;
            int index=0;
            foreach(var patch in layers[0].patches)
                for(int i=0;i<patch.count;i++)
                {
                    ref var tree=ref patch.plants[i];
                    if(Solid(in tree) is not FloraTrunk trunk || fallen.ContainsKey((world,seed,trunk.x,trunk.z))) continue;
                    var p=new Vector3((float)(patch.x*(double)layers[0].side+tree.root.x-east),tree.ground-height,(float)(patch.z*(double)layers[0].side+tree.root.z-north));
                    float square=p.x*p.x+p.z*p.z;
                    if(square<20*20 || square>=best) continue;
                    (best,home,index,at)=(square,patch,i,p);
                }
            if(home==null) return false;
            ref var plant=ref home.plants[index];
            plant.adultScale=scale/plant.ecology.Scale;
            Resize(ref plant,0);
            return true;
        }

        // The largest plant of one kind that stands clear, near a point.
        internal bool Largest(int kind,Vector2 near,float reach,out Vector3 at,out float size,out string species)
        {
            (at,size,species)=(default,0,null);
            var layer=layers[kind];
            foreach(var patch in layer.patches)
                for(int i=0;i<patch.count;i++)
                {
                    ref var plant=ref patch.plants[i];
                    if(plant.harm.Any || plant.scale<=size) continue;
                    var p=new Vector3((float)(patch.x*(double)layer.side+plant.root.x-east),plant.ground-height,(float)(patch.z*(double)layer.side+plant.root.z-north));
                    if((new Vector2(p.x,p.z)-near).sqrMagnitude>reach*reach || p.x*p.x+p.z*p.z<18*18) continue;
                    (at,size,species)=(p,plant.scale,kind<4?lines[plant.line].Name:"Fungi");
                }
            return species!=null;
        }

        internal string Describe(Vector3 at)
        {
            foreach(var layer in layers)
            foreach(var patch in layer.patches)
                for(int i=0;i<patch.count;i++)
                {
                    ref var plant=ref patch.plants[i];
                    if(Math.Abs(patch.x*(double)layer.side+plant.root.x-east-at.x)>.01 || Math.Abs(patch.z*(double)layer.side+plant.root.z-north-at.z)>.01) continue;
                    var h=plant.harm;
                    return FormattableString.Invariant($"lie {h.Lie(game.EcologyTime):F2} dead {h.dead:F3} snapped {h.snapped} hinge {h.hinge:F2} lost {h.lost:F2} way {h.way}");
                }
            return "gone";
        }

        internal (int dead,int bent) Census()
        {
            int dead=0,bent=0;
            for(int species=1;species<layers.Length;species++)
                foreach(var patch in layers[species].patches)
                    for(int i=0;i<patch.count;i++)
                    {
                        if(patch.plants[i].harm.Dead) dead++;
                        else if(patch.plants[i].harm.Any) bent++;
                    }
            return (dead,bent);
        }
    }
}
#endif
