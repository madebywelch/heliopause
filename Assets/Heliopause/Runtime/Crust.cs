using System;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.Rendering;
using Object=UnityEngine.Object;

namespace Heliopause
{
    // The hard top layer of the ground round a hull that is being torn out. It lifts
    // and tilts in slabs while she strains, and flies apart when the soil lets go of
    // her. Every slab then falls by the gravity of its world, some slide down her back
    // first, and all of them stay where they come to rest. Only a picture: nothing here
    // is sent, saved or walked on.
    sealed class Crust : IDisposable
    {
        const int Most=120, Shapes=5;
        enum Way : byte { Set, Aboard, Loose, Lies }
        struct Slab
        {
            // Metres from the origin below, or in the axes of the ship while it rides on her.
            internal Vector3 p, v, spin, size, out_;
            internal Quaternion q;
            internal float seed, near, thrown, age;
            internal int shape;
            internal Way way;
        }

        readonly Slab[] slabs=new Slab[Most];
        readonly Matrix4x4[][] places=new Matrix4x4[Shapes][];
        readonly int[] counts=new int[Shapes];
        readonly Mesh[] shapes=new Mesh[Shapes];
        int count, world=-1;
        double east, north;
        float height;
        internal int Count => count;

        internal Crust()
        {
            for(int i=0;i<Shapes;i++)
            {
                places[i]=new Matrix4x4[Most];
                shapes[i]=Plate(i);
            }
        }

        // A plate one metre across: a crooked outline, a top that is nearly flat, sides
        // that lean under and a torn underside.
        static Mesh Plate(int id)
        {
            float U(int k) => Rubble.Chance(1,7300+id,k);
            int n=6+id%3;
            var top=new Vector3[n];
            var low=new Vector3[n];
            for(int i=0;i<n;i++)
            {
                float turn=2*Mathf.PI*(i+.55f*(U(i)-.5f))/n, r=.5f*(.72f+.42f*U(20+i)), under=.62f+.34f*U(40+i);
                var at=new Vector3(Mathf.Cos(turn)*r,0,Mathf.Sin(turn)*r);
                top[i]=at+Vector3.up*(.5f+.10f*(U(60+i)-.5f));
                low[i]=at*under+Vector3.down*(.18f+.42f*U(80+i));
            }
            var middle=new Vector3(.08f*(U(100)-.5f),.55f,.08f*(U(101)-.5f));
            var bottom=new Vector3(.2f*(U(102)-.5f),-.52f,.2f*(U(103)-.5f));
            var points=new List<Vector3>();
            var normals=new List<Vector3>();
            var indices=new List<int>();
            void Face(Vector3 a,Vector3 b,Vector3 c)
            {
                var normal=Vector3.Cross(b-a,c-a).normalized;
                if(Vector3.Dot(normal,a+b+c)<0) { (b,c)=(c,b); normal=-normal; }
                foreach(var p in new[]{a,b,c}) { indices.Add(points.Count); points.Add(p); normals.Add(normal); }
            }
            for(int i=0;i<n;i++)
            {
                int j=(i+1)%n;
                Face(middle,top[i],top[j]);
                Face(top[i],low[i],top[j]);
                Face(top[j],low[i],low[j]);
                Face(bottom,low[j],low[i]);
            }
            var mesh=new Mesh { name="Slab of crust" };
            mesh.SetVertices(points);
            mesh.SetNormals(normals);
            mesh.SetTriangles(indices,0);
            return mesh;
        }

        Vector3 Ship(Expedition game) => new((float)(game.Latitude*OceanWorld.Radius-east),game.Local.Position.y-height,
            (float)ImpactField.Wrap(game.SurfaceAngle*OceanWorld.Radius-north));
        bool Ground(Vector3 p,out float top)
        {
            bool found=OceanWorld.TryFloor(east+p.x,north+p.z,out top);
            top-=height;
            return found;
        }

        // Loose sand and snow, which close over a crack at once. Dust without air cakes.
        internal static bool Runs(int world,double east,double north) =>
            OceanWorld.HasAir(world) && (world==3 || GroundMatter.Sandy(world,east,north));

