using System;
using System.Collections.Generic;
using Unity.Mathematics;
using UnityEngine;
using static Heliopause.OceanWorld;

namespace Heliopause
{
    sealed partial class IslandStream
    {
        // The hard tips of the bodies in Strata, where this tile cuts them. They
        // join the tile's rocks, so boots, hulls and plants meet the same stone
        // that the eye sees. Each station along a body belongs to one tile.
        sealed partial class Reefs
        {
            // Corners of the plain blocks in one tile, those that had to go included.
            const int Budget=12500;
            readonly Groundwork owner;
            // All bodies that reach this tile, and those with something to show.
            readonly List<Lode> bodies=new(), lodes=new();
            // Where the rib of the current vein stands, with its width and height.
            readonly List<(float x,float z,float thick,float proud,float grade)> feet=new();
            Lode lode;
            Habit habit;
            Matter mineral;
            bool dunes;
            float ox, oz;
            uint state;
            int spent;
            bool taken;

            internal Reefs(Groundwork tile) => owner=tile;

            float Draw() => Strata.Draw(ref state);
            float Range(float a,float b) => Mathf.Lerp(a,b,Draw());
            void Seed(int i,int j)
            {
                state=Strata.Hash(Strata.Hash((uint)(lode.seed*16777216),unchecked((uint)i)),unchecked((uint)j));
            }

            // How a kind of rock stands when the ground around it has gone.
            readonly struct Habit
            {
                // Share of the line that has worn away, height, length and
                // width of a block, how far its own rubble lies and how much
                // there is of it, then how it breaks: cuts, wear, swelling.
                public readonly float Gap, Tall, Long, Wide, Apron, Rubble;
                public readonly int Cuts;
                public readonly float Wear, Swell;
                public Habit(float gap,float tall,float length,float wide,float apron,float rubble,int cuts,float wear,float swell) =>
                    (Gap,Tall,Long,Wide,Apron,Rubble,Cuts,Wear,Swell)=(gap,tall,length,wide,apron,rubble,cuts,wear,swell);

                internal static Habit Of(Matter ore) => ore switch
                {
                    // A sharp wall of blades.
                    Matter.Quartz => new(.22f,1.25f,.95f,.72f,1.2f,.8f,8,.44f,.075f),
                    // Rotten rock. Little of it stands, and that in its own rubble.
                    Matter.Copper => new(.74f,.62f,.75f,1.3f,4.5f,3.4f,12,.52f,.13f),
                    // Flags along the beds.
                    Matter.Iron => new(.34f,1,1,1,1.2f,1,6,.36f,.05f),
                    // Thin stringers with gaps between them.
                    Matter.Gold => new(.24f,1.2f,.9f,.85f,1.6f,1.6f,9,.46f,.07f),
                    Matter.Tin => new(.42f,.60f,1.15f,.55f,1.4f,1,7,.40f,.05f),
                    Matter.Silver => new(.58f,.80f,.60f,.80f,1.4f,1.5f,9,.48f,.07f),
                    // Blunt walls of crystals as large as a door.
                    Matter.Lithium => new(.38f,1.1f,1.15f,1.35f,2.6f,1.3f,14,.50f,.10f),
                    // A flat ledge under sandstone.
                    Matter.Uranium => new(.45f,.70f,1.1f,2.2f,2.2f,1.5f,7,.42f,.07f),
                    Matter.Chromite or Matter.Platinum => new(.30f,.80f,1.2f,1.2f,1,.8f,6,.34f,.04f),
                    Matter.Zinc => new(.4f,1,1,1,2,1,13,.52f,.17f),
                    // Round shoulders of a stone that dissolves like marble.
                    Matter.RareEarth => new(.4f,1.15f,1.3f,1.5f,2,1.2f,15,.54f,.12f),
                    _ => new(.4f,1,1,1,1.5f,1,9,.46f,.085f)
                };
            }

            // Whether rock of any stands on this tile. Dunes lie over all of it.
            internal bool Find(bool buried)
            {
                lodes.Clear();
                bodies.Clear();
                if(buried) return false;
                Strata.Near(owner.Planet,(owner.x0+.5)*Side,(owner.z0+.5)*Side,Side*.75f,bodies);
                foreach(var body in bodies) if(body.show>0 && body.form!=Form.Blanket) lodes.Add(body);
                dunes=owner.Planet==Ochre && lodes.Count>0 && Sandy();
                return lodes.Count>0;
            }

