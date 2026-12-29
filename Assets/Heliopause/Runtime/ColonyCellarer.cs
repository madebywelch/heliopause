using System.Collections.Generic;
using Unity.Collections;
using UnityEngine;
using static Heliopause.OceanWorld;
using static UnityEngine.Mathf;

namespace Heliopause
{
    internal sealed partial class LifeTown
    {
        internal readonly struct Door
        {
            // Metres below the lip, metres of sand above the lid.
            internal readonly float Depth,Plug;
            internal Door(float ground,float earlier)
            {
                bool open=ground is >=5 and <=45;
                Plug=ground<5 || (ground>45 && earlier>45)?.30f:0;
                Depth=open?.40f:.02f+Plug;
            }
        }

        internal Door At(Mouth mouth,double now)
        {
            float Sand(double time) => WorldClimate.Celsius(Home,mouth.East/RadiusOf(Home),mouth.North/RadiusOf(Home),
                mouth.Height,mouth.Height,time);
            float ground=Sand(now);
            return new Door(ground,ground>45?Sand(now-900):ground);
        }

        // Ask the same column and the same pay rule as a drill. Loose sand can
        // cover rock completely at this depth and still carry heavy beach grains.
        internal readonly struct Spoil
        {
            internal readonly Matter Ore;
            internal readonly float Grade,Depth;

            internal Spoil(double x,double z,float surface,float soil,float placer,float sand,NativeArray<Lode> bodies)
            {
                (Ore,Grade,Depth)=(Matter.Air,0,0);
                for(int i=0;i<=8;i++)
                {
                    float depth=2+i*.25f;
                    var ore=Lode.At(x,surface-depth,z,surface,surface-soil,false,placer,bodies,out float grade,sand);
                    if(ore>=Matter.Quartz && (Ore==Matter.Air || grade>Grade)) (Ore,Grade,Depth)=(ore,grade,depth);
                }
            }
        }

        Spoil? sample;
        internal Spoil Crumbs()
        {
            if(sample is {} known) return known;
            var layers=Strata.Layers(Home,East,North);
            var near=new List<Lode>();
            Strata.Near(Home,East,North,1,near);
            using var bodies=new NativeArray<Lode>(near.ToArray(),Allocator.Temp);
            var spoil=new Spoil(East,North,layers.x,layers.y,Strata.Placer(Home,East,North,layers.x),
                Strata.Sand(Home,East,North,layers.x),bodies);
            sample=spoil;
            return spoil;
        }
    }

    internal sealed partial class ColonyField
    {
        readonly List<LifeTown> cellars=new();
        readonly Matrix4x4[] lids=new Matrix4x4[10];
        Mesh rim,disc,sand,vent,ruin,grain;
        MaterialPropertyBlock pigment;
        float nextLook;
        double lookedEast,lookedNorth;
        uint lookedSeed;

        void ClearCellars()
        {
            cellars.Clear();
            nextLook=0;
            foreach(var mesh in new[]{rim,disc,sand,vent,ruin,grain}) if(mesh) Object.Destroy(mesh);
            rim=disc=sand=vent=ruin=grain=null;
        }

        void Shape()
        {
            PrepareSoil();
            soil.SetVector(SoilId,Earth(Ochre));
            // The open throat ends just above the terrain triangle.
            rim=Burrows.Lathe("Cellarer mouth",
                new[]{0,.045f,.050f,.056f,.08f,.125f,.20f,.26f},
                new[]{.005f,.007f,.044f,.052f,.054f,.042f,.016f,-.012f},
                (r,_)=>new Color(r<2?1:r==2?.52f:0,r==7?1:r==6?.32f:0,0,1),28,.045f);
            disc=Burrows.Lathe("Grit lid",new[]{0,.027f,.033f,.035f},new[]{0,.002f,.006f,0},
                (r,_)=>new Color(r==3?.65f:.18f,0,0,1),24,.02f);
            sand=Burrows.Lathe("Sand seal",new[]{0,.045f,.075f,.125f,.15f},
                new[]{.036f,.049f,.059f,.047f,.024f},(r,_)=>new Color(r==0?.32f:0,0,0,1),28,.018f);
            vent=Burrows.Lathe("Cellarer chimney",
                new[]{0,.038f,.04f,.065f,.11f,.21f,.39f,.55f,.68f},
                new[]{.30f,.31f,.39f,.40f,.38f,.31f,.16f,.055f,-.025f},
                (r,_)=>new Color(r<2?1:r==2?.55f:0,r==8?1:r==7?.24f:0,0,1),36,.016f);
            ruin=Burrows.Lathe("Fallen shaft",new[]{0,.075f,.14f,.21f,.27f},
                new[]{.003f,.009f,.026f,.014f,-.01f},
                (r,_)=>new Color(r==0?.7f:r==1?.46f:0,r==4?1:r==3?.4f:0,0,1),21,.16f);
            grain=Burrows.Lathe("Ore crumb",new[]{0,.008f,.015f,.012f,0},
                new[]{.016f,.013f,.003f,-.009f,-.015f},(_,_)=>Color.black,6,.17f);
        }