        // Break the ground round this outline into slabs that still lie in their places.
        internal void Lay(Expedition game,in GroundStroke hole,float hard)
        {
            // What lies here from an earlier pull stays. Room is made at its expense.
            if(world!=OceanWorld.World || count>0 && (Ship(game).sqrMagnitude>90*90 ||
                Math.Abs(hole.east-east)>60 || Math.Abs(ImpactField.Wrap(hole.north-north))>60)) count=0;
            if(count==0)
            {
                world=OceanWorld.World;
                (east,north,height)=(hole.east,hole.north,game.Local.Position.y);
            }
            for(int i=count-1;i>=0;i--) if(slabs[i].way==Way.Set || count>Most/2) slabs[i]=slabs[--count];
            var centre=new Vector3((float)(hole.east-east),0,(float)ImpactField.Wrap(hole.north-north));
            var axis=new Vector3(hole.axis.x,0,hole.axis.y);
            var across=new Vector3(-axis.z,0,axis.x);
            // Sand and snow have no crust to speak of. They come up in small lumps.
            float broad=(Runs(world,hole.east,hole.north) ? .6f : 1)*Mathf.Lerp(.8f,1.45f,hard);
            int id=(int)(hole.seed*1e6f), made=0;
            float edge=hole.Girth;
            for(int ring=0;ring<3;ring++)
            {
                float away=edge+broad*(.15f+.95f*ring), round=2*Mathf.PI*away, girth=round+2*hole.length;
                int pieces=Mathf.Clamp((int)(girth/(1.12f*broad)),8,40);
                for(int i=0;i<pieces && count<Most;i++)
                {
                    float U(int k) => Rubble.Chance(world,id+97*ring+i,1200+k);
                    if(U(0)<.12f+.22f*ring) continue;
                    // Along the outline: round the deep end, back, round the other and forth.
                    float s=girth*(i+.35f*(U(1)-.5f))/pieces;
                    Vector3 at, way;
                    if(s<.5f*round) { float a=s/away-.5f*Mathf.PI; way=axis*Mathf.Cos(a)+across*Mathf.Sin(a); at=way*away; }
                    else if((s-=.5f*round)<hole.length) { way=across; at=way*away-axis*s; }
                    else if((s-=hole.length)<.5f*round) { float a=s/away+.5f*Mathf.PI; way=axis*Mathf.Cos(a)+across*Mathf.Sin(a); at=way*away-axis*hole.length; }
                    else { s-=.5f*round; way=-across; at=way*away-axis*(hole.length-s); }
                    at+=centre+way*(.4f*broad*(U(2)-.5f));
                    if(!Ground(at,out float top)) continue;
                    float wide=broad*(.75f+.75f*U(3)*U(3))*(1-.12f*ring);
                    slabs[count++]=new Slab
                    {
                        p=new Vector3(at.x,top,at.z), out_=way, seed=U(4), near=ring/3f+.25f*U(5), shape=(int)(U(6)*Shapes)%Shapes,
                        size=new Vector3(wide*(.85f+.5f*U(7)),wide*(.20f+.16f*U(8)),wide*(.85f+.4f*U(9))), q=Quaternion.Euler(0,360*U(10),0)
                    };
                    made++;
                }
            }
        }

        // How far a slab has come up: metres and degrees away from the hull.
        static void Raise(in Slab slab,float give,float leap,out float up,out float tilt)
        {
            float ease=Mathf.SmoothStep(0,1,(give*1.25f-.55f*slab.near)/.75f), work=ease*(1-.8f*slab.near);
            // Its outer edge stays in the ground.
            up=work*Mathf.Min(.12f+.55f*slab.seed*slab.seed+.7f*leap,.72f*slab.size.y+.08f);
            tilt=work*(6+22*slab.seed+20*leap);
        }

        // The soil gives. The slabs go up and outwards, as high as this gravity lets them.
        internal void Fling(float hard)
        {
            float g=Orbit.GravityAt(0);
            for(int i=0;i<count;i++)
            {
                ref var slab=ref slabs[i];
                if(slab.way!=Way.Set) continue;
                slab.way=Way.Loose;
                slab.age=0;
                // Those at the skin are flung. Those further out only tip over.
                float force=hard*(1-.85f*slab.near)*(.35f+.65f*slab.seed);
                float high=force*2.1f*Mathf.Pow(9.8f/Mathf.Max(.2f,g),.35f);
                slab.v=Vector3.up*Mathf.Sqrt(2*g*Mathf.Max(.02f,high))+slab.out_*(.25f+1.5f*force*Mathf.Sqrt(g/4+.35f));
                var over=Vector3.Cross(Vector3.up,slab.out_);
                slab.spin=over*((.4f+2.6f*force)*Mathf.Sqrt(.3f+g/9))+.7f*force*new Vector3(slab.seed-.5f,Mathf.Repeat(slab.seed*7,1)-.5f,Mathf.Repeat(slab.seed*13,1)-.5f);
            }
        }