            const int Sands=9;
            readonly float[] sand=new float[Sands*Sands];

            // How far the sand sea covers this tile, if it reaches it at all.
            bool Sandy()
            {
                float most=0;
                for(int i=0;i<sand.Length;i++)
                    most=Mathf.Max(most,sand[i]=SandAt(owner.Planet,(owner.x0+i%Sands/(Sands-1.0))*Side,(owner.z0+i/Sands/(Sands-1.0))*Side).share);
                return most>0;
            }

            float Buried(float x,float z)
            {
                float u=Mathf.Clamp(x/Side,0,.9999f)*(Sands-1), v=Mathf.Clamp(z/Side,0,.9999f)*(Sands-1);
                int n=(int)v*Sands+(int)u;
                return Mathf.Lerp(Mathf.Lerp(sand[n],sand[n+1],u%1),Mathf.Lerp(sand[n+Sands],sand[n+Sands+1],u%1),v%1);
            }

            // Whether a body that covers a whole hillside with blocks comes out here.
            internal bool Hill()
            {
                foreach(var body in lodes)
                {
                    if(body.rise<=0 || body.half<4 || body.reach<=200 && body.half<=45) continue;
                    Open(body);
                    for(int i=0;i<17*17;i++) if(Under(i%17*8,i/17*8)<2) return true;
                }
                return false;
            }

            void Open(in Lode body)
            {
                lode=body;
                ox=(float)(lode.x-owner.x0*(double)Side);
                oz=(float)(lode.z-owner.z0*(double)Side);
            }

            // The ore that a clod from this place under the old ground is made of, as
            // Shards tags its blocks.
            internal Vector4 Piece(double east,float deep,double north)
            {
                foreach(var body in bodies)
                {
                    float girth=body.Girth;
                    if(Math.Abs(east-body.x)>girth || Math.Abs(north-body.z)>girth) continue;
                    var p=new float3((float)(east-body.x),IntactHeight(owner.Planet,east,north,0)-deep-body.y,(float)(north-body.z));
                    if(!body.Holds(p,deep)) continue;
                    var bands=ShoreBuilder.Geometry.Fold(((Vector3)body.Bands).normalized);
                    return new Vector4(body.Grade(p,deep),(int)body.ore,bands.x,bands.y);
                }
                return default;
            }

            internal void Raise()
            {
                spent=0;
                foreach(var body in lodes)
                {
                    Open(body);
                    habit=Habit.Of(lode.ore);
                    // Preserve every stone and the random sequence of the tile.
                    // Only give ore bands to material the pack can hold.
                    mineral=Smelt.Uses(lode.ore)?lode.ore:Matter.Rock;
                    if(lode.ore==Matter.Meteorite) Fallen();
                    else if(lode.form==Form.Sheet) Reef();
                    else Crags();
                }
            }

            // Somebody may land here, or sand lies over the rock.
            bool Taken(float x,float z,float radius) => owner.Taken(x,z,radius) || dunes && Buried(x,z)>.3f;

            // Metres from here to the body, a metre under the turf.
            float Under(float x,float z) => lode.Gap(new float3(x-ox,owner.Ground(x,z)-1-lode.y,z-oz));

            bool Inside(float x,float z) => x>=0 && z>=0 && x<Side && z<Side;

