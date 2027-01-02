using System;
using System.Collections;
using System.Collections.Generic;
using System.IO;
using System.Reflection;
using Unity.Mathematics;
using UnityEngine;

namespace Heliopause
{
    // The guest digs in soil, then in rock, and pours it out again. The captain stands
    // beside him and has to see, hear and name the same. Both need a window, so
    // CREW_SEE=/path python3 run.py hose
    public sealed partial class TwoPilots
    {
        static bool Hosing=>Environment.GetEnvironmentVariable("CREW_HOSE")=="1";
        static readonly bool WithClaw=Environment.GetEnvironmentVariable("CREW_CLAW")=="1";
        const BindingFlags Inside=BindingFlags.Instance|BindingFlags.Public|BindingFlags.NonPublic;
        static T Field<T>(object of,string name) => (T)of.GetType().GetField(name,Inside).GetValue(of);

        static void HoseChecks()
        {
            var sent=new CrewHose.Record { Doing=GroundTool.Work.Give,At=new Heliopause.Place(0,1200.5,-88.25,31.5),Drop=.5f,Outward=Vector3.up,Brush=.8f,Level=.5f,Load=new float4(.25f,0,.25f,.5f) };
            var bytes=CrewHose.Record.Encode(sent);
            Verify(CrewHose.Record.Decode(bytes,out var got) && got.Doing==sent.Doing && Heliopause.Place.Distance(got.At,sent.At)<.002f && got.Drop==.5f && Mathf.Abs(got.Brush-.8f)<1e-5f && got.Load.Equals(sent.Load),
                $"a pour survives the wire in {bytes.Length} bytes");
            Verify(!CrewHose.Record.Decode(bytes[..^1],out _) && !CrewHose.Record.Decode(new byte[bytes.Length+1],out _),"reject a cut and a padded pour");
            var oil=new CrewHose.Record { Oil=true,At=sent.At,Outward=new Vector3(.28f,.96f,0) };
            bytes=CrewHose.Record.Encode(oil);
            Verify(!CrewHose.Record.Decode(bytes[..^1],out _),"reject a cut oil intake");
            Verify(CrewHose.Record.Decode(bytes,out got) && got.Oil && got.Doing==GroundTool.Work.None &&
                Heliopause.Place.Distance(got.At,oil.At)<.002f && Vector3.Distance(got.Outward,oil.Outward)<.01f,
                "oil intake keeps its place and slope without running the soil hose");
            var idle=CrewHose.Record.Encode(new CrewHose.Record { Level=.75f });
            Verify(CrewHose.Record.Decode(idle,out got) && !got.Active && got.Level==.75f,$"letting go says how full it is in {idle.Length} byte");
            sent.Outward=Vector3.zero;
            Verify(!CrewHose.Record.Decode(CrewHose.Record.Encode(sent),out _),"reject ground that faces nowhere");
            sent.Outward=Vector3.up;
            sent.Load=default;
            Verify(!CrewHose.Record.Decode(CrewHose.Record.Encode(sent),out _),"reject a pour of nothing");
            sent.Brush=9;
            Verify(CrewHose.Record.Encode(sent)==null,"a brush that no hose has is not sent");
        }

        static int Most(float4 a) { int k=0; for(int i=1;i<4;i++) if(a[i]>a[k]) k=i; return k; }

