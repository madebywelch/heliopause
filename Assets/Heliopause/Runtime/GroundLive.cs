using System.Collections.Generic;
using Unity.Mathematics;

namespace Heliopause
{
    // The strokes that a hand is still working on. They shape the ground like
    // any other and stand at the end of the order, but nobody has written them
    // down yet, so they can grow and change several times a second. Letting go
    // makes one record of each. The ground that it gives is the same to the bit,
    // except in dry sand, where the bank starts to run once the record stands.
    public static partial class GroundLedger
    {
        // The strokes from here on replace the ones before.
        internal static void Show(int planet,List<GroundChange> strokes)
        {
            if(strokes==null || strokes.Count==0 && For(planet)==null) return;
            var world=Make(planet);
            int same=0;
            while(same<strokes.Count && same<world.live.Count && strokes[same].Same(world.live[same])) same++;
            Lift(world,same,true);
            for(int i=same;i<strokes.Count;i++) if(strokes[i].On(planet)) Enter(planet,world,Retain(planet,strokes[i]),true,true);
        }

        internal static int Shown(int planet) => For(planet)?.live.Count??0;

        internal static bool Shows(int planet,in GroundChange change)
        {
            if(For(planet) is World world) foreach(var one in world.live) if(one.Same(change)) return true;
            return false;
        }

        internal static bool BrokenRoot(int planet,double x,double z,float seat,float reach)
        {
            if(!TryField(planet,x,z,out var field)) return false;
            foreach(var op in field.ops)
            {
                if(op.filter<Matter.Quartz || math.abs(seat-op.y)>2.5f) continue;
                double dx=x-op.x, dz=z-op.z;
                if(dx*dx+dz*dz<(reach+op.radius)*(reach+op.radius)) return true;
            }
            return false;
        }

        internal static GroundField FaceField(int planet,double x,double z) =>
            At(planet,Make(planet),Cell(x,Chunk),Cell(z,Chunk)).field;

        // Loose fill can sit below the original rock surface.
        internal static GroundTool.Layer LayerAt(int planet,double east,double height,double north,GroundTool.Profile profile)
        {
            var field=At(planet,Make(planet),Cell(east,Chunk),Cell(north,Chunk)).field;
            var c=field.At(east,north);
            if(field.Evaluate(east,(float)height,north,c).spoil) return GroundTool.Layer.Soil;
            if(profile==GroundTool.Profile.Today)
                return height<c.head?GroundTool.Layer.Broken:GroundTool.Layer.Soil;
            return GroundTool.LayerBelow(profile,(float)(c.height-c.moved-height),c.height-c.head,c.steep);
        }

        // What a hose takes there, as shares of loam, sand, clay and rock. The same
        // rule paints the cut wall in Strata.hlsl: clay lies in the lower part of the
        // soil. It takes water to make it, so ice and airless worlds have none.
        // Ground that somebody poured is a mixture, also where it fills a hole in rock.
        // It is only for the eye and the ear. LayerAt above decides how fast one digs.
        internal static float4 Stuff(int planet,double east,double height,double north)
        {
            var field=At(planet,Make(planet),Cell(east,Chunk),Cell(north,Chunk)).field;
            var c=field.At(east,north);
            if(field.Evaluate(east,(float)height,north,c).spoil) return new(1,0,0,0);
            if(height<c.head) return new(0,0,0,1);
            // In a sand sea all that is soft is sand, also where it lies too thin to run.
            if(OceanWorld.SandAt(planet,east,north).share>.5f) return new(0,1,0,0);
            bool wet=OceanWorld.HasAir(planet) && planet!=3;
            float clay=wet?math.smoothstep(.40f,.80f,(float)(c.height-height)/math.max(.2f,c.height-c.head)):0;
            return new(1-clay,0,clay,0);
        }

        // Take them all away for a moment. Null where there are none.
        internal static List<GroundChange> Lift(int planet)
        {
            if(For(planet) is not World world || world.live.Count==0) return null;
            var held=new List<GroundChange>(world.live);
            Lift(world,0,true);
            return held;
        }

        static void Lift(World world,int from,bool rest)
        {
            for(int n=rest?world.live.Count-1:from;n>=from;n--)
            {
                // One out of the middle takes those behind it along.
                var behind=n<world.live.Count-1?world.live.GetRange(n+1,world.live.Count-n-1):null;
                if(behind!=null) Lift(world,n+1,true);
                int id=world.log.Count+n;
                var op=world.ops[id];
                foreach(var key in Blocks(op))
                    if(world.blocks.TryGetValue(key,out var block) && block.fresh.Count>0 && block.fresh[^1]==id) block.fresh.RemoveAt(block.fresh.Count-1);
                world.ops.RemoveAt(id);
                world.born.RemoveAt(id);
                world.live.RemoveAt(n);
                world.changes++;
                Touch(world,op,true);
                if(behind!=null) foreach(var other in behind) Enter(OceanWorld.World,world,other,true,true);
            }
        }

        // The first of them has become a record. The ground stays as it is.
        static void Keep(World world,in GroundChange change)
        {
            int id=world.log.Count;
            var op=world.ops[id];
            op.live=false;
            world.ops[id]=op;
            world.live.RemoveAt(0);
            world.log.Add(change);
            world.changes++;
            if(op.kind==GroundKind.Fill) Remember(world,id,op);
            Touch(world,op,false);
            world.news.Add((op.x,op.z,math.max(math.cmax(math.abs(op.low.xz)),math.cmax(math.abs(op.high.xz))),false,false));
        }

        internal static void Drop(int planet,in GroundChange change)
        {
            if(For(planet) is not World world) return;
            for(int i=0;i<world.live.Count;i++)
                if(world.live[i].Same(change)) { Lift(world,i,false); return; }
        }

        static void Touch(World world,in GroundOp op,bool shape)
        {
            for(int i=Cell(op.x+op.low.x-Sight,Chunk);i<=Cell(op.x+op.high.x+Sight,Chunk);i++)
            for(int j=Cell(op.z+op.low.z-Sight,Chunk);j<=Cell(op.z+op.high.z+Sight,Chunk);j++) Refresh(world,i,j);
            if(!shape) return;
            const float rim=.5f;
            for(int i=Cell(op.x+op.low.x-rim,Chunk);i<=Cell(op.x+op.high.x+rim,Chunk);i++)
            for(int k=Cell(op.z+op.low.z-rim,Chunk);k<=Cell(op.z+op.high.z+rim,Chunk);k++)
            for(int j=Cell(op.y+op.low.y-rim,Chunk);j<=Cell(op.y+op.high.y+rim,Chunk);j++)
            {
                var key=new int3(i,j,k);
                if(world.chunks.Contains(key)) world.dirty.Add(key);
                if(world.survey.ContainsKey((i,k))) world.stale[(i,k)]=world.changes;
            }
        }
    }
}