            // March along the strike and let the ground decide where on the
            // sheet each station lies.
            void Reef()
            {
                lode.Axes(out var along,out var dip);
                if(dip.y>-.12f) return;
                float step=Mathf.Clamp(lode.half*1.5f,.85f,3.6f), slow=Mathf.Max(1,lode.reach/68);
                float mid=(Side*.5f-ox)*along.x+(Side*.5f-oz)*along.z;
                float edge=Side*.72f+Mathf.Min(lode.down,120)*Mathf.Abs(lode.normal.y);
                int first=Mathf.CeilToInt(Mathf.Max(-lode.reach,mid-edge)/step), last=Mathf.FloorToInt(Mathf.Min(lode.reach,mid+edge)/step);
                var level=math.normalize(new float3(lode.normal.x,0,lode.normal.z));
                float slant=1/math.length(lode.normal.xz);
                int stations=last-first+1;
                feet.Clear();
                // Out of order, so that a full tile thins out along the whole
                // vein. The step is a prime.
                for(int n=0;n<stations;n++)
                for(int strand=-lode.Strands;strand<=lode.Strands && spent<Budget*3/4;strand++)
                {
                    int k=first+(int)(n*7919L%stations);
                    Seed(k,3+strand*8);
                    float u=(k+.25f+.5f*Draw())*step, v=0;
                    float3 p=default, aside=lode.normal*(strand*lode.Fork(u));
                    float thickness=0;
                    for(int pass=0;pass<7;pass++)
                    {
                        p=along*u+dip*v+aside;
                        p-=lode.normal*lode.Across(p,out _);
                        v+=(lode.y+p.y-owner.Ground(ox+p.x,oz+p.z))/-dip.y;
                    }
                    lode.Across(p,out thickness);
                    if(thickness<.07f) continue;
                    // Long stretches stand and long stretches are gone.
                    float swell=.5f+.5f*Mathf.Sin(u*.21f/slow+lode.seed*13+strand*2)*Mathf.Sin(u*.083f+lode.seed*31+strand);
                    bool gone=.5f+.5f*Mathf.Sin(u*.37f+lode.seed*71+strand*3.1f+1.3f*Mathf.Sin(u*.137f+lode.seed*23))<habit.Gap;
                    // A wide bed is many beds, and only the hard ones stand out.
                    float bed=Mathf.Max(step*1.1f,7.5f);
                    int beds=thickness*2<bed*1.4f?1:Mathf.FloorToInt(2*thickness/bed);
                    float shoot=lode.Grade(p,.5f);
                    for(int b=0;b<beds;b++)
                    {
                        float w=beds==1?0:-thickness+(b+.5f+.34f*(Draw()-.5f))*2*thickness/beds;
                        // Ledges of a wide bed come and go along the strike.
                        float hard=beds==1?1:math.smoothstep(.42f,.80f,.5f+.5f*Mathf.Sin(b*2.4f+lode.seed*91+u*.019f)*Mathf.Sin(u*.047f+b*1.9f+lode.seed*17));
                        float proud=habit.Tall*lode.rise*(.16f+1.0f*swell*hard)*(.40f+.45f*Draw()+.95f*Draw()*Draw()*Draw());
                        if(gone || Draw()>.36f+.80f*swell*hard) proud=0;
                        // The pulse samples the centre of the strike. Keep a rib
                        // either side of it, even where the rest has weathered away.
                        if(lode.ore==Matter.Graphite && lode.rise>0 && ReliefMap.Revision is 2 or 3 &&
                            strand==0 && (k==-1 || k==0) && b==beds/2)
                            proud=Mathf.Max(proud,.85f);
                        float slide=beds==1?0:step*1.3f*(Draw()-.5f);
                        float x=ox+p.x+level.x*w*slant+along.x*slide, z=oz+p.z+level.z*w*slant+along.z*slide;
                        if(!Inside(x,z)) continue;
                        if(proud>.12f) Block(x,z,along,-dip,step,beds==1?thickness:Mathf.Min(bed*.42f,2.2f),proud,shoot);
                        feet.Add((x,z,Mathf.Min(thickness,2.2f),proud,shoot));
                    }
                }
                // Rubble takes what room the blocks have left.
                for(int n=0;n<feet.Count && spent<Budget;n++)
                {
                    var (x,z,thick,proud,shoot)=feet[n];
                    Seed(n,97);
                    // Frost has filled the foot of the rib with its own rubble.
                    int broken=lode.rise>0?Mathf.FloorToInt(habit.Rubble*(proud>.12f?1.6f:.6f)+Draw()):0;
                    for(int i=0;i<broken;i++)
                    {
                        float off=(Draw()<.5f?-1:1)*(thick*Draw()+.1f+habit.Apron*Draw()*Draw()), slip=step*(Draw()-.5f);
                        float rx=x+level.x*off+along.x*slip, rz=z+level.z*off+along.z*slip;
                        if(Inside(rx,rz)) Stone(rx,rz,Range(.07f,.20f)+.30f*Mathf.Min(1.4f,.3f+proud)*Draw()*Draw(),shoot);
                    }
                    Trail(x,z,proud,shoot);
                }
            }

            // One jointed block of the rib and often a second that has begun
            // to lean away from it.
            void Block(float x,float z,Vector3 along,Vector3 up,float step,float thick,float proud,float grade)
            {
                uint after=Strata.Hash(state,41);
                var before=owner.Reach;
                Hew(x,z,along,up,step,thick,proud,grade);
                Settle(before,after);
            }

