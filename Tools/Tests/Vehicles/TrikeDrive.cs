#if UNITY_EDITOR
using System;
using System.Collections;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Reflection;
using UnityEngine;
using UnityEngine.InputSystem;
using UnityEngine.InputSystem.LowLevel;
using Object=UnityEngine.Object;

namespace Heliopause
{
    public readonly partial struct LandingSite
    {
        internal const int DriveEast=-17768, DriveNorth=2716;

        // Stream the recorded clearing from startup, before the springs settle.
        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.BeforeSceneLoad)]
        static void DriveStart()
        {
            Environment.SetEnvironmentVariable("HELIOPAUSE_SITE_SEED",First.ToString());
            original[0]=uplands[0]=new Start(DriveEast,DriveNorth,default,default,default);
        }

        // A given clearing, kept free like one the game has chosen.
        internal static bool Claim(int east,int north)
        {
            if(!Survey(0,east,north,OceanWorld.Height(east,north),out var site,out _)) return false;
            Reserve(null);
            Current=site;
            ReservationEpoch++;
            return true;
        }
    }

    // One fixed drive with scripted controls, frame lengths, road and gravity.
    // After an intended handling change, run with HELIOPAUSE_HEADLESS=0 and 1.
    // Each run leaves its recording beside the log under the matching filename.
    public static partial class VehicleChecks
    {
        const BindingFlags Hidden=BindingFlags.Instance|BindingFlags.NonPublic|BindingFlags.Public;
        const int Every=10;

        // A straight road: a stone in the port wheel's path, a washboard, a
        // bank, then a crest. The shoulder is so wide that no turn runs off its edge.
        static float Road(float x,float z)
        {
            float y=0,a=(x+.389f)/.30f,b=(z-14)/.42f,d=1-a*a-b*b;
            if(d>0) y+=.115f*d*(2-d);
            if(z is >20 and <25) y+=.022f*Mathf.Sin((z-20)*6.2832f/1.25f);
            y+=.62f*Mathf.SmoothStep(0,1,(z-30)/4.2f)-.62f*Mathf.SmoothStep(0,1,(z-34.4f)/2.6f);
            return y+.045f*x*Mathf.SmoothStep(0,1,(z-40)/6)+.03f*Mathf.Sin(z*1.7f+x*.9f)*Mathf.InverseLerp(38,44,z);
        }

        internal static GameObject Lay(string name,Func<float,float,float> height,float wide,float from,float to,float cell,Vector3 at,Quaternion turn)
        {
            int nx=Mathf.RoundToInt(wide/cell)+1, nz=Mathf.RoundToInt((to-from)/cell)+1;
            var points=new Vector3[nx*nz];
            var strip=new List<int>(6*nx*nz);
            for(int j=0;j<nz;j++) for(int i=0;i<nx;i++)
            {
                float x=i*cell-wide*.5f, z=from+j*cell;
                points[j*nx+i]=new(x,height(x,z),z);
                if(i==0 || j==0) continue;
                int k=j*nx+i;
                strip.AddRange(new[]{k-nx-1,k-1,k,k-nx-1,k,k-nx});
            }
            var mesh=new Mesh{indexFormat=UnityEngine.Rendering.IndexFormat.UInt32,vertices=points,triangles=strip.ToArray()};
            mesh.RecalculateNormals();
            // The wheels accept streamed terrain by this name.
            var road=new GameObject("Ocean island",typeof(MeshFilter),typeof(MeshRenderer),typeof(MeshCollider));
            road.name=name;
            road.transform.SetPositionAndRotation(at,turn);
            road.GetComponent<MeshFilter>().sharedMesh=mesh;
            road.GetComponent<MeshCollider>().sharedMesh=mesh;
            road.GetComponent<MeshRenderer>().sharedMaterial=new Material(Shader.Find("Universal Render Pipeline/Lit")){color=new Color(.36f,.33f,.29f)};
            return road;
        }

        static void Press(params Key[] down)
        {
            InputSystem.QueueStateEvent(keys,new KeyboardState(down));
            InputSystem.Update();
        }

        static void Set(object on,string name,object value)
        {
            for(var type=on.GetType();type!=null;type=type.BaseType)
                if(type.GetField(name,Hidden|BindingFlags.DeclaredOnly) is FieldInfo field) { field.SetValue(on,value); return; }
            throw new MissingFieldException(on.GetType().Name,name);
        }

        // Without waiting for the struts to settle, so the frame is exact.
        static void Moor()
        {
            var site=LandingSite.Current;
            // A crash may have left a crater in the clearing.
            if(!LandingSite.Survey(0,(int)site.East,(int)site.North,OceanWorld.Height(site.East,site.North),out _,out _))
                site=LandingSite.Find(1);
            game.Local.Park(site);
            game.StopTurn(site.Pose);
        }

        static IEnumerator Board(float cargo)
        {
            var root=game.Trike.Root;
            game.GetComponent<CharacterController>().enabled=false;
            game.transform.position=root.position-root.right*1.2f;
            game.eyes.transform.SetPositionAndRotation(game.transform.position+Vector3.up*1.6f,
                Quaternion.LookRotation(root.position+Vector3.up*.6f-game.transform.position-Vector3.up*1.6f));
            Physics.SyncTransforms();
            game.Mount(game.Trike);
            Require(game.Trike.Riding,"take the saddle for the recorded drive");
            // Mount used to put the 37 kg trial case on the bed before the springs settled.
            game.Trike.Stow(0,cargo,1,FreightKind.Ore);
            Press();
            yield return null;
            yield return null;
        }

        static void Stand(Vector3 at,Quaternion facing)
        {
            var trike=game.Trike;
            // Whatever the last stretch did to it, rolled over or still in the air, ends here.
            typeof(Vehicle).GetMethod("Rest",Hidden).Invoke(trike,new object[]{at,facing});
            Set(trike,"steer",0f);
            Physics.SyncTransforms();
        }

        static readonly Key[] W={Key.W},S={Key.S},A={Key.W,Key.A},D={Key.W,Key.D},None={},Brake={Key.Space},Left={Key.S,Key.A},Slide={Key.Space,Key.D};

        static void Script(string label,List<float[]> trace,params (float seconds,Key[] hands)[] plan)
        {
            // Fly reads the rider's wind on each jump. Keep the air still for
            // these synchronous ticks, then restore the clearing's weather.
            var air=game.weather.LocalAir;
            var original=air.Conditions;
            object calm=original;
            typeof(Squall.FrontReading).GetField(nameof(Squall.FrontReading.Wind)).SetValue(calm,Vector3.zero);
            var conditions=typeof(Squall).GetProperty(nameof(Squall.Conditions));
            conditions.SetValue(air,calm);
            try { Drive(label,trace,plan); }
            finally { conditions.SetValue(air,original); }
        }

        static void Drive(string label,List<float[]> trace,(float seconds,Key[] hands)[] plan)
        {
            var trike=game.Trike;
            var frames=new[]{1/60f,1/60f,1/30f,1/144f,1/72f,.021f,1/60f,.05f};
            int n=0;
            foreach(var (seconds,hands) in plan)
                for(float t=0;t<seconds;)
                {
                    float dt=frames[n%frames.Length];
                    t+=dt;
                    Press(hands);
                    trike.Tick(game.Hands,dt);
                    if(n++%Every!=0) continue;
                    var p=trike.Root.localPosition;
                    var q=trike.Root.localRotation;
                    var s=trike.Model.Springs;
                    trace.Add(new[]{p.x,p.y,p.z,q.x,q.y,q.z,q.w,trike.Speed,trike.Steer,s.Heave,s.Pitch,s.Roll,
                        s[0].Compression,s[1].Compression,s[2].Compression,s[1].Load,trike.Impact,trike.ChargeKWh});
                }
            Press();
            Debug.Log(FormattableString.Invariant($"DRIVE {label} {n} frames to {trike.Root.localPosition:F4}, {trike.Speed:F3} m/s, blocked {trike.Guide.Contains("blocked")}"));
        }

        static IEnumerator TrikeDrive(List<float[]> trace)
        {
            var trike=game.Trike;
            // Where the trike stood in the build that was recorded.
            var berth=(new Vector3(-.85f,TrikeModel.Deck,-13.45f),trike.Root.rotation);
            var level=Quaternion.FromToRotation(Vector3.up,Quaternion.Inverse(LandingSite.Current.Pose)*Vector3.up);
            var at=new Vector3(70,24,-20);
            var road=Lay("Ocean island",Road,102,-6,102,.15f,at,level);
            foreach(float cargo in new[]{0f,37f})
            {
                Stand(berth.Item1,berth.Item2);
                yield return Board(cargo);
                game.enabled=false;
                Moor();
                trike.RestoreCharge(CargoTrike.BatteryKWh);
                trike.TogglePower();
                // Against the liner and the hatch, on plate.
                Script("hold",trace,(.8f,W),(.7f,A),(.5f,Brake),(1.1f,S),(.9f,Left),(1.4f,D),(.6f,None),(.5f,Brake));
                Stand(road.transform.TransformPoint(0,Road(0,-3),-3),level);
                Script("road",trace,(4.6f,W),(1.2f,None),(2.4f,W),(.8f,A),(.9f,D),(.7f,Slide),(1.5f,W),(1.6f,Brake),(1.8f,S),(1.2f,Left),
                    (3.5f,W),(.5f,D),(4,A),(1,None),(2.5f,W),(2,Brake));
                Stand(road.transform.TransformPoint(1,Road(1,32),32),level);
                trike.TogglePower();
                Script("coast",trace,(1.5f,None),(2,W),(3,None));
                // A glancing knock on a crate, then the same crate head on.
                trike.TogglePower();
                var crate=new GameObject("Trial crate",typeof(BoxCollider));
                crate.GetComponent<BoxCollider>().size=new(1,1,1);
                crate.transform.SetPositionAndRotation(road.transform.TransformPoint(-4.95f,Road(-4,12)+.6f,12),level*Quaternion.Euler(0,28,0));
                Stand(road.transform.TransformPoint(-4,Road(-4,4),4),level);
                Script("glance",trace,(3.2f,W),(.8f,Brake));
                Stand(road.transform.TransformPoint(-5,Road(-5,5),5),level);
                Script("crate",trace,(2.4f,W),(1,S),(.8f,Brake));
                Object.DestroyImmediate(crate);
                game.enabled=true;
                yield return null;
                Stand(berth.Item1,berth.Item2);
                typeof(CargoTrike).GetMethod("ReleaseRider",Hidden).Invoke(trike,null);
                yield return null;
            }
            trike.Stow(0,0);
            Object.DestroyImmediate(road);
        }

        // A knock against a slanting wall has to come from its face. The box that asks
        // is off while somebody rides, and Unity then answers that nothing touches.
        static void Slant()
        {
            var trike=game.Trike;
            var chassis=(BoxCollider)typeof(Vehicle).GetField("chassis",Hidden).GetValue(trike);
            bool solid=chassis.enabled;
            var turn=Quaternion.Euler(0,28,0);
            var face=turn*Vector3.back;
            var shape=trike.Spec.Shape;
            var wall=new GameObject("Trial wall",typeof(BoxCollider));
            wall.GetComponent<BoxCollider>().size=new(6,3,1);
            wall.transform.SetPositionAndRotation(new Vector3(70,24,40),turn);
            Physics.SyncTransforms();
            float reach=.5f+Mathf.Abs(face.x)*shape.Half.x+Mathf.Abs(face.z)*shape.Half.z-.05f;
            var asked=new object[]{wall.transform.position+face*reach-Vector3.up*shape.Lift,Quaternion.identity,null};
            chassis.enabled=false;
            bool hit=(bool)typeof(Vehicle).GetMethod("Obstructed",Hidden).Invoke(trike,asked);
            var normal=(Vector3)asked[2];
            Require(hit && !chassis.enabled && Vector3.Dot(normal,face)>.998f,
                FormattableString.Invariant($"a wall that slants 28 degrees pushes a ridden trike back along its face, {normal:F2} for {face:F2}"));
            chassis.enabled=solid;
            Object.DestroyImmediate(wall);
        }

        static IEnumerator Recorded()
        {
            var trace=new List<float[]>();
            yield return TrikeDrive(trace);
            var output=Environment.GetEnvironmentVariable("HELIOPAUSE_CAPTURES");
            var golden=Environment.GetEnvironmentVariable("HELIOPAUSE_TRIKE_DRIVE");
            using(var file=new StreamWriter(Path.Combine(output,Path.GetFileName(golden))))
                foreach(var row in trace)
                    file.WriteLine(string.Join(" ",Array.ConvertAll(row,v=>BitConverter.SingleToInt32Bits(v).ToString("x8",CultureInfo.InvariantCulture))));
            var lines=File.ReadAllLines(golden);
            Require(lines.Length==trace.Count,$"the recorded drive has {lines.Length} samples, this one {trace.Count}");
            int same=0;
            float place=0,turn=0,pace=0,spring=0;
            for(int i=0;i<lines.Length;i++)
            {
                var old=Array.ConvertAll(lines[i].Split(' '),w=>BitConverter.Int32BitsToSingle(int.Parse(w,NumberStyles.HexNumber,CultureInfo.InvariantCulture)));
                var now=trace[i];
                bool exact=true;
                for(int k=0;k<now.Length;k++) exact&=BitConverter.SingleToInt32Bits(now[k])==BitConverter.SingleToInt32Bits(old[k]);
                if(exact) same++;
                else if(same==i) Debug.Log($"DRIVE first difference at sample {i}: {string.Join(" ",now)} was {string.Join(" ",old)}");
                place=Mathf.Max(place,Vector3.Distance(new(now[0],now[1],now[2]),new(old[0],old[1],old[2])));
                turn=Mathf.Max(turn,Quaternion.Angle(new(now[3],now[4],now[5],now[6]),new(old[3],old[4],old[5],old[6])));
                pace=Mathf.Max(pace,Mathf.Abs(now[7]-old[7]));
                for(int k=9;k<15;k++) spring=Mathf.Max(spring,Mathf.Abs(now[k]-old[k]));
            }
            // Another processor may round a sine differently. A millimetre in
            // three hundred metres is still the same drive.
            Require(place<.001f && turn<.05f && pace<.001f && spring<.0005f,
                FormattableString.Invariant($"the trike repeats its recorded drive, {same} of {lines.Length} samples bit for bit, at most {1000*place:F4} mm, {turn:F4} degrees, {pace:F5} m/s and {1000*spring:F4} mm of spring apart"));
        }
    }
}
#endif
