#if UNITY_EDITOR
using System;
using System.Collections;
using System.Reflection;
using UnityEngine;
using Kind=Heliopause.GroundBed.Kind;

namespace Heliopause
{
    // What the ramp and the shoes of a parked ship leave on each kind of
    // ground. HELIOPAUSE_LOOK_VIEWS=dents photographs all of them, dent-sand
    // and so on one of them. dent-checks and dent-cost are in DentChecks.cs, the
    // awkward landings in DentTrials.cs.
    public static partial class RutChecks
    {
        static readonly (int world,Kind kind)[] Grounds={(1,Kind.Sand),(1,Kind.Soil),(0,Kind.Grass),(0,Kind.Mud),(3,Kind.Snow),(1,Kind.Gravel),(OceanWorld.Ochre,Kind.Rock)};
        static LandingGear Undercarriage => game.damage.skin.GetComponent<LandingGear>();

        static object Hidden(string name,params object[] with) =>
            typeof(Expedition).GetMethod(name,BindingFlags.Instance|BindingFlags.NonPublic|BindingFlags.Public).Invoke(game,with);

        // Planet plane coordinates from the ship, as Read and On use them.
        static Vector2 Flat(Vector3 p) => new((game.Rotation*p).x,(game.Rotation*p).z);

        // A landing with one kind of ground under every shoe and the toe.
        static bool SeekPad(int world,Kind kind,out LandingSite site)
        {
            OceanWorld.World=world;
            var random=new System.Random(77+(int)kind);
            float toe=game.Model.Rig.Plan.ramp.toe.z;
            site=default;
            float best=0;
            // Only the clearings of a new journey keep trees away from the ship.
            for(uint seed=1;kind==Kind.Grass && seed<60;seed++)
            {
                site=LandingSite.Find(seed);
                bool turf=true;
                foreach(var p in new[]{new Vector2(-1.8f,toe),new Vector2(0,toe),new Vector2(1.8f,toe),new Vector2(LandingGear.Feet[2].x,LandingGear.Feet[2].z),new Vector2(LandingGear.Feet[3].x,LandingGear.Feet[3].z)})
                    turf&=Bed(site.East+p.x,site.North+p.y,out _,out _).Surface==kind;
                if(turf) return true;
            }
            for(int k=0,found=0;k<900000 && found<12;k++)
            {
                int x=4*random.Next(-50000,50000), z=4*random.Next(-50000,50000);
                bool Same(double dx,double dz)
                {
                    var bed=Bed(x+dx,z+dz,out float y,out _);
                    return y>2.5f && bed.Surface==kind;
                }
                if(!Same(0,toe)) continue;
                bool all=true;
                foreach(var foot in LandingGear.Feet) all&=Same(foot.x,foot.z);
                if(!all || !Same(-1.8,toe) || !Same(1.8,toe) || !Same(0,toe-1)) continue;
                if(!LandingSite.Survey(world,x,z,OceanWorld.Height(x,z),out var pad,out _) || pad.Normal.y<=best) continue;
                (best,site)=(pad.Normal.y,pad);
                found++;
            }
            return best>0;
        }

        static IEnumerator Gate(bool open)
        {
            if(game.RampRequested!=open && !game.ToggleCargoRamp()) throw new InvalidOperationException("The ramp does not answer");
            yield return frames(210);
            if(open!=game.CargoRamp.Open) throw new InvalidOperationException($"The ramp stopped at {game.CargoRamp.Progress:F2}, wanted {open}, asked {game.RampRequested}, pilot at {game.transform.position}, trike in the way {game.Trike?.BlocksRamp}, landed {game.FreightLanded}, settled {game.Local.Settled}, paused {game.Paused}");
        }

        // Land, get out and stand clear of the ramp.
        static IEnumerator Land(LandingSite site)
        {
            yield return Park(site);
            Hidden("SetStation",Expedition.Station.Walking);
            Stand(new Vector2(9,-31));
            yield return frames(60);
        }