            // A block that stands in somebody's way is cut like any other and then
            // taken out again, so that all that follow stay as they were.
            void Settle(in Groundwork.Extent before,uint after)
            {
                spent+=owner.fractures.Count-before.Rock;
                if(taken) owner.Recall(before);
                taken=false;
                state=after;
            }

            void Hew(float x,float z,Vector3 along,Vector3 up,float step,float thick,float proud,float grade)
            {
                float ground=owner.Ground(x,z);
                if(ground<-.6f || Under(x,z)>1) return;
                float a=habit.Long*step*(.34f+.62f*Draw()*Draw()+.22f*Draw()), c=Mathf.Clamp(habit.Wide*thick*Range(.55f,1.02f),.09f,2.4f);
                // The tile knows the ground no farther than one square beyond its edge.
                a=Mathf.Min(a,Spacing+Mathf.Min(Mathf.Min(x,Side-x),Mathf.Min(z,Side-z)));
                // The bed follows the land. A block that would bridge a hollow
                // has cracked across it.
                float uphill=0;
                for(int pass=0;pass<3;pass++)
                {
                    float fore=owner.Ground(x+along.x*a,z+along.z*a), aft=owner.Ground(x-along.x*a,z-along.z*a);
                    uphill=(fore-aft)/(2*a);
                    if(Mathf.Abs(fore+aft-2*ground)<.4f*a) break;
                    a*=.6f;
                }
                float reach=Mathf.Max(a,c);
                taken=Taken(x,z,reach*1.2f) || owner.AtHome(x,z,Mathf.Max(.4f,reach));
                float root=.35f+.35f*proud;
                var stand=Vector3.Slerp(Vector3.Normalize(up),Vector3.up,.45f);
                var tilt=Quaternion.Euler(Range(-11,11),Range(-17,17),Range(-13,13));
                Vector3 A=tilt*((along+Vector3.up*uphill).normalized*a), B=tilt*(stand*(.5f*(proud+root)));
                var C=Vector3.Cross(A,B).normalized*c;
                var centre=new Vector3(x,ground+.5f*(proud-root),z);
                owner.OreSeat(centre,reach,mineral,grade);
                if(!owner.fractures.Shard(ref state,centre,A,B,C,habit.Cuts,habit.Wear,Range(.82f,1),grade,(int)mineral,lode.Bands,
                    owner.veneer,habit.Swell,rooted:true)) return;
                owner.footprint.Add(new Vector3(x,Mathf.Max(.4f,reach),z));
                if(proud<.25f || Draw()>.7f) return;
                // Split along a joint, shorter and turned out of line.
                float side=Draw()<.5f?-1:1, size=Range(.40f,.72f);
                var lean=Quaternion.AngleAxis(side*Range(8,26),A.normalized)*Quaternion.Euler(0,Range(-24,24),0);
                float bx=x+C.x/c*side*(c*.9f+.18f)+A.x*Range(-.7f,.7f), bz=z+C.z/c*side*(c*.9f+.18f)+A.z*Range(-.7f,.7f);
                if(!Inside(bx,bz) || Under(bx,bz)>1.5f) return;
                taken|=owner.AtHome(bx,bz,reach*size);
                float low=owner.Ground(bx,bz);
                owner.OreSeat(new Vector3(bx,low+.5f*size*proud-.12f,bz),reach*size,mineral,grade);
                owner.footprint.Add(new Vector3(bx,reach*size,bz));
                owner.fractures.Shard(ref state,new Vector3(bx,low+.5f*size*proud-.12f,bz),lean*A*size,lean*B*size,
                    lean*C*Range(.5f,.8f),habit.Cuts,habit.Wear+.05f,Range(.78f,.98f),grade,(int)mineral,lean*(Vector3)lode.Bands,
                    owner.veneer,habit.Swell,rooted:true);
            }