        IEnumerator PairOfHoses()
        {
            HoseChecks();
            crew.Shelf=Role+".";
            crew.OpenMenu();
            crew.Name=IsHost ? Captain : Visitor;
            crew.Address="127.0.0.1";
            if(IsHost) crew.Host(); else crew.Join();
            yield return Wait("connected",()=>crew.Active && !game.AtTitle && crew.Me!=null,60);
            if(crew.MenuOpen) crew.CloseMenu();
            if(IsHost) File.WriteAllText(Path.Combine(Run,"listening"),"");
            yield return Wait("both pilots connected",()=>crew.Pilots?.Length==2 && Find(0)!=null && Find(1)!=null,120);
            (host,guest)=(0,1);
            yield return Wait("both landed",()=>Find(host).Frame.Landed && Find(guest).Frame.Landed);
            // Behind the loading view the game runs without hands.
            yield return Wait("the loading view is gone",()=>!game.Boarding && game.Hands.Context!=Ctx.Entry,90);
            if(game.Seat!=Expedition.Station.Walking) yield return Wait("on his feet",()=>{ if(game.Seat!=Expedition.Station.Walking && !game.ChangingSeat) Hand("Interact"); return game.Seat==Expedition.Station.Walking && !game.ChangingSeat; });
            // Landing is replicated before the guest finishes loading the terrain.
            yield return Sync("hose-loaded");
            int world=OceanWorld.World;
            double x=0,z=0,rx=0,rz=0;
            // Thin soil on level ground. The second place is laid bare down to the rock.
            yield return Agree("places",()=>
            {
                double e=game.Latitude*OceanWorld.Radius,n=game.SurfaceAngle*OceanWorld.Radius;
                for(int i=0;i<4000;i++)
                {
                    double turn=i*2.39996,far=24+i*.03,a=e+far*Math.Sin(turn),b=n+far*Math.Cos(turn);
                    float Bare(double u,double v)=>OceanWorld.IntactHeight(u,v);
                    if(OceanWorld.SandAt(world,a,b).share>.02f || Strata.Layers(world,a+4,b).y>.7f || Bare(a,b)<1 ||
                        Math.Abs(Bare(a+4,b)-Bare(a,b))>.8 || Math.Abs(Bare(a+2,b-3)-Bare(a+2,b+3))>.8) continue;
                    return new[]{a,b,a+4,b};
                }
                return new double[]{0,0,0,0};
            },n=>(x,z,rx,rz)=(n[0],n[1],n[2],n[3]));
            Verify(x!=0 || z!=0,"thin soil near the ship");
            float thick=Strata.Layers(world,rx,rz).y;
            if(IsHost) for(int i=-1;i<=1;i++)
                Verify(GroundLedger.Submit(world,new GroundChange(GroundKind.Dig,rx+i,OceanWorld.IntactHeight(rx,rz)-thick-.35+1,rz+.5,new float3(0,0,1.5f),1)),"laid bare");
            yield return Wait("the bare rock on both machines",()=>GroundLedger.Count>=3);
            if(!IsHost)
            {
                var tool=WithClaw?Inventory.Tool.Grip:Inventory.Tool.Mover;
                var slots=game.Pack.Store.Slots;
                int at=Array.FindIndex(slots,s=>s.Item==tool);
                if(at<0) slots[0]=ItemStack.Of(tool); else (slots[0],slots[at])=(slots[at],slots[0]);
                game.Pack.Store.Revision++;
                if(!WithClaw) typeof(Inventory).GetField("equipped",Inside).SetValue(game.Pack,tool);
            }
            yield return Dig("soil",x,z,false);
            yield return Dig("rock",rx,rz,false);
            yield return Dig("pour",x-3,z,true);
            finished=true;
            Debug.Log("CREW DONE "+Role);
            Application.Quit(0);
        }

        IEnumerator Choose(Inventory.Tool tool,HeldTools.ClawMode mode)
        {
            if(!IsHost) typeof(Expedition).GetMethod("DrawChoice",Inside).Invoke(game,new object[]{tool});
            var hoses=Field<IDictionary>(crew.Get<CrewHose>(),"hoses");
            yield return Wait("both see the guest switch to "+mode,()=>
            {
                var claw=IsHost ? (hoses.Contains(guest)?Field<HeldTools.ClawMotion>(hoses[guest],"miner")?.Rig:null) : game.Tools.InHand;
                return claw?.Mode==mode && claw.Root.gameObject.activeInHierarchy &&
                    (mode!=HeldTools.ClawMode.Dig || claw.Open>=50);
            });
            yield return Sync("claw-"+mode);
        }

