using System;
using System.Collections.Generic;
using Unity.Mathematics;
using static Heliopause.OceanWorld;

namespace Heliopause
{
    internal static class PulseVeins
    {
        // Run with a private list after IslandStream and ReliefMap have
        // loaded their terrain. Finish the worker before releasing it.
        internal static void Search(int world,double east,double north,float radius,List<Lode> results)
        {
            results.Clear();
            if((uint)world>=PlanetCount || !double.IsFinite(north) || !float.IsFinite(radius) || radius<=0) return;
            double turn=2*Math.PI*RadiusOf(world);
            north=Math.IEEERemainder(north,turn);
            if(!Place.Valid(world,east,north)) return;
            radius=Math.Min(radius,4500);
            Strata.Near(world,east,north,radius,results);
            // Near orders the centres and wraps them towards us. It includes
            // distant centres whose outermost edge might touch the circle.
            int count=0;
            for(int i=0;i<results.Count && count<96;i++)
            {
                var body=results[i];
                double dx=body.x-east, dz=body.z-north;
                if(dx*dx+dz*dz>(double)radius*radius) break;
                if(body.show>0 && body.rich>0 && Math.Abs(body.x)<=turn*.25 && Shallow(world,body,out _))
                    results[count++]=body;
            }
            results.RemoveRange(count,results.Count-count);
        }

        internal static bool Outcrop(int world,in Lode body,out double east,out double north)
        {
            east=body.x;
            north=body.z;
            if((uint)world>=PlanetCount || !(body.show>0 && body.rich>0) ||
                !Place.Valid(world,east,Math.IEEERemainder(north,2*Math.PI*RadiusOf(world))) ||
                body.ore is <Matter.Quartz or >Matter.Diamond || !Shallow(world,body,out var p)) return false;

            // A thin vein can end in the soil here. Try its immediate neighbours.
            for(int i=0;i<5;i++)
            {
                east=body.x+p.x+(i==1?2:i==2?-2:0);
                north=body.z+p.z+(i==3?2:i==4?-2:0);
                if(Exposed(world,body,east,north)) return true;
            }
            return false;
        }

        static bool Exposed(int world,in Lode body,double east,double north)
        {
            // Mining samples the triangle underfoot, including the depth of
            // soil over the rock. The continuous height alone can miss a vein.
            float2 Node(double x,double z)
            {
                float H(int i,int j) => IntactHeight(world,x+i*Spacing,z+j*Spacing,0);
                float h=H(0,0);
                var normal=new UnityEngine.Vector3(H(-1,0)-H(1,0),2*Spacing,H(0,-1)-H(0,1)).normalized;
                return new float2(h,Strata.Soil(world,x,z,h,normal));
            }
            double x=Math.Floor(east/Spacing)*Spacing, z=Math.Floor(north/Spacing)*Spacing;
            float u=(float)((east-x)/Spacing), v=(float)((north-z)/Spacing);
            var b=Node(x+Spacing,z);
            var c=Node(x,z+Spacing);
            float2 ground;
            if(u+v<=1)
            {
                var a=Node(x,z);
                ground=a+u*(b-a)+v*(c-a);
            }
            else
            {
                var d=Node(x+Spacing,z+Spacing);
                ground=d+(u-1)*(d-c)+(v-1)*(d-b);
            }
            var p=new float3((float)(east-body.x),0,(float)(north-body.z));
            for(float depth=.5f;depth<=6;depth+=.25f)
            {
                if(body.form!=Form.Blanket && depth<ground.y) continue;
                p.y=ground.x-depth-body.y;
                if(body.Holds(p,depth)) return true;
            }
            return false;
        }

        // A bleached roof can show over a deeply buried stock. Conversely a
        // steep sheet may break the surface far above its buried centre.
        static bool Shallow(int world,in Lode body,out float3 p)
        {
            p=default;
            if(body.form==Form.Blanket) return true;
            if(body.form!=Form.Sheet)
            {
                p=body.Crown();
                float land=IntactHeight(world,body.x+p.x,body.z+p.z,0)-body.y;
                p.y=Math.Min(p.y-.05f,land-.5f);
                return land-p.y<=6 && body.Holds(p,land-p.y);
            }

            // Aim three metres under the turf, allowing another three for
            // bends and slopes. Keep only a point actually inside the vein.
            body.Axes(out _,out var dip);
            for(int i=0;i<6;i++)
            {
                p-=body.normal*body.Across(p,out _);
                float depth=IntactHeight(world,body.x+p.x,body.z+p.z,0)-body.y-p.y;
                if(depth is >=.5f and <=6 && body.Holds(p,depth)) return true;
                if(dip.y==0) break;
                p+=dip*((depth-3)/dip.y);
            }
            return false;
        }

        // Main thread only. A partial dig never erases a whole vein. A
        // small pod can fit entirely inside one completed round cut.
        internal static bool Depleted(int world,in Lode body)
        {
            if((uint)world>=PlanetCount || body.form!=Form.Pod || GroundLedger.For(world) is not {} ground) return false;
            // Rim is at least .74. Leave a metre for the rough wall of a cut.
            float bound=Math.Max(body.half,Math.Max(body.reach,body.down)/.74f)+1;
            if(bound>=GroundChange.MaxRadius) return false;
            double halfTurn=Math.PI*RadiusOf(world);
            double north=Math.IEEERemainder(body.z,2*halfTurn);
            if(Math.Abs(north)+bound>halfTurn) return false;
            static int Cell(double x) => (int)Math.Floor(x/GroundLedger.Chunk);
            if(!ground.index.Contains((Cell(body.x),Cell(north)))) return false;
            // Only a previously dug chunk needs a look at committed strokes.
            // Refilling a hole adds spoil and never restores the ore.
            foreach(var cut in ground.log)
            {
                if(cut.Kind!=GroundKind.Dig || cut.Level || cut.Form!=GroundForm.Round || cut.Radius<=bound) continue;
                var p=new float3((float)(body.x-cut.X),body.y-cut.Y,(float)(north-cut.Z));
                var run=cut.Run;
                float d=math.lengthsq(run);
                if(d>1e-6f) p-=run*math.saturate(math.dot(p,run)/d);
                if(math.length(p)+bound<cut.Radius) return true;
            }
            return false;
        }
    }
}