            // Frost and rain carry pieces down the slope. They get smaller and
            // fewer with distance, so walking up the trail finds the source.
            void Trail(float x,float z,float proud,float grade)
            {
                float dx=owner.Ground(x+2,z)-owner.Ground(x-2,z), dz=owner.Ground(x,z+2)-owner.Ground(x,z-2);
                float slope=Mathf.Sqrt(dx*dx+dz*dz)*.25f;
                var fall=slope>.004f?new Vector2(-dx,-dz).normalized:default;
                float run=5+Mathf.Min(34,110*slope);
                int count=Mathf.FloorToInt((lode.rise>0?1.15f:.7f)*Range(.4f,1.6f)+.6f*proud);
                for(int i=0;i<count;i++)
                {
                    float d=-Mathf.Log(1-.97f*Draw())*run*.5f, turn=2*Mathf.PI*Draw(), loose=.5f+(1-Mathf.Min(1,slope*6))*2.2f+.13f*d;
                    float px=x+fall.x*d+Mathf.Cos(turn)*loose*Draw(), pz=z+fall.y*d+Mathf.Sin(turn)*loose*Draw();
                    float size=Range(.05f,.13f)+Range(0,.24f)*Mathf.Exp(-d*.16f)*Mathf.Min(1,.4f+proud);
                    if(Inside(px,pz)) Stone(px,pz,size,grade);
                }
            }

            void Stone(float x,float z,float size,float grade)
            {
                uint after=Strata.Hash(state,43);
                var before=owner.Reach;
                Drop(x,z,size,grade);
                if(owner.fractures.Count>before.Rock) spent-=owner.fractures.Extra;
                Settle(before,after);
            }

            // Loose stones whose visible faces change with distance. Replay their
            // cuts at the settled centre. The private seed never advances the
            // stream used to place another stone.
            internal readonly List<(int block, uint seed, Quaternion turn)> copper = new();

            internal static bool Chips(Matter ore) => ore is Matter.Quartz or Matter.Copper or Matter.Iron;

            internal static void Loose(ShoreBuilder.Geometry mesh, ref uint seed, OreBlock piece, Quaternion turn, float flat, bool legacy = false, bool plain = false)
            {
                float size=piece.size;
                float Range(ref uint random,float a,float b) => Mathf.Lerp(a,b,Strata.Draw(ref random));
                mesh.Shard(ref seed,piece.centre,turn*new Vector3(size*Range(ref seed,.8f,1.3f),0,0),
                    turn*new Vector3(0,flat*size*Range(ref seed,.45f,.75f),0),turn*new Vector3(0,0,size*Range(ref seed,.6f,1)),5,.42f,Range(ref seed,.8f,1),
                    piece.grade,(int)piece.ore,turn*Vector3.up,null,loose:!legacy,plain:plain);
            }

            // Replay only the visible stone. Its seat, contact mesh and yield
            // still come from the original cut, even on older terrain.
            internal static void IronSlab(ShoreBuilder.Geometry mesh, uint seed, OreBlock piece, Quaternion turn, bool near)
            {
                float size=piece.size;
                float length=size*Mathf.Lerp(.98f,1.24f,Strata.Draw(ref seed));
                float height=size*Mathf.Lerp(.32f,.43f,Strata.Draw(ref seed));
                float width=size*Mathf.Lerp(.57f,.79f,Strata.Draw(ref seed));
                // The split runs the length of the stone. The sloping face
                // exposes successive beds from its thick back to its thin lip.
                mesh.Shard(ref seed,piece.centre,turn*(Vector3.right*length),turn*(Vector3.up*height),
                    turn*(Vector3.forward*width),near?5:2,.32f,Mathf.Lerp(.8f,1,Strata.Draw(ref seed)),
                    piece.grade,(int)Matter.Iron,turn*Vector3.up,null,slab:true);
            }

            void Drop(float x,float z,float size,float grade)
            {
                float ground=owner.Ground(x,z);
                if(ground<-.6f) return;
                taken=Taken(x,z,size*1.5f);
                // It lies flat against the slope, a little sunk.
                var slope=new Vector3(owner.Ground(x-size,z)-owner.Ground(x+size,z),2*size,owner.Ground(x,z-size)-owner.Ground(x,z+size));
                var turn=Quaternion.FromToRotation(Vector3.up,slope)*Quaternion.Euler(Range(-16,16),360*Draw(),Range(-16,16));
                // Schist falls apart in flakes. One piece of potch in twenty has fire.
                float flat=lode.ore==Matter.Graphite?.35f:1;
                if(lode.ore==Matter.Opal) grade=Draw()<.05f?Range(.7f,1):.3f*grade;
                bool legacy=LegacyRocks(owner.Planet);
                float offset=legacy?Range(-.05f,.28f):Range(-.08f,.12f);
                var centre=new Vector3(x,ground+flat*size*offset,z);
                owner.OreSeat(centre,0,mineral,grade,size);
                if(!taken && Chips(mineral)) copper.Add((owner.blocks.Count-1,state,turn));
                // Quartz and iron keep their original solids on every land.
                Loose(owner.fractures,ref state,owner.blocks[^1],turn,flat,legacy:legacy,plain:mineral==Matter.Quartz);
                if(size>.2f) owner.footprint.Add(new Vector3(x,size,z));
            }

