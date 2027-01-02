#if UNITY_EDITOR
using System;
using System.Collections;
using UnityEngine;
using Kind=Heliopause.GroundBed.Kind;

namespace Heliopause
{
    public static partial class RutChecks
    {
        // Ground of one kind under all four shoes. The clearings of a new journey come first.
        internal static bool SeekShoes(int world,Kind kind,out LandingSite site)
        {
            OceanWorld.World=world;
            bool Under(double x,double z)
            {
                foreach(var foot in LandingGear.Feet)
                {
                    var bed=Bed(x+foot.x,z+foot.z,out float y,out _);
                    if(y<2.5f || bed.Surface!=kind || kind==Kind.Rock && bed.Hard<1) return false;
                }
                return true;
            }
            for(uint seed=1;world==0 && seed<60;seed++)
            {
                site=LandingSite.Find(seed);
                if(Under(site.East,site.North)) return true;
            }
            var random=new System.Random(77+(int)kind);
            for(int k=0;k<200000;k++)
            {
                int x=4*random.Next(-50000,50000), z=4*random.Next(-50000,50000);
                if(Under(x,z) && LandingSite.Survey(world,x,z,OceanWorld.Height(x,z),out site,out _)) return true;
            }
            site=default;
            return false;
        }

        // HELIOPAUSE_SHIP=Swift HELIOPAUSE_LOOK_VIEWS=dent-van,
        // or dent-van-soil and so on for one ground. A shoe of the
        // small van on grass, earth and rock, and its place after she has gone.
        static IEnumerator DentVan()
        {
            if(game.Hull!=ShipType.Swift) throw new InvalidOperationException("Use a Swift");
            foreach(var (world,kind) in new[]{(0,Kind.Grass),(0,Kind.Soil),(OceanWorld.Ochre,Kind.Rock)})
            {
                string name="van-"+kind.ToString().ToLowerInvariant();
                if(!Wanted("dent-van") && !Wanted("dent-"+name)) continue;
                if(!SeekShoes(world,kind,out var site)) { Log($"no landing on {name}"); continue; }
                yield return Park(site);
                Hidden("SetStation",Expedition.Station.Walking);
                Stand(new Vector2(7,-9));
                yield return Sun(24);
                yield return frames(150);
                Report(name);
                int last=Heavy.Newest;
                float deepest=0;
                for(int i=0;i<4;i++) deepest=Mathf.Max(deepest,Sunk(i));
                Require(kind==Kind.Rock ? deepest<.003f : deepest>.01f && deepest<=game.Hull.Shoe.Rim,$"{name}: soft ground gives way, rock does not");

                float s=-RenderSettings.sun.transform.forward.x>0 ? -1 : 1;
                var foot=LandingGear.Feet[s<0?2:3];
                IEnumerator Shoe(string when,Vector3 shift)
                {
                    var at=foot+shift;
                    yield return shot($"{name}-{when}",On(Flat(at+new Vector3(s*1.5f,0,-1.1f)),.85f),On(Flat(at),.03f),48);
                }
                yield return Shoe("standing",default);

                double east=East,north=North;
                bool moved=false;
                var random=new System.Random(5);
                for(int i=0;i<4000 && !moved;i++)
                {
                    int dx=random.Next(-25,26), dz=random.Next(-25,26), x=(int)Math.Round(east/4)*4+4*dx, z=(int)Math.Round(north/4)*4+4*dz;
                    if(dx*dx+dz*dz<36) continue;
                    if(!LandingSite.Survey(world,x,z,OceanWorld.Height(x,z),out var next,out _)) continue;
                    yield return Park(next);
                    moved=true;
                }
                if(!moved) { Log($"no second landing beside {name}"); continue; }
                var away=Quaternion.Inverse(game.Rotation)*new Vector3((float)(east-East),0,(float)(north-North));
                Stand(Flat(away+new Vector3(7,0,-9)));
                yield return frames(150);
                int left=0;
                for(int i=Math.Max(0,last-3);i<=last;i++) if(Heavy.Holds(i) && !Heavy.At(i).held && Heavy.At(i).Deepest>.01f) left++;
                Log($"{name}: {left} prints stay behind");
                Require(kind==Kind.Rock ? left==0 : left==4,$"{name}: four prints stay in soft ground, none on rock");
                yield return Shoe("left",away);
            }
        }
    }
}
#endif