        static IEnumerator Dents()
        {
            if(Wanted("dent-erosion")) Footprints.CheckErosion();
            if(Wanted("dent-checks") || Wanted("dent-scratch")) yield return DentChecks();
            if(Wanted("dent-cost")) yield return DentCosts();
            yield return Trials();
            yield return DentVan();
            foreach(var (world,kind) in Grounds)
            {
                string name=kind.ToString().ToLowerInvariant();
                if(!Wanted("dents") && !Wanted("dent-"+name)) continue;
                if(!SeekPad(world,kind,out var site)) { Log($"no landing on {name}"); continue; }
                yield return Land(site);
                yield return Sun(24);
                var ramp=game.CargoRamp;
                // The moment the toe settles, with the clock all but stopped.
                if(!game.ToggleCargoRamp()) throw new InvalidOperationException("The ramp does not answer");
                for(int i=0;i<300 && !ramp.Open;i++) yield return frames(1);
                yield return frames(8);
                float pace=Time.captureDeltaTime;
                Time.captureDeltaTime=1e-5f;
                yield return shot($"{name}-settling",On(Flat(ramp.Tip+new Vector3(1.6f,0,-3.1f)),1.1f),On(Flat(ramp.Tip+new Vector3(.2f,0,0)),.12f),54);
                Time.captureDeltaTime=pace;
                yield return Gate(true);
                yield return frames(40);
                Report(name);
                float Blown(Vector3 p) => Bed(East+Flat(p).x,North+Flat(p).y,out _,out _).Dune;
                Log($"{name}: blown sand {Blown(ramp.Tip):F2} under the toe, {Blown(LandingGear.Feet[2]):F2} under a shoe");
                var light=-RenderSettings.sun.transform.forward;
                // Stand down sun, so the walls and the bank show.
                float s=light.x>0 ? -1 : 1;
                var tip=ramp.Tip;
                Vector3 toeEye=tip+new Vector3(s*2.75f,0,-.95f), toeAt=tip+new Vector3(s*1.45f,0,-.02f);
                Vector3 On3(Vector3 p,float height) => On(Flat(p),height);
                IEnumerator Toe(string when)
                {
                    yield return shot($"{name}-toe-{when}",On3(toeEye,.62f),On3(toeAt,0),50);
                    yield return shot($"{name}-toe-low-{when}",On3(tip+new Vector3(s*2.6f,0,-.35f),.20f),On3(tip+new Vector3(s*.9f,0,.05f),.02f),46);
                    yield return shot($"{name}-ramp-{when}",On3(tip+new Vector3(s*3.0f,0,-3.2f),1.70f),On3(tip+new Vector3(s*.2f,0,.1f),.05f),56);
                }
                yield return Toe("down");
                int aft=s<0?2:3;
                var foot=LandingGear.Feet[aft];
                IEnumerator Shoe(string when,Vector3 shift)
                {
                    var at=foot+shift;
                    yield return shot($"{name}-shoe-{when}",On3(at+new Vector3(s*1.75f,0,-1.25f),.70f),On3(at+new Vector3(s*.15f,0,-.05f),.05f),48);
                }
                yield return Shoe("standing",default);
                yield return Sun(7);
                yield return shot($"{name}-ramp-down-low-sun",On3(tip+new Vector3(s*3.0f,0,-3.2f),1.70f),On3(tip+new Vector3(s*.2f,0,.1f),.05f),56);
                yield return Shoe("standing-low-sun",default);
                yield return Sun(24);
                yield return Gate(false);
                yield return Toe("lifted");
                if(kind==Kind.Sand) Require(Heavy.At(Heavy.Newest) is { held:false,lip:true },"the toe leaves its mark behind");
                if(kind==Kind.Grass) yield return shot("grass-above-lifted",On3(tip+new Vector3(s*1.2f,0,-2.6f),3.4f),On3(tip+new Vector3(0,0,.2f),0),60);

                // Put the ship down again near by and walk back.
                double east=site.East,north=site.North;
                bool moved=false;
                for(int i=0;i<200 && !moved;i++)
                {
                    int dx=4*((i%5)-2), dz=48+4*(i/5);
                    int x=(int)Math.Round(east/4)*4+dx, z=(int)Math.Round(north/4)*4+dz;
                    if(LandingSite.Survey(world,x,z,OceanWorld.Height(x,z),out var next,out _))
                    {
                        yield return Park(next);
                        moved=true;
                    }
                }
                if(!moved) { Log($"no second landing beside {name}"); continue; }
                var away=Quaternion.Inverse(game.Rotation)*new Vector3((float)(east-East),0,(float)(north-North));
                Vector3 At(Vector3 p) => away+p;
                Stand(Flat(At(new(9,0,-31))));
                yield return frames(60);
                yield return Shoe("left",away);
                yield return shot($"{name}-ramp-left",On3(At(tip+new Vector3(s*3.0f,0,-3.2f)),1.70f),On3(At(tip+new Vector3(s*.2f,0,.1f)),.05f),56);
                yield return shot($"{name}-pad-left",On3(At(new(s*6.5f,0,-28)),3.2f),On3(At(new(0,0,-12)),0),62);
                yield return Sun(7);
                yield return Shoe("left-low-sun",away);
                yield return shot($"{name}-ramp-left-low-sun",On3(At(tip+new Vector3(s*3.0f,0,-3.2f)),1.70f),On3(At(tip+new Vector3(s*.2f,0,.1f)),.05f),56);
                yield return shot($"{name}-pad-left-low-sun",On3(At(new(s*6.5f,0,-28)),3.2f),On3(At(new(0,0,-12)),0),62);
            }
        }
    }
}
#endif