            // A stock or a rusted cap has no strike. Its hard parts stand in
            // knots on a lattice that is fixed to the body, wherever the body
            // itself lies under the turf.
            void Crags()
            {
                if(lode.rise<=0 && lode.ore!=Matter.Opal) return;
                bool small=lode.reach<40;
                float pitch=small?2.1f:7, girth=lode.Girth-lode.wave;
                int x0=Mathf.FloorToInt((Mathf.Max(0,ox-girth)-ox)/pitch), x1=Mathf.CeilToInt((Mathf.Min(Side,ox+girth)-ox)/pitch);
                int z0=Mathf.FloorToInt((Mathf.Max(0,oz-girth)-oz)/pitch), z1=Mathf.CeilToInt((Mathf.Min(Side,oz+girth)-oz)/pitch);
                // Visit the lattice out of order, so that a full tile thins out
                // everywhere and not along one side. The step is a prime.
                int wide=x1-x0, all=wide*(z1-z0);
                for(int k=0;k<all && spent<Budget;k++)
                {
                    int n=(int)(k*7919L%all), i=x0+n%wide, j=z0+n/wide;
                    Seed(i,j);
                    var p=new float2(i+Draw(),j+Draw())*pitch;
                    float x=ox+p.x, z=oz+p.y;
                    if(!Inside(x,z)) continue;
                    float gap=Under(x,z);
                    if(gap>2) continue;
                    float knot=.5f+.5f*math.sin(p.x*.13f+lode.seed*37+1.7f*math.sin(p.y*.061f))*math.sin(p.y*.17f+lode.seed*53);
                    float share=gap<0?math.smoothstep(small?.36f:lode.ore==Matter.RareEarth?.32f:.48f,.80f,knot)*(small?.75f:.55f):0;
                    float grade=lode.Grade(new float3(p.x,0,p.y),.5f);
                    if(Draw()>share)
                    {
                        if(Draw()<(small?.22f:.06f)) Stone(x,z,Range(.05f,.19f),grade);
                        continue;
                    }
                    if(lode.rise<=0) { Stone(x,z,Range(.05f,.13f),grade); continue; }
                    var along=Quaternion.Euler(0,360*(lode.seed+.12f*Draw()),0)*Vector3.right;
                    Block(x,z,along,Vector3.up,Range(.9f,2.3f)*(small?1:1.25f),Range(.45f,1.3f)*(small?1:1.25f),lode.rise*Range(.2f,1.1f)*(.35f+.65f*knot),grade);
                }
            }

            // A lump of metal where it came down, worn smooth, with a few
            // pieces that broke from it on the way.
            void Fallen()
            {
                Seed(5,9);
                if(Inside(ox,oz) && !Taken(ox,oz,lode.reach*1.3f))
                {
                    var turn=Quaternion.Euler(Range(-20,20),360*Draw(),Range(-20,20));
                    owner.OreSeat(new Vector3(ox,lode.y,oz),lode.reach,mineral,lode.Grade(default,.5f));
                    owner.fractures.Shard(ref state,new Vector3(ox,lode.y,oz),turn*Vector3.right*lode.reach,turn*Vector3.up*lode.half,
                        turn*Vector3.forward*(lode.reach*Range(.62f,.85f)),52,.42f,.95f,lode.Grade(default,.5f),(int)mineral,Vector3.up,owner.veneer,.05f,thumbed:true);
                    owner.footprint.Add(new Vector3(ox,lode.reach,oz));
                }
                Seed(6,9);
                for(int i=0;i<5;i++)
                {
                    float d=Range(2,26), a=2*Mathf.PI*(lode.seed+.16f*Draw());
                    float x=ox+Mathf.Cos(a)*d, z=oz+Mathf.Sin(a)*d, size=Range(.05f,.16f);
                    if(Inside(x,z)) Stone(x,z,size,.6f);
                }
            }
        }
    }
}
