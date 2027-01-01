using System;
using System.Collections;
using System.IO;
using UnityEngine;
using static Heliopause.OceanWorld;

namespace Heliopause
{
    public static partial class LookViews
    {
        // Measure the bottom of each skinned hoof, using the same four
        // weights and bone rows as FaunaRig.shader before Flush releases them.
        static string SoleGaps(FaunaModels models,FaunaContact p)
        {
            var build=FaunaModels.Build(p.Species);
            var asset=Resources.Load<TextAsset>(build.Name);
            var r=new FaunaRig.Reader(asset.bytes,new FaunaRig.Batch());
            r.Int();
            int joints=r.Int();
            r.Int();
            for(int i=0;i<joints;i++) _=new FaunaRig.Bone(ref r);
            int count=r.Int();
            r.Int();
            var points=new Vector3[count];
            var weights=new Vector4[count];
            for(int i=0;i<count;i++)
            {
                points[i]=r.Three();
                r.Three(); r.Four(); r.Float(); r.Float();
                weights[i]=r.Four();
                r.Four();
            }
            float[] gap=new float[2*build.Rows];
            Array.Fill(gap,float.PositiveInfinity);
            for(int i=0;i<count;i++)
            {
                var bones=new Vector4(r.Byte(),r.Byte(),r.Byte(),r.Byte());
                var v=points[i];
                if(v.y<-.01f || v.y>.065f) continue;
                int foot=-1;
                float best=.14f*.14f;
                for(int j=0;j<gap.Length;j++)
                {
                    float d=(v-FaunaModels.Foot(p.Species,j)).sqrMagnitude;
                    if(d<best) (foot,best)=(j,d);
                }
                if(foot<0) continue;
                var at=Vector3.zero;
                for(int j=0;j<4;j++)
                {
                    if(weights[i][j]==0) continue;
                    var point=v;
                    if(!models.Carried(p,(int)bones[j],ref point)) throw new InvalidOperationException("Missing hoof pose");
                    at+=(point-p.Position)*weights[i][j];
                }
                at=game.Rotation*at;
                if(!TryFloor(p.East+at.x,p.North+at.z,out float floor)) throw new InvalidOperationException("Missing ground");
                gap[foot]=Mathf.Min(gap[foot],1000*(at.y+(game.Rotation*p.Position).y+game.Local.Position.y-floor));
            }
            return string.Join(" ",Array.ConvertAll(gap,g=>g.ToString("F1")));
        }

        // Sample inside the same 4 m triangle that the field will use.
        // The area immediately around a clearing can be almost level.
        static (double x,double z) TwentyDegreeBank(LandingSite start)
        {
            double x=0,z=0;
            float best=float.PositiveInfinity;
            for(int k=1;k<=40000;k++)
            {
                double range=60+Math.Sqrt(k)*18;
                double e=4*Math.Floor((start.East+range*Math.Cos(k*2.4))/4)+1.2;
                double n=4*Math.Floor((start.North+range*Math.Sin(k*2.4))/4)+1.2;
                float h=OceanWorld.RiverTriangle(e,n).x;
                if(h<Waterline(e,n)+2) continue;
                float dx=OceanWorld.RiverTriangle(e+1,n).x-h,dz=OceanWorld.RiverTriangle(e,n+1).x-h;
                float error=Mathf.Abs(Mathf.Rad2Deg*Mathf.Atan(new Vector2(dx,dz).magnitude)-20);
                if(error>=best || error>.45f || !LifeLand.Sample(e,n,out var g) || g.Canopy>.22f) continue;
                (x,z,best)=(e,n,error);
                if(best<.03f) break;
            }
            if(!float.IsFinite(best)) throw new InvalidOperationException("No 20 degree bank in range");
            return (x,z);
        }