        static Matrix4x4 Surface(double x,double z,float y,Vector3 up,Expedition game)
        {
            var p=new Vector3((float)(x-game.Latitude*Radius),y-game.Local.Position.y,
                (float)ImpactField.Wrap(z-game.SurfaceAngle*Radius));
            var inverse=Quaternion.Inverse(game.Rotation);
            return Matrix4x4.TRS(inverse*p,inverse*Quaternion.FromToRotation(Vector3.up,up),Vector3.one);
        }

        static double RangeSquared(double x,double z)
        {
            z=ImpactField.Wrap(z);
            return x*x+z*z;
        }

        internal void Cellars(float dt)
        {
            var eye=game.eyes.transform.position;
            var offset=game.Rotation*eye;
            double x=game.Latitude*Radius+offset.x,z=game.SurfaceAngle*Radius+offset.z;
            if((nextLook-=dt)<=0 || lookedSeed!=Seed(World) || RangeSquared(x-lookedEast,z-lookedNorth)>16*16)
            {
                (lookedEast,lookedNorth,lookedSeed)=(x,z,Seed(World));
                nextLook=LifeTown.Around(x,z,100,cellars)?.8f:0;
            }
            if(cellars.Count==0) return;
            if(!rim) Shape();
            GeometryUtility.CalculateFrustumPlanes(game.eyes,frustum);
            foreach(var town in cellars)
            {
                int mouths=0,caps=0,filled=0;
                foreach(var m in town.Mouths)
                {
                    if(RangeSquared(m.East-x,m.North-z)>40*40 ||
                        !Dry(m.East,m.North,out float y,out var up)) continue;
                    var frame=Surface(m.East,m.North,y,up,game);
                    if(!GeometryUtility.TestPlanesAABB(frustum,new Bounds(frame.GetPosition(),Vector3.one*.6f))) continue;
                    shown[mouths++]=frame;
                    if(!town.Alive) continue;
                    var door=town.At(m,BinarySystem.Time);
                    if(door.Plug>0) stopped[filled++]=frame*Matrix4x4.Translate(Vector3.up*(door.Plug-.30f));
                    else if(door.Depth<.052f) lids[caps++]=frame*Matrix4x4.Translate(Vector3.up*(.052f-door.Depth));
                }
                if(mouths>0)
                {
                    Graphics.RenderMeshInstanced(render,town.Alive?rim:ruin,0,shown,mouths);
                    if(caps>0) Graphics.RenderMeshInstanced(render,disc,0,lids,caps);
                    if(filled>0) Graphics.RenderMeshInstanced(render,sand,0,stopped,filled);
                }
                if(!Heart(town,out var heart) || !GeometryUtility.TestPlanesAABB(frustum,new Bounds(heart.GetPosition(),Vector3.one*1.6f))) continue;
                shown[0]=town.Alive?heart:heart*Matrix4x4.Scale(Vector3.one*2.5f);
                Graphics.RenderMeshInstanced(render,town.Alive?vent:ruin,0,shown,1);
                if(!town.Alive || (heart.GetPosition()-eye).sqrMagnitude>20*20) continue;
                var spoil=town.Crumbs();
                if(spoil.Ore<Matter.Quartz) continue;
                for(int i=0;i<shown.Length;i++)
                {
                    float r=.10f+.43f*Roll(town.Seed,901,(uint)i);
                    var p=Bearing(Tau*Roll(town.Seed,902,(uint)i))*r;
                    shown[i]=heart*Matrix4x4.TRS(new Vector3(p.x,Flank(r),p.y),Quaternion.identity,
                        Vector3.one*(.8f+.9f*Roll(town.Seed,903,(uint)i)));
                }
                var chips=render;
                chips.matProps=pigment??=new MaterialPropertyBlock();
                chips.matProps.SetVector(SoilId,OreEye.Tint(spoil.Ore).linear);
                Graphics.RenderMeshInstanced(chips,grain,0,shown,shown.Length);
            }
        }

        bool Heart(LifeTown town,out Matrix4x4 heart)
        {
            heart=default;
            if(!Dry(town.East,town.North,out float y,out var up)) return false;
            heart=Surface(town.East,town.North,y,up,game);
            return true;
        }

        static float Flank(float r) => r<.21f? .38f-.7f*(r-.11f):
            r<.39f? .31f-(r-.21f)*(.15f/.18f):.16f-(r-.39f)*(.105f/.16f);

        internal bool Chimney(Ray ray,float limit,out float distance,out Matter ore,out float grade)
        {
            distance=Min(limit,12);
            ore=Matter.Air;
            grade=0;
            if(World!=Ochre || lookedSeed!=Seed(World)) return false;
            foreach(var town in cellars)
            {
                if(!town.Alive || !Heart(town,out var heart)) continue;
                var local=heart.inverse;
                var aim=new Ray(local.MultiplyPoint3x4(ray.origin),local.MultiplyVector(ray.direction));
                if(!new Bounds(Vector3.up*.2f,new Vector3(1.16f,.44f,1.16f)).IntersectRay(aim,out float start)) continue;
                for(float d=start;d<distance && d<start+1.8f;d+=.01f)
                {
                    var p=aim.GetPoint(d);
                    float r=Sqrt(p.x*p.x+p.z*p.z);
                    if(r>.55f || p.y<0 || p.y>Min(.4f,Flank(r))+.016f) continue;
                    var spoil=town.Crumbs();
                    (distance,ore,grade)=(d,spoil.Ore,spoil.Grade);
                    break;
                }
            }
            return ore>=Matter.Quartz;
        }
    }
}