        internal void Burst(Expedition game,float hard)
        {
            // Flight can pull free before the first visual update lays crust here.
            if(world!=OceanWorld.World) return;
            Fling(hard);
            // Some of it lies on her where the ground had closed over her back.
            var form=HullForm.Current;
            int riders=Mathf.RoundToInt(16*hard);
            for(int tries=0;tries<260 && riders>0 && count<Most;tries++)
            {
                int slot=(int)(Rubble.Chance(world,tries+game.Local.Crashes*311,1300)*form.top.Length);
                if(slot>=form.top.Length || float.IsNaN(form.top[slot])) continue;
                var at=new Vector3((slot%HullForm.Wide-HullForm.Wide/2+.5f)*HullForm.Cell,form.top[slot],(slot/HullForm.Wide-HullForm.Long/2+.5f)*HullForm.Cell);
                float over=game.Local.SoilOver(game.Rotation,at);
                if(over is <-.4f or >2.5f) continue;
                float u=Rubble.Chance(world,tries,1301), wide=.45f+.8f*u*u;
                slabs[count++]=new Slab { way=Way.Aboard, p=at+Vector3.up*(.16f*wide), q=Quaternion.Euler(0,360*u,0), seed=u, shape=tries%Shapes,
                    size=new Vector3(wide,wide*(.28f+.14f*u),wide*.9f) };
                riders--;
            }
        }

        internal void Tick(Expedition game,float give,float leap,float dt)
        {
            if(count==0) return;
            if(world!=OceanWorld.World || game.InOrbit || Ship(game).sqrMagnitude>1200*1200) { count=0; return; }
            float g=Orbit.GravityAt(0), air=Squall.DensityAt(0);
            var ship=Ship(game);
            var pose=game.Rotation;
            var inverse=Quaternion.Inverse(pose);
            var form=HullForm.Current;
            var speed=game.Local.Velocity;
            for(int i=count-1;i>=0;i--)
            {
                ref var slab=ref slabs[i];
                slab.age+=dt;
                if(slab.way==Way.Lies)
                {
                    // The hole goes on slumping, and what lies on its rim goes with it.
                    if((Time.frameCount+i)%4==0 && Ground(slab.p,out float below)) slab.p.y=Mathf.MoveTowards(slab.p.y,below+slab.thrown,4*dt*2);
                    if(slab.age>240) slab.thrown-=dt*.05f;
                    if(slab.age>260) slabs[i]=slabs[--count];
                    continue;
                }
                if(slab.way==Way.Set) continue;
                if(slab.way==Way.Aboard)
                {
                    // Down her back, over whatever edge comes first.
                    var pull=inverse*(Vector3.down*g);
                    int x=Mathf.FloorToInt(slab.p.x/HullForm.Cell)+HullForm.Wide/2, z=Mathf.FloorToInt(slab.p.z/HullForm.Cell)+HullForm.Long/2;
                    float deck=x>=0 && z>=0 && x<HullForm.Wide && z<HullForm.Long ? form.top[z*HullForm.Wide+x] : float.NaN;
                    if(float.IsNaN(deck) || deck<slab.p.y-.9f || pull.y>-.15f*g || speed.sqrMagnitude>20*20)
                    {
                        slab.way=Way.Loose;
                        slab.age=0;
                        slab.v=speed+pose*slab.v;
                        slab.spin=pose*new Vector3(1.4f*(slab.seed-.3f),.4f,1.1f*(.6f-slab.seed));
                        slab.p=ship+pose*slab.p;
                        slab.q=pose*slab.q;
                        continue;
                    }
                    var along=new Vector3(pull.x,0,pull.z);
                    float hold=.18f*-pull.y;
                    // On a deck that has come level the engines shake it off over the sides.
                    if(slab.age>3 && !game.Local.Embedded && game.Powered) along.x+=Mathf.Sign(slab.p.x)*(1.4f*hold+.4f);
                    slab.v+=along*dt;
                    slab.v=Vector3.MoveTowards(slab.v,Vector3.zero,hold*dt);
                    slab.v.y=0;
                    slab.p+=slab.v*dt;
                    slab.p.y=Mathf.MoveTowards(slab.p.y,deck+.35f*slab.size.y,dt*2.5f);
                    slab.q=Quaternion.AngleAxis(24*(slab.seed-.5f)*slab.v.magnitude*dt,Vector3.up)*slab.q;
                    continue;
                }
                slab.v+=Vector3.down*(g*dt)-slab.v*(.05f*air*dt);
                slab.p+=slab.v*dt;
                float rate=slab.spin.magnitude;
                if(rate>1e-4f) slab.q=Quaternion.AngleAxis(rate*Mathf.Rad2Deg*dt,slab.spin/rate)*slab.q;
                slab.q.Normalize();
                // Never through her: whatever meets the skin goes round it.
                var near=inverse*(slab.p-ship);
                int cx=Mathf.FloorToInt(near.x/HullForm.Cell)+HullForm.Wide/2, cz=Mathf.FloorToInt(near.z/HullForm.Cell)+HullForm.Long/2;
                if(cx>=0 && cz>=0 && cx<HullForm.Wide && cz<HullForm.Long && form.top[cz*HullForm.Wide+cx] is float roof && near.y<roof && near.y>roof-3.2f)
                {
                    var aside=pose*(near.y>roof-.6f ? Vector3.up : near.x<0 ? Vector3.left : Vector3.right);
                    slab.p+=aside*(3.5f*dt);
                    float into=Vector3.Dot(slab.v-speed,aside);
                    if(into<.6f) slab.v+=aside*(.6f-into);
                }
                if(!Ground(slab.p,out float floor)) continue;
                // Half its thickness when it lies flat, half its width on edge.
                var up=slab.q*Vector3.up;
                float lying=Mathf.Abs(up.y), reach=.5f*Mathf.Lerp(.7f*slab.size.x,slab.size.y,lying);
                if(slab.p.y>floor+reach) continue;
                slab.p.y=floor+reach;
                if(slab.v.y<0) slab.v.y*=-.12f;
                Ground(slab.p+new Vector3(.8f,0,0),out float right);
                Ground(slab.p+new Vector3(0,0,.8f),out float ahead);
                var grade=new Vector3(floor-right,0,floor-ahead)/.8f;
                // Loose on a bank it slides down. On the flat it stops.
                var flat=new Vector3(slab.v.x,0,slab.v.z)*Mathf.Exp(-dt*3.2f);
                if(grade.magnitude>.62f) flat+=grade*(.8f*g*dt);
                (slab.v.x,slab.v.z)=(flat.x,flat.z);
                // It tips over onto the side that is nearly down already.
                var rest=new Vector3(grade.x,1,grade.z).normalized;
                var side=up.y<0 ? -up : up;
                var lean=(rest+.35f*new Vector3(slab.seed-.5f,0,Mathf.Repeat(slab.seed*5,1)-.5f)).normalized;
                float fall=Mathf.Min(1,dt*Mathf.Sqrt(.25f+g)*1.5f);
                slab.q=Quaternion.Slerp(Quaternion.identity,Quaternion.FromToRotation(side,lean),fall)*slab.q;
                slab.spin*=Mathf.Exp(-dt*7);
                if(slab.v.sqrMagnitude<.01f && Vector3.Angle(side,lean)<5)
                {
                    slab.way=Way.Lies;
                    slab.age=0;
                    // A little of it is in the soft ground.
                    slab.thrown=reach-.22f*slab.size.y;
                }
            }
            this.give=give;
            this.leap=leap;
        }
        float give, leap;