        [LookView("landing-hooves")]
        static IEnumerator LandingHooves(Vector3 spot,Vector3 light)
        {
            deadline+=600;
            OceanWorld.World=0;
            if(ReliefMap.Revision!=ReliefMap.Current)
                throw new InvalidOperationException("Use relief:landing-hooves for the new land");
            Helmet(false);
            game.Pack.Stow();
            game.enabled=false;
            Call(game,"SetStation",Expedition.Station.Walking);
            foreach(var part in game.GetComponentsInChildren<Renderer>()) part.enabled=false;
            var start=LandingSite.Current;
            var plants=game.weather.GetComponent<FloraField>();
            var models=new FaunaModels();
            using var notes=new StreamWriter(Path.Combine(Folder,"soles.txt")){AutoFlush=true};
            notes.WriteLine($"Vesper {ReliefMap.Revision} landing {start.East},{start.North}. Signed mm, L R from front to rear.");
            foreach(string scene in new[]{"bank","grass","shallows"})
            {
                bool wet=scene=="shallows",grass=scene=="grass";
                double x=start.East,z=start.North;
                float best=float.NegativeInfinity;
                if(wet)
                {
                    if(!Seek(x,z,(_,_)=>true,1800,out var shore) && !Seek(-25620,-13885,(_,_)=>true,800,out shore))
                        throw new InvalidOperationException("No shoreline");
                    (x,z)=(shore.East,shore.North);
                }
                else if(!grass) (x,z)=TwentyDegreeBank(start);
                else for(int k=0;k<3000;k++)
                {
                    double range=60+Math.Sqrt(k)*8;
                    double e=start.East+range*Math.Cos(k*2.4),n=start.North+range*Math.Sin(k*2.4);
                    if(!LifeLand.Sample(e,n,out var g) || g.Water<1 || g.Canopy>.25f) continue;
                    float angle=Mathf.Rad2Deg*Mathf.Atan(Fall(e,n,1).magnitude);
                    float score=g.Grass-.01f*angle-g.Canopy;
                    if(score>best) (best,x,z)=(score,e,n);
                }
                var down=Fall(x,z,1).normalized;
                BinarySystem.Reset(Hour(new Strand{East=x,North=z,Out=down},.48f,.72f,.38f));
                var daylight=SolarSystem.Surface(0,x/Radius,z/Radius,2,BinarySystem.Time).Direction;
                var behind=new Vector2(daylight.x,daylight.z).normalized;
                double sx=x+46*behind.x,sz=z+46*behind.y;
                game.Local.ManualEntry(sx/Radius,sz/Radius,Mathf.Max(2,OceanWorld.Height(sx,sz))+4,Vector3.zero);
                game.StopTurn(Quaternion.identity);
                game.weather.DebugPanel.Set(game,WeatherPreset.Clear);
                game.transform.position=Place(x,z,OceanWorld.Height(x,z)+.1f);
                game.eyes.transform.position=game.transform.position+Plumb*1.6f;
                for(int i=0;i<150;i++)
                {
                    game.weather.Simulate(game,1f/30);
                    plants.Refresh(false);
                    yield return Frames(1);
                }
                double east=x,north=z;
                best=float.NegativeInfinity;
                for(int i=-60;i<=60;i++)
                for(int j=-60;j<=60;j++)
                {
                    double e=x+.33*i,n=z+.33*j;
                    if(!TryFloor(e,n,out float h) || !TryFloor(e-.54,n,out float l) || !TryFloor(e+.54,n,out float r) ||
                        !TryFloor(e,n-.54,out float b) || !TryFloor(e,n+.54,out float f)) continue;
                    float depth=Waterline(e,n)-OpenOcean.Draft-h;
                    if(!wet && depth>-.3f) continue;
                    float grade=Vector3.Angle(Vector3.up,new Vector3(l-r,1.08f,b-f));
                    float rough=Mathf.Abs(l+r-2*h)+Mathf.Abs(b+f-2*h);
                    float score=wet?-100*Mathf.Abs(depth-.17f)-.09f*grade:grass?-.015f*grade:-Mathf.Abs(grade-20);
                    score-=rough*5+.00003f*(i*i+j*j);
                    if(grass && plants.AimSedge(e,n,out var tuft,out _) && !tuft.Shrub) score+=tuft.size;
                    if(score<=best || OverlapsRock(e,n,2) || plants.Stem(e,n,2,out _,out _)) continue;
                    (best,east,north)=(score,e,n);
                }
                if(!float.IsFinite(best) || !TryFloor(east,north,out float y)) throw new InvalidOperationException("No streamed footing");
                var origin=Place(east,north,y);
                var sun=SolarSystem.Surface(0,east/Radius,north/Radius,2,BinarySystem.Time).Direction;
                var side=new Vector3(sun.x,0,sun.z).normalized;
                if(!grass && !wet)
                {
                    var fall=Fall(east,north,.54f).normalized;
                    side=new Vector3(fall.y,0,-fall.x);
                    if(Vector3.Dot(side,sun)<0) side=-side;
                    side=(side+.23f*new Vector3(fall.x,0,fall.y)).normalized;
                }
                var way=Quaternion.Euler(0,grass || wet?72:-72,0)*side;
                notes.WriteLine($"{scene} {east:F3},{north:F3} depth {Waterline(east,north)-OpenOcean.Draft-y:F3} m score {best:F3}");
                foreach(int species in new[]{FaunaKinds.Reedhart,FaunaKinds.Ferndiver,FaunaKinds.Frostback,FaunaKinds.Riftstalker,FaunaKinds.Ledgehorn})
                {
                    var p=game.Fauna.OnBank(species,east,north,way,origin);
                    if(!grass && !wet && Mathf.Abs(Vector3.Angle(p.Normal,Plumb)-20)>.5f)
                        throw new InvalidOperationException("Streamed bank is outside 20 +/- 0.5 degrees");
                    var size=models.RestBounds(species).size*p.Scale;
                    float tall=Mathf.Max(size.y,size.z*.57f);
                    var target=origin+Plumb*(size.y*.46f);
                    var eye=origin+Quaternion.Inverse(game.Rotation)*side*(tall*2.1f)+Plumb*tall*(grass?.99f:wet?.84f:.51f);
                    game.transform.position=eye-Plumb*1.5f;
                    game.eyes.transform.SetPositionAndRotation(eye,Quaternion.LookRotation(target-eye,Plumb));
                    game.eyes.fieldOfView=36;
                    string label=scene+"-"+p.Name.ToLowerInvariant();
                    for(int k=0;k<30 || UnityEditor.ShaderUtil.anythingCompiling;k++)
                    {
                        game.weather.Simulate(game,1f/240);
                        plants.Refresh(false);
                        models.Draw(p,true,2+k/30f);
                        if(k==29) notes.WriteLine($"{label} {Vector3.Angle(p.Normal,Plumb):F2} deg  {SoleGaps(models,p)}");
                        models.Flush();
                        yield return Frames(1);
                    }
                    Save(label);
                }
            }
            models.Dispose();
            game.enabled=true;
        }
    }
}