        IEnumerator Dig(string what,double x,double z,bool pour)
        {
            double Level() => GroundLedger.Top(x,z,OceanWorld.IntactHeight(x,z))-OceanWorld.Height(x,z);
            // On his left, where the canister is.
            if(IsHost) yield return StandAt(x-1.7,z-1.5); else yield return StandAt(x,z-1.9);
            LookAt(Spot(x,z,(float)Level()));
            yield return new WaitForSeconds(2);
            if(WithClaw && what=="soil")
            {
                yield return Choose(Inventory.Tool.Detector,HeldTools.ClawMode.Scan);
                yield return Choose(Inventory.Tool.Mover,HeldTools.ClawMode.Dig);
            }
            float4 sum=0;
            // Either window can lose focus. Silence() mutes output, but the crew mixer needs to run.
            if(game.Paused) typeof(Expedition).GetMethod("SetPaused",Inside).Invoke(game,new object[]{false});
            if(!IsHost)
            {
                yield return Wait("the hose is in hand",()=>game.Cutter.Free);
                yield return Sync(what+"-ready");
                if(!game.TryGetComponent<HeldTrigger>(out var trigger)) (trigger=game.gameObject.AddComponent<HeldTrigger>()).Game=game;
                trigger.Pulled=pour?Heliopause.Act.Pour:Heliopause.Act.Dig;
                double end=now+3;
                float yaw=Field<float>(game,"yaw");
                while(now<end)
                {
                    typeof(Expedition).GetField("yaw",Inside).SetValue(game,yaw+9*Mathf.Sin(Time.time*3));
                    if(game.Cutter.Told.Doing!=GroundTool.Work.None) sum+=pour?game.Cutter.Stream.Load:game.Cutter.Stuff;
                    yield return null;
                }
                trigger.Pulled=null;
                sum/=Mathf.Max(1e-4f,math.csum(sum));
                Verify(sum[Most(sum)]>.2f,$"the digger works in {sum}, aimed {Field<bool>(game.Cutter,"aimed")}, blocked {Field<bool>(game.Cutter,"blocked")}, free {game.Cutter.Free}, holds {game.Cutter.Hopper:F2} m3, '{game.Message}'");
                yield return new WaitForSeconds(1.5f);
                Tell(what,Numbers(sum.x,sum.y,sum.z,sum.w,game.Cutter.Level));
                yield return Sync(what+"-seen");
                yield break;
            }
            var hoses=(IDictionary)typeof(CrewHose).GetField("hoses",Inside).GetValue(crew.Get<CrewHose>());
            yield return Wait("his hose is drawn in his hand",()=>hoses.Contains(guest) && Field<int>(hoses[guest],"held")>=Time.frameCount-1);
            var hose=hoses[guest];
            // Lent with the first stroke, and given back when its last grain has landed.
            GroundStream stream=null;
            yield return Sync(what+"-ready");
            int most=0, frames=0;
            float peak=0, far=0, pressure=0;
            var lanes=Field<Array>(game.sounds.Nearby,"lanes");
            float? HoseVolume()
            {
                var lane=lanes.GetValue((int)CrewVoices.Kind.Hose);
                if(lane==null) return null;
                float? Volume(string name)
                {
                    var slot=Field<object>(lane,name);
                    var voice=Field<AudioSource>(slot,"voice");
                    if(Field<object>(slot,"owner")==stream && voice && voice.isPlaying) return voice.volume;
                    return null;
                }
                return Volume("front") ?? Volume("tail");
            }
            bool pictured=false;
            var rig=Field<MoverRig>(hose,"rig");
            var claw=Field<HeldTools.ClawMotion>(hose,"miner")?.Rig;
            float Fill() => WithClaw?Field<float>(claw,"level"):Field<float>(rig,"shown");
            var lamps=WithClaw?Array.Empty<MeshRenderer>():Field<MeshRenderer[]>(rig,"lamps");
            int Lit() { int n=0; foreach(var lamp in lamps) if(lamp.sharedMaterial.name=="Lamp, lit") n++; return n; }
            float before=Fill();
            var ran=new HashSet<int>();
            double began=now;
            string report;
            while((report=Said(what,false))==null)
            {
                if(now-began>60) throw new TimeoutException($"No guest {what} report after 60 s, saw {frames} active frames and up to {most} grains");
                yield return new WaitForEndOfFrame();
                stream=Field<GroundStream>(hose,"stream") ?? stream;
                if(stream==null) continue;
                most=Mathf.Max(most,stream.Count);
                if(!Field<bool>(hose,"on")) continue;
                frames++;
                if(WithClaw) pressure=Mathf.Max(pressure,Field<float>(claw,"pressure"));
                for(int i=0;i<lamps.Length;i++) if(lamps[i].sharedMaterial.name=="Lamp, lit") ran.Add(i);
                if(frames==5) LookAt(Vector3.Lerp(Field<Vector3>(hose,"mouth"),game.Cutter.Seen(Field<double3>(hose,"at")),.3f));
                sum+=pour?stream.Load:Field<float4>(hose,"stuff");
                peak=Mathf.Max(peak,HoseVolume() ?? 0);
                far=Mathf.Max(far,Vector3.Distance(Field<Vector3>(hose,"mouth"),game.Cutter.Seen(Field<double3>(hose,"at"))));
                if(pictured || frames<30 || string.IsNullOrEmpty(Seen)) continue;
                pictured=true;
                var image=ScreenCapture.CaptureScreenshotAsTexture();
                File.WriteAllBytes(Path.Combine(Seen,"hose-"+what+".png"),image.EncodeToPNG());
                Destroy(image);
            }
            sum/=Mathf.Max(1e-4f,math.csum(sum));
            var his=Numbers(report);
            var said=new float4((float)his[0],(float)his[1],(float)his[2],(float)his[3]);
            Verify(frames>20 && most>10,$"the captain sees {what} fly, {most} grains in {frames} frames, at most {far:F1} m from nozzle to ground");
            Verify(peak>.005f,$"and hears the guest hose, peak volume {peak:F4}");
            Verify(math.cmax(math.abs(sum-said))<.25f && Most(sum)==Most(said),$"the same ground on both machines, {sum} here and {said} there");
            float full=Fill();
            Verify(Mathf.Abs(full-(float)his[4])<.04f && (pour?full<before:full>before),$"his canister went from {before:F3} to {full:F3} in the eyes of the captain, and holds {his[4]:F3}");
            if(WithClaw) Verify(pressure>0,$"the claw hose pulsed under pressure {pressure:F2}");
            else Verify(ran.Count==lamps.Length,$"{ran.Count} of {lamps.Length} lamps ran round, {Lit()} stay lit");
            yield return Wait("still again once he lets go",()=>stream.Count==0 && HoseVolume()==null,5);
            yield return Sync(what+"-seen");
        }
    }

    // A player without the focus gets no buttons. So a finger is laid on the action itself,
    // in the frame's own reading of the hands, before anybody asks for it.
    [DefaultExecutionOrder(-1000)]
    public sealed class HeldTrigger : MonoBehaviour
    {
        internal Expedition Game;
        internal Act? Pulled;
        void Update()
        {
            if(Pulled is not Act act) return;
            Game.Hands.Tick(Game);
            ((bool[])typeof(Hands).GetField("kept",BindingFlags.Instance|BindingFlags.NonPublic).GetValue(Game.Hands))[(int)act]=true;
        }
    }
}