        internal void Draw(Expedition game,Material soil)
        {
            if(count==0 || !SystemInfo.supportsInstancing) return;
            var inverse=Quaternion.Inverse(game.Rotation);
            var ship=Ship(game);
            Array.Clear(counts,0,Shapes);
            for(int i=0;i<count;i++)
            {
                ref var slab=ref slabs[i];
                Matrix4x4 at;
                if(slab.way==Way.Aboard) at=Matrix4x4.TRS(slab.p,slab.q.normalized,slab.size);
                else
                {
                    var (p,q)=(slab.p,slab.q);
                    if(slab.way==Way.Set)
                    {
                        Raise(slab,give,leap,out float up,out float tilt);
                        q=Quaternion.AngleAxis(tilt,Vector3.Cross(Vector3.up,slab.out_))*q;
                        // Flush with the ground before anything has moved.
                        p.y+=up-.62f*slab.size.y+.16f*slab.size.y*Mathf.Min(1,up*8);
                    }
                    at=Matrix4x4.TRS(inverse*(p-ship),(inverse*q).normalized,slab.size);
                }
                places[slab.shape][counts[slab.shape]++]=at;
            }
            var draw=new RenderParams(soil) { shadowCastingMode=ShadowCastingMode.On, receiveShadows=true, layer=Sightlines.Landscape,
                worldBounds=new Bounds(inverse*-ship,Vector3.one*160) };
            for(int k=0;k<Shapes;k++) if(counts[k]>0) Graphics.RenderMeshInstanced(draw,shapes[k],0,places[k],counts[k]);
        }

        internal void Clear() => count=0;

        public void Dispose()
        {
            foreach(var mesh in shapes) Object.Destroy(mesh);
        }
    }
}
