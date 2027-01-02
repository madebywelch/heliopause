using System.Collections.Generic;
using UnityEngine;
using Part=Heliopause.HomeParts.Part;

namespace Heliopause
{
    // The light steel that a panel waits in: cold rolled channels, flat straps,
    // gussets and bolts. Millimetres on right, up and forward, about the point that
    // HomeShape gives each part, like the sculpted ones. Nothing here is thicker than the finished
    // panel, so the skin closes over it.
    internal sealed class HomeSteel
    {
        internal const int Zinc=1, Bolt=4; // Finishes in HomeParts.
        const float High=2750, Post=1395, Stud=478;
        internal readonly List<Vector3> Points=new(), Normals=new();
        internal readonly List<Vector2> Numbers=new();
        internal readonly List<int> Triangles=new();
        readonly int level;

        internal HomeSteel(Part part,int level)
        {
            this.level=level;
            if(HomeParts.IsDigit(part)) { Stencil(part-Part.Digit0); return; }
            switch(part)
            {
                case Part.ToolRack: ToolRack(); break;
                case Part.FieldSkirt: FieldSkirt(); break;
                case Part.FrameDeck: Deck(); break;
                case Part.FrameWall: Wall(); break;
                case Part.FrameWindow: Window(); break;
                case Part.FrameDoor: Door(); break;
                case Part.FrameRoof: Roof(); break;
                case Part.Closet: Closet(710,1800); break;
                case Part.SuitStand: Closet(410,2000); break;
                case Part.Charger: Charger(-1,1); break;
                case Part.OneBay: Charger(-1); break;
                case Part.Slab: Slab(); break;
                case Part.Robot: Robot(); break;
                case Part.OilTank: OilTank(); break;
                case Part.Bin: Bin(); break;
                case Part.SandBed: Bed(true); break;
                case Part.PeatBed: Bed(false); break;
                case Part.Litter: Heap(false); break;
                case Part.Humus: Heap(true); break;
                case Part.Rip: Rip(); break;
                case Part.Heater: Heater(); break;
                case Part.Rods: Rods(12.5f,10); break;
                case Part.Cooler: Cooler(); break;
                case Part.Rime: Rime(); break;
                case Part.Outlet: Outlet(); break;
                case Part.Thermometer:
                    Chest(new(0,0,15),new(300,170,30),10,6);
                    Chest(new(0,0,29),new(262,132,8),3,12);
                    break;
                default: Rim(); break;
            }
        }

        // Flat ink, viewed from +Z. Leave bridges across the enclosed spaces.
        void Stencil(int digit)
        {
            static Vector3 Point(float x,float y) => new(-x,y,0);
            void Bar(float left,float bottom,float right,float top) =>
                Quad(Point(left,bottom),Point(right,bottom),Point(right,top),Point(left,top),Vector3.forward,5);

            if(digit==1)
            {
                Bar(-36,-62,36,-42);
                Bar(-10,-42,14,62);
                Quad(Point(-36,27),Point(-10,40),Point(-10,62),Point(-36,49),Vector3.forward,5);
                return;
            }
            void Across(int y,bool split)
            {
                if(!split) { Bar(-44,y-11,44,y+11); return; }
                Bar(-44,y-11,-4,y+11);
                Bar(4,y-11,44,y+11);
            }
            if(digit!=4) Across(51,digit is 0 or 8 or 9);
            if(digit is not (0 or 7)) Across(0,false);
            if(digit is not (4 or 7)) Across(-51,digit is 0 or 6 or 8);
            if(digit is not (2 or 3 or 7)) Bar(-44,digit==0?0:11,-21,digit==4?62:40);
            if(digit is not (5 or 6)) Bar(21,digit is 0 or 7?0:11,44,digit==4?62:40);
            if(digit is 0 or 2 or 6 or 8) Bar(-44,-40,-21,digit==0?0:-11);
            if(digit!=2) Bar(21,digit is 4 or 7?-62:-40,44,digit is 0 or 7?0:-11);
        }

        // Four open-ended spanners on spring clips, facing into the room.
        void ToolRack()
        {
            Chest(new(0,0,8),new(272,328,20),9,5);
            Chest(new(0,0,18),new(254,310,8),3,7);
            for(int i=0;i<4;i++)
            {
                float x=93-62*i, jaw=8-i;
                Rod(new(x,-57,43),new(x,96,43),7,Bolt);
                Chest(new(x,-75,43),new(30,116,30),12,i%2==0?3:7);
                Chest(new(x,93,43),new(2*jaw+26,22,16),5,Zinc);
                foreach(int side in new[]{-1,1})
                    Chest(new(x+side*(jaw+6),111,43),new(12,30,16),4,Zinc);
                Chest(new(x,16,31),new(42,17,20),4,0);
                if(level==2) continue;
                foreach(int side in new[]{-1,1})
                    Chest(new(x+side*10,16,43),new(8,16,20),3,0);
            }
        }

        // A metre of shelter laminate, over the dark floor edge. The corner
        // folds overlap and the vertical straps stretch with the cloth.
        void FieldSkirt()
        {
            const int cloth=8, lining=9;
            foreach(int s in new[]{-1,1})
            {
                Chest(new(0,-500,s*1490),new(3010,1000,32),0,cloth);
                Chest(new(s*1490,-500,0),new(32,1000,3010),0,cloth);
                if(level==2) continue;
                foreach(int x in new[]{-1400,-470,470,1400})
                {
                    Chest(new(x,-500,s*1506),new(38,1000,10),0,lining);
                    Chest(new(s*1506,-500,x),new(10,1000,38),0,lining);
                }
            }
        }

        // One housing warms, cools and lets the heat out: a deep frame round a dark
        // back, and under the grille a strip of glass that HomeBoard writes on.
        void Housing(int mark)
        {
            Chest(new(0,285,110),new(840,50,220),15,6);
            Chest(new(0,-242,110),new(840,136,220),15,6);
            foreach(int s in new[]{-1,1}) Chest(new(s*395,43,110),new(50,460,214),13,6);
            Chest(new(0,43,16),new(760,450,28),4,5);
            Chest(new(0,-242,217),new(734,118,8),3,0);
            Chest(new(0,-242,219),new(716,100,8),3,12);
            if(level==2) return;
            Chest(new(-393,-242,221),new(20,54,8),3,mark);
            foreach(int x in new[]{-1,1}) foreach(int y in new[]{-60,150}) Head(new(x*395,y,217),Vector3.forward,6,4);
        }

        void Heater()
        {
            Housing(3);
            Rods(11,5);
            if(level==0) for(int i=0;i<5;i++) foreach(int s in new[]{-1,1}) Rod(new(s*372,Row(i),90),new(s*346,Row(i),90),18,Bolt);
            int n=level==0?13:level==1?7:0;
            for(int i=0;i<n;i++)
            {
                float x=-348+696f*i/(n-1);
                Rod(new(x,-176,188),new(x,262,188),level==0?4.5f:6,Bolt);
            }
        }

        static float Row(int i) => -128+86*i;
        void Rods(float radius,int finish)
        {
            for(int i=0;i<5;i++) Rod(new(-345,Row(i),90),new(345,Row(i),90),radius,finish);
        }

        const int Fins=27;
        void Cooler()
        {
            Housing(Zinc);
            int step=level==0?1:level==1?2:4;
            for(int i=0;i<Fins;i+=step) Chest(new(-351+i*27,43,105),new(step*6,436,120),0,Zinc);
        }

        // White on every other fin, and grains that have dropped to the lower edge.
        void Rime()
        {
            for(int i=0;i<Fins;i+=level==2?4:2) Chest(new(-351+i*27,43,106),new(level==2?28:14,434,126),0,16);
            if(level==2) return;
            var random=new System.Random(5);
            float R(float a,float b) => Mathf.Lerp(a,b,(float)random.NextDouble());
            for(int i=0;i<(level==0?170:60);i++)
                Grain(new(R(-355,355),-168+R(0,46)*R(0,1),R(128,196)),R(7,18),Quaternion.Euler(R(0,360),R(0,360),R(0,360)));
        }

        void Outlet()
        {
            Housing(3);
            int n=level==2?4:8;
            for(int i=0;i<n;i++)
            {
                float y=-150+390f*(i+.5f)/n;
                Bar(new(-372,y,150),new(372,y,150),new Vector3(0,-.62f,.78f),level==2?110:78,7);
            }
        }

        // A block with all its edges round, about its own middle.
        void Chest(Vector3 middle,Vector3 size,float round,int finish)
        {
            var half=size/2;
            float r=level==2?0:Mathf.Min(round,Mathf.Min(half.x,Mathf.Min(half.y,half.z))*.9f);
            float[] Cuts(float e) => r<=0?new[]{-e,e}:level==0?new[]{-e,-e+r*.3f,-e+r,e-r,e-r*.3f,e}:new[]{-e,-e+r,e-r,e};
            for(int axis=0;axis<3;axis++) for(int s=-1;s<=1;s+=2)
            {
                int u=(axis+1)%3, w=(axis+2)%3;
                float[] across=Cuts(half[u]), along=Cuts(half[w]);
                var side=Vector3.zero;
                side[axis]=s;
                int first=Points.Count, m=along.Length;
                foreach(float a in across) foreach(float b in along)
                {
                    var p=side*half[axis];
                    p[u]=a; p[w]=b;
                    var way=side;
                    if(r>0)
                    {
                        var core=Vector3.Max(-half+Vector3.one*r,Vector3.Min(half-Vector3.one*r,p));
                        way=(p-core).normalized;
                        p=core+way*r;
                    }
                    Points.Add((middle+p)*.001f);
                    Normals.Add(way);
                    Numbers.Add(new Vector2(0,finish));
                }
                for(int i=0;i+1<across.Length;i++) for(int j=0;j+1<m;j++)
                {
                    int a=first+i*m+j, b=a+1, c=a+m+1, d=a+m;
                    Triangles.AddRange(s>0?new[]{a,d,c,a,c,b}:new[]{a,c,d,a,b,c});
                }
            }
        }

        // Round and smooth, with flat ends.
        void Rod(Vector3 from,Vector3 to,float radius,int finish)
        {
            int n=level==0?10:level==1?6:4, first=Points.Count;
            var axis=(to-from).normalized;
            var u=Vector3.Cross(axis,Mathf.Abs(axis.y)>.9f?Vector3.right:Vector3.up).normalized;
            var v=Vector3.Cross(axis,u);
            void Ring(Vector3 at,Vector3? flat)
            {
                for(int i=0;i<n;i++)
                {
                    float a=i*2*Mathf.PI/n;
                    var way=u*Mathf.Cos(a)+v*Mathf.Sin(a);
                    Points.Add((at+way*radius)*.001f);
                    Normals.Add(flat??way);
                    Numbers.Add(new Vector2(0,finish));
                }
            }
            Ring(from,null); Ring(to,null); Ring(from,-axis); Ring(to,axis);
            for(int i=0;i<n;i++)
            {
                int j=(i+1)%n;
                Triangles.AddRange(new[]{first+i,first+n+j,first+n+i,first+i,first+j,first+n+j});
                if(i<2) continue;
                Triangles.AddRange(new[]{first+2*n,first+2*n+i,first+2*n+i-1,first+3*n,first+3*n+i-1,first+3*n+i});
            }
        }

        void Grain(Vector3 at,float size,Quaternion turn)
        {
            int first=Points.Count;
            foreach(var way in new[]{Vector3.right,Vector3.up,Vector3.forward,Vector3.left,Vector3.down,Vector3.back})
            {
                Points.Add((at+turn*way*size)*.001f);
                Normals.Add(turn*way);
                Numbers.Add(new Vector2(0,16));
            }
            for(int k=0;k<8;k++)
            {
                int a=first+((k&1)==0?0:3), b=first+((k&2)==0?1:4), c=first+((k&4)==0?2:5);
                bool turned=((k&1)+(k>>1&1)+(k>>2&1))%2==1;
                Triangles.AddRange(turned?new[]{a,c,b}:new[]{a,b,c});
            }
        }

        // Shared by the bed mesh and the feet on its ripples. Coordinates in metres.
        internal static float BedRise(float a,float b,bool sand)
        {
            float Noise(float x,float z,float size) => Mathf.PerlinNoise(x/size+31.7f,z/size+17.3f)-.5f;
            float ripple=sand?.012f*Mathf.Sin(23*(a+.5f*b)+5*Noise(a,b,.7f)):.03f*Noise(a,b,.05f);
            float rise=.13f*Noise(a,b,1.1f)+.035f*Noise(a,b,.23f)+ripple;
            float edge=Mathf.Clamp01(6*(1-Mathf.Max(Mathf.Abs(a),Mathf.Abs(b))/1.39f));
            return edge*Mathf.Clamp(.01f+rise,-.09f,.08f);
        }

        void Bed(bool sand)
        {
            // The sump replaces the middle of the deck. Below the lowest ripple
            // (830 mm) leave 1500 mm of sand, 200 mm of gravel and a 50 mm pan.
            if(sand) Bar(new(-1300,-455,0),new(1300,-455,0),Vector3.up,930,2600,7);
            Body(Vector3.zero,2800,820,2800,18,5);
            for(int side=-1;side<=1;side+=2)
            {
                // Close the deck around the pit between the four legs.
                if(sand)
                {
                    Bar(new(-1500,-90,side*1390),new(1500,-90,side*1390),Vector3.up,180,220,7);
                    Bar(new(side*1390,-90,-1280),new(side*1390,-90,1280),Vector3.up,180,220,7);
                }
                Bar(new(-1420,460,side*1400),new(1420,460,side*1400),Vector3.up,920,40,6);
                Bar(new(side*1400,460,-1380),new(side*1400,460,1380),Vector3.up,920,40,6);
                Bar(new(-1440,935,side*1400),new(1440,935,side*1400),Vector3.up,30,80);
                Bar(new(side*1400,935,-1360),new(side*1400,935,1360),Vector3.up,30,80);
                if(level==2) continue;
                for(int i=-1;i<=1;i++)
                {
                    Bar(new(i*1300,0,side*1420),new(i*1300,920,side*1420),Vector3.right,60,36);
                    Bar(new(side*1420,0,i*1300),new(side*1420,920,i*1300),Vector3.forward,60,36);
                }
            }

            // Shared grid at three resolutions. Fade the ripples into the retaining lip.
            int n=level==0?80:level==1?32:8, first=Points.Count;
            for(int z=0;z<=n;z++) for(int x=0;x<=n;x++)
            {
                float u=2f*x/n-1,v=2f*z/n-1,a=u*1.39f,b=v*1.39f;
                Points.Add(new(a,.92f+BedRise(a,b,sand),b));
                Numbers.Add(new(0,sand?14:15));
                if(x==0 || z==0) continue;
                int i=Points.Count-1;
                Triangles.Add(i-n-2); Triangles.Add(i-1); Triangles.Add(i);
                Triangles.Add(i-n-2); Triangles.Add(i); Triangles.Add(i-n-1);
            }
            for(int z=0;z<=n;z++) for(int x=0;x<=n;x++)
            {
                int i=first+z*(n+1)+x;
                var across=Points[x<n?i+1:i]-Points[x>0?i-1:i];
                var along=Points[z<n?i+n+1:i]-Points[z>0?i-n-1:i];
                Normals.Add(Vector3.Cross(along,across).normalized);
            }
        }

        void OilTank()
        {
            Body(Vector3.zero,620,85,620,90,5);
            Body(new(0,65,0),560,775,560,180,2);
            foreach(int y in new[]{110,690})
            {
                Body(new(0,y,0),584,58,584,192,Zinc);
                Body(new(0,y+14,0),590,24,590,195,5);
            }
            Body(new(0,800,0),548,65,548,174,Zinc);
            Body(new(0,855,160),142,85,142,70,5);
            Body(new(0,918,160),188,42,188,93,3);
            Body(new(0,952,160),116,10,116,57,12);
            if(level==2) return;
            Body(new(0,856,-125),90,46,90,44,5);
            Body(new(0,890,-125),106,28,106,52,Bolt);
            foreach(int side in new[]{-1,1})
            {
                Body(new(0,580,side*280),190,62,12,5,3);
                Body(new(side*280,580,0),12,62,190,5,3);
            }
        }

        void Bin()
        {
            Body(new(0,52,0),800,38,680,16,5);
            for(int s=-1;s<=1;s+=2)
            {
                for(int t=-1;t<=1;t+=2)
                {
                    Body(new(s*377,0,t*317),52,756,52,8,1);
                    Body(new(s*377,738,t*317),59,24,59,7,3);
                }
                for(int i=0;i<7;i++)
                {
                    float y=128+91*i;
                    int coat=i==6?3:9;
                    Bar(new(-400,y,s*341),new(400,y,s*341),Vector3.up,64,18,coat);
                    Bar(new(s*402,y,-331),new(s*402,y,331),Vector3.up,64,18,coat);
                    if(level==0) for(int t=-1;t<=1;t+=2)
                        Bar(new(t*377,y,s*350),new(t*377,y,s*356),Vector3.up,15,15,Bolt);
                }
                Bar(new(-410,734,s*341),new(410,734,s*341),Vector3.up,25,36,5);
                Bar(new(s*395,734,-330),new(s*395,734,330),Vector3.up,25,36,5);
                Bar(new(s*416,580,-99),new(s*416,580,99),Vector3.up,32,32,5);
            }
        }

        void Heap(bool cured)
        {
            Body(Vector3.zero,738,500,612,43,cured?5:9);
            var random=new System.Random(183);
            for(int i=0;i<170;i++)
            {
                float x=random.Next(-329,330),z=random.Next(-270,271);
                float y=560-42*(x*x/110000+z*z/74000)+random.Next(-20,20);
                Body(new(x,y-63,z),79,76,74,28,cured?i%2*5:i%3==0?5:9);
                if(cured) continue;
                var tip=new Vector3(random.Next(-48,49),random.Next(4,22),random.Next(-37,38));
                var at=new Vector3(x,y+14,z);
                Bar(at-tip,at+tip,Vector3.up,7,10,i%2==0?8:6);
            }
        }

        // A split through the dark core with the two ragged edges peeled back.
        void Rip()
        {
            Vector3[] seam={ new(-190,-145,1),new(-86,-48,18),new(-62,-58,24),
                new(0,0,36),new(26,62,16),new(84,74,11),new(154,172,1) };
            for(int i=1;i<seam.Length;i++)
            {
                var a=seam[i-1];
                var b=seam[i];
                Vector3 Edge(Vector3 p,float side) => new(p.x+side*p.z,p.y,7);
                Quad(Edge(a,-1),Edge(a,1),Edge(b,1),Edge(b,-1),Vector3.forward,5);
                for(int side=-1;side<=1;side+=2)
                {
                    Vector3 Lip(Vector3 p) => new(p.x+side*p.z*1.6f,p.y,7+p.z*(i%2==0?.45f:1));
                    var normal=Vector3.Cross(Lip(a)-Edge(a,side),Edge(b,side)-Edge(a,side)).normalized*side;
                    Quad(Edge(a,side),Lip(a),Lip(b),Edge(b,side),normal,Bolt);
                }
            }
        }

        // The open frame of SuitCloset.
        void Closet(float w,float lintel)
        {
            const float d=350, h=2040;
            void Box(Vector3 low,Vector3 high) => Bar(new((low.x+high.x)/2,low.y,(low.z+high.z)/2),new((low.x+high.x)/2,high.y,(low.z+high.z)/2),Vector3.right,high.x-low.x,high.z-low.z);
            foreach(int s in new[]{-1,1}) Box(new(s<0?-w:w-34,0,-d),new(s<0?-w+34:w,h,d));
            Box(new(-w,lintel,-d),new(w,h,d));
            Box(new(-w,0,-d),new(w,90,d));
            Box(new(-w+30,90,-d),new(w-30,lintel,-d+24));
        }

        void Quad(Vector3 a,Vector3 b,Vector3 c,Vector3 d,Vector3 normal,int finish)
        {
            int i=Points.Count;
            foreach(var p in new[]{a,b,c,d}) { Points.Add(p*.001f); Normals.Add(normal); Numbers.Add(new Vector2(0,finish)); }
            // Clockwise as Unity sees it from outside.
            bool turned=Vector3.Dot(Vector3.Cross(b-a,c-a),normal)<0;
            Triangles.AddRange(turned?new[]{i,i+2,i+1,i,i+3,i+2}:new[]{i,i+1,i+2,i,i+2,i+3});
        }

        // A body with round upright corners and a small bevel along its top, standing on Foot.
        void Body(Vector3 foot,float wide,float tall,float deep,float round,int finish)
        {
            int n=level==0?5:level==1?2:1;
            float bevel=level==2?0:Mathf.Min(round*.5f,14);
            var ring=new List<(Vector2 at,Vector2 way)>();
            for(int c=0;c<4;c++)
            {
                var middle=new Vector2((c is 0 or 3?1:-1)*(wide/2-round),(c<2?1:-1)*(deep/2-round));
                for(int k=0;k<=n;k++)
                {
                    float a=(c*90+k*90f/n)*Mathf.Deg2Rad;
                    var way=new Vector2(Mathf.Cos(a),Mathf.Sin(a));
                    ring.Add((middle+way*round,way));
                }
            }
            int first=Points.Count, m=ring.Count;
            void Row(float y,float inside,float rise)
            {
                foreach(var (at,way) in ring)
                {
                    Points.Add((foot+new Vector3(at.x-way.x*inside,y,at.y-way.y*inside))*.001f);
                    Normals.Add(new Vector3(way.x,rise,way.y).normalized);
                    Numbers.Add(new Vector2(0,finish));
                }
            }
            Row(0,0,0); Row(tall-bevel,0,0);
            int rows=2;
            if(bevel>0) { Row(tall-bevel*.3f,bevel*.3f,1); Row(tall,bevel,4); rows=4; }
            for(int r=0;r+1<rows;r++)
                for(int i=0;i<m;i++)
                {
                    int a=first+r*m+i, b=first+r*m+(i+1)%m;
                    Triangles.AddRange(new[]{a,a+m,b,b,a+m,b+m});
                }
            int top=Points.Count;
            foreach(var (at,way) in ring)
            {
                Points.Add((foot+new Vector3(at.x-way.x*bevel,tall,at.y-way.y*bevel))*.001f);
                Normals.Add(Vector3.up);
                Numbers.Add(new Vector2(0,finish));
            }
            for(int i=1;i+1<m;i++) Triangles.AddRange(new[]{top,top+i+1,top+i});
        }

        // Posts on one beam, each with a dark glass and two sprung contacts at the
        // height of a robot's tail. With the left one alone the beam ends past the cable.
        void Charger(params int[] posts)
        {
            const int gasket=0, cassette=2, core=5, screen=12;
            const float back=-960;
            float end=posts.Length>1?980:150;
            Body(new Vector3((end-980)/2,0,back),end+980,70,250,40,core);
            foreach(int s in posts)
            {
                var foot=new Vector3(s*660,60,back);
                Body(foot,460,430,170,46,cassette);
                Body(foot+new Vector3(0,430,0),380,16,120,30,gasket);
                // The front looks at the tail of the robot.
                float z=back+85;
                Bar(new Vector3(s*660-160,408,z+2),new Vector3(s*660+160,408,z+2),Vector3.up,92,9,screen);
                foreach(int c in new[]{-1,1})
                {
                    var at=new Vector3(s*660+c*105,262,z);
                    Bar(at,at+Vector3.forward*36,Vector3.right,86,62,gasket);
                    Bar(at+Vector3.forward*30,at+Vector3.forward*58,Vector3.right,58,26,Bolt);
                }
                foreach(int x in new[]{-1,1}) foreach(int y in new[]{0,1}) Head(new Vector3(s*660+x*200,130+y*300,z),Vector3.forward,7,5);
            }
            // The cable goes in at the back.
            Body(new Vector3(0,60,back),240,150,150,34,cassette);
            Bar(new Vector3(0,150,back-60),new Vector3(0,150,back-120),Vector3.right,56,56,gasket);
        }

        // For the wheel and the preview. The real one is drawn by RobotModel.
        void Robot()
        {
            const int belt=0, coat=3;
            foreach(int s in new[]{-1,1}) Body(new Vector3(s*365,0,0),190,330,1300,90,belt);
            Body(new Vector3(0,180,0),900,170,1240,60,coat);
            Body(new Vector3(0,350,0),540,160,1200,60,coat);
            Bar(new Vector3(-490,125,760),new Vector3(490,125,760),Vector3.up,190,40,coat);
            Body(new Vector3(0,510,385),250,90,250,110,Zinc);
            Bar(new Vector3(0,600,385),new Vector3(0,1000,300),Vector3.right,110,90,coat);
            Bar(new Vector3(0,1000,300),new Vector3(0,640,760),Vector3.right,90,80,coat);
        }

        // One plate, its face at zero, open below with a fold all round.
        void Slab()
        {
            const float half=747, thick=80;
            Bar(new Vector3(0,-6,-half),new Vector3(0,-6,half),Vector3.right,2*half,12,7);
            foreach(int s in new[]{-1,1})
            {
                Bar(new Vector3(s*(half-4),-6-thick/2,-half),new Vector3(s*(half-4),-6-thick/2,half),Vector3.up,thick-12,8,Zinc);
                Bar(new Vector3(-half,-6-thick/2,s*(half-4)),new Vector3(half,-6-thick/2,s*(half-4)),Vector3.up,thick-12,8,Zinc);
            }
            if(level==0) foreach(int x in new[]{-1,1}) foreach(int z in new[]{-1,1}) Head(new Vector3(x*(half-95),0,z*(half-95)),Vector3.up,24,4);
        }

        // A bar from one end to the other, so wide along the first way and so thick across it.
        // Near the eye its long edges are rolled, or they would catch no light.
        void Bar(Vector3 from,Vector3 to,Vector3 along,float wide,float thick,int finish=Zinc,bool ends=true)
        {
            var axis=(to-from).normalized;
            var u=(along-axis*Vector3.Dot(along,axis)).normalized;
            var v=Vector3.Cross(axis,u);
            float a=wide/2, b=thick/2, r=level==0 && Mathf.Min(wide,thick)>14?Mathf.Min(4,Mathf.Min(a,b)*.5f):0;
            var ring=r>0?new[]{new Vector2(a-r,b),new(a,b-r),new(a,r-b),new(a-r,-b),new(r-a,-b),new(-a,r-b),new(-a,b-r),new(r-a,b)}
                :new[]{new Vector2(a,b),new(a,-b),new(-a,-b),new(-a,b)};
            Vector3 At(Vector2 p) => u*p.x+v*p.y;
            for(int i=0;i<ring.Length;i++)
            {
                var p=ring[i];
                var q=ring[(i+1)%ring.Length];
                var side=q-p;
                Quad(from+At(p),from+At(q),to+At(q),to+At(p),(u*-side.y+v*side.x).normalized*(Vector2.Dot(new Vector2(-side.y,side.x),p+q)<0?-1:1),finish);
            }
            if(!ends) return;
            foreach(var (end,way) in new[]{(from,-axis),(to,axis)})
                for(int i=1;i+2<ring.Length;i+=2)
                    Quad(end+At(ring[0]),end+At(ring[i]),end+At(ring[i+1]),end+At(ring[i+2]),way,finish);
        }

        // Cold rolled channel, open towards Lips. From afar it is a bar.
        void Channel(Vector3 from,Vector3 to,Vector3 lips,float web,float flange)
        {
            var axis=(to-from).normalized;
            var across=Vector3.Cross(axis,lips).normalized;
            if(level==2) { Bar(from,to,across,web,flange); return; }
            const float sheet=5;
            Bar(from-lips*(flange-sheet)/2,to-lips*(flange-sheet)/2,across,web,sheet);
            foreach(int s in new[]{-1,1})
            {
                var edge=across*(s*(web-sheet)/2);
                Bar(from+edge,to+edge,lips,flange,sheet);
                // The lip that is turned in keeps the flange straight.
                if(level==0) Bar(from+edge-across*(s*9)+lips*(flange-sheet)/2,to+edge-across*(s*9)+lips*(flange-sheet)/2,across,18,sheet,Zinc,false);
            }
        }

        void Bolts(Vector3 middle,Vector3 out_,Vector3 right,Vector3 up,float w,float h)
        {
            if(level>0) return;
            foreach(int x in new[]{-1,1}) foreach(int y in new[]{-1,1}) Head(middle+right*(x*w)+up*(y*h),out_);
        }

        void Head(Vector3 at,Vector3 way,float r=9,float tall=8)
        {
            if(level>0) return;
            var u=Vector3.Cross(way,Mathf.Abs(way.y)>.9f?Vector3.right:Vector3.up).normalized;
            var v=Vector3.Cross(way,u);
            Vector3 Corner(int i) => at+(u*Mathf.Cos(i*Mathf.PI/3)+v*Mathf.Sin(i*Mathf.PI/3))*r;
            for(int i=0;i<6;i++)
            {
                Vector3 a=Corner(i), b=Corner(i+1);
                Quad(a,b,b+way*tall,a+way*tall,((a+b)/2-at).normalized,Bolt);
            }
            Quad(Corner(0)+way*tall,Corner(1)+way*tall,Corner(2)+way*tall,Corner(3)+way*tall,way,Bolt);
            Quad(Corner(3)+way*tall,Corner(4)+way*tall,Corner(5)+way*tall,Corner(0)+way*tall,way,Bolt);
        }

        // A flat strap between two plates that are bolted to the studs.
        void Strap(Vector2 from,Vector2 to,float z)
        {
            Vector3 a=new(from.x,from.y,z), b=new(to.x,to.y,z), way=Vector3.forward*Mathf.Sign(z);
            var across=Vector3.Cross((b-a).normalized,Vector3.forward);
            Bar(a,b,across,level==2?62:52,5);
            if(level==2) return;
            foreach(var end in new[]{a,b})
            {
                Plate(end,150,150,z);
                Bolts(end+way*7,way,Vector3.right,Vector3.up,46,46);
            }
        }

        void Plate(Vector3 at,float w,float h,float z) =>
            Bar(new Vector3(at.x,at.y-h/2,z),new Vector3(at.x,at.y+h/2,z),Vector3.right,w,9);

        void Upright(float x,int open,float low=52,float high=High-52,float flange=46) =>
            Channel(new Vector3(x,low,0),new Vector3(x,high,0),Vector3.right*open,88,flange);

        void Beam(float x0,float x1,float y,int open,float flange=44) =>
            Channel(new Vector3(x0,y,0),new Vector3(x1,y,0),Vector3.up*open,92,flange);

        // Head and foot tracks and the two studs beside the posts. The foot is left open where
        // somebody walks through.
        void Shell(float gap)
        {
            Beam(-1420,1420,High-24,-1);
            if(gap<=0) Beam(-1420,1420,26,1);
            else foreach(int s in new[]{-1,1}) Beam(s*1420,s*gap,26,1);
            Upright(-Post,1);
            Upright(Post,-1);
        }

        void Noggins(float y,float from,float to)
        {
            foreach(int s in new[]{-1,1})
                Channel(new Vector3(s*from,y,0),new Vector3(s*to,y,0),Vector3.down,80,40);
        }

        void Wall()
        {
            Shell(Stud+22);
            Upright(-Stud,-1);
            Upright(Stud,1);
            Noggins(1335,Stud+22,Post-22);
            foreach(int s in new[]{-1,1}) Strap(new Vector2(s*(Post-26),120),new Vector2(s*(Stud+26),High-120),-47);
        }

        void Window()
        {
            const float side=HomeShape.WindowHalf*1000+48;
            const float low=HomeShape.WindowLow*1000-23, high=HomeShape.WindowHigh*1000+23;
            Shell(0);
            foreach(int s in new[]{-1,1})
            {
                Upright(s*side,s);
                foreach(float x in new[]{Stud}) { Upright(s*x,-s,52,low-24,40); Upright(s*x,-s,high+24,High-52,40); }
                Strap(new Vector2(s*(Post-26),120),new Vector2(s*(Stud+26),low-70),-47);
            }
            // Sill and head are boxed, since they carry the glass.
            foreach(float y in new[]{low,high})
                Bar(new Vector3(-side-22,y,0),new Vector3(side+22,y,0),Vector3.forward,96,44);
            foreach(int s in new[]{-1,1}) foreach(float y in new[]{low,high})
            {
                if(level==2) continue;
                Plate(new Vector3(s*side,y,0),130,130,-48);
                Bolts(new Vector3(s*side,y,-52),Vector3.back,Vector3.right,Vector3.up,40,40);
            }
        }

        void Door()
        {
            const float side=548, head=2118;
            Shell(side+34);
            foreach(int s in new[]{-1,1})
            {
                Bar(new Vector3(s*side,8,0),new Vector3(s*side,High-50,0),Vector3.right,72,98);
                Upright(s*(side+Post)*.5f,-s,52,High-52,40);
                Noggins(900,side+36,Post-22);
                if(level==2) continue;
                Plate(new Vector3(s*side,head,0),170,150,-52);
                Bolts(new Vector3(s*side,head,-57),Vector3.back,Vector3.right,Vector3.up,56,46);
                Plate(new Vector3(s*side,90,0),150,130,-52);
                Bolts(new Vector3(s*side,90,-57),Vector3.back,Vector3.right,Vector3.up,46,36);
            }
            Bar(new Vector3(-side-30,head,0),new Vector3(side+30,head,0),Vector3.forward,102,92);
            Upright(0,1,head+46,High-52,40);
            // The rail that the leaves will hang from, and a sill that a boot misses.
            Bar(new Vector3(-1330,head+20,70),new Vector3(1330,head+20,70),Vector3.up,64,28);
            Bar(new Vector3(-side,5,0),new Vector3(side,5,0),Vector3.forward,150,9);
        }

        void Deck()
        {
            const float low=-226, top=-34;
            // Edge beams, joists every half metre and the grating that a boot stands on.
            foreach(int s in new[]{-1,1})
            {
                Channel(new Vector3(-1498,(low+top)/2,s*1464),new Vector3(1498,(low+top)/2,s*1464),Vector3.back*s,top-low,62);
                Channel(new Vector3(s*1464,(low+top)/2,-1432),new Vector3(s*1464,(low+top)/2,1432),Vector3.left*s,top-low,62);
            }
            for(int i=-2;i<=2;i++)
                Channel(new Vector3(i*480,-118,-1432),new Vector3(i*480,-118,1432),i<0?Vector3.right:Vector3.left,168,52);
            foreach(int s in new[]{-1,1})
                if(level<2) Bar(new Vector3(-1432,-196,s*620),new Vector3(1432,-196,s*620),Vector3.forward,50,5);
            // The bars grow wider and deeper as they grow fewer, so from afar the floor keeps
            // its tone and lets the sky through at the same slant.
            int count=level==0?38:level==1?19:8;
            float pitch=2980f/count, wide=pitch*.24f, tall=pitch*.38f;
            for(int i=0;i<count;i++)
            {
                float z=-1490+pitch*(i+.5f);
                Bar(new Vector3(-1490,-2-tall/2,z),new Vector3(1490,-2-tall/2,z),Vector3.forward,wide,tall,Zinc,false);
            }
            if(level<2)
                for(int i=0;i<=12;i++)
                {
                    float x=-1488+i*248;
                    Bar(new Vector3(x,-15.5f,-1490),new Vector3(x,-15.5f,1490),Vector3.right,i%12==0?14:8,28,Zinc,false);
                }
            foreach(int x in new[]{-1,1}) foreach(int z in new[]{-1,1})
                Bar(new Vector3(x*1400,low-60,z*1400),new Vector3(x*1400,low+6,z*1400),Vector3.right,130,130);
        }

        void Roof()
        {
            const float low=-190, top=-14;
            foreach(int s in new[]{-1,1})
            {
                Channel(new Vector3(-1498,(low+top)/2,s*1466),new Vector3(1498,(low+top)/2,s*1466),Vector3.back*s,top-low,58);
                Channel(new Vector3(s*1466,(low+top)/2,-1436),new Vector3(s*1466,(low+top)/2,1436),Vector3.left*s,top-low,58);
            }
            for(int i=-1;i<=1;i++)
                Channel(new Vector3(-1436,-78,i*730),new Vector3(1436,-78,i*730),i<0?Vector3.forward:Vector3.back,120,50);
            // Wind ties from corner to corner, tightened in the middle.
            foreach(int s in new[]{-1,1})
                Bar(new Vector3(-1420,-158-4*s,-1420*s),new Vector3(1420,-158-4*s,1420*s),Vector3.up,level==2?22:14,level==2?22:14,Bolt,false);
            if(level==2) return;
            Bar(new Vector3(0,-176,0),new Vector3(0,-140,0),Vector3.right,130,130);
            foreach(int x in new[]{-1,1}) foreach(int z in new[]{-1,1})
            {
                Bar(new Vector3(x*1372,-184,z*1372),new Vector3(x*1372,-174,z*1372),Vector3.right,180,180);
                Head(new Vector3(x*1372,-184,z*1372),Vector3.down,14,14);
            }
            for(int i=-1;i<=1;i++) foreach(int s in new[]{-1,1})
                Bolts(new Vector3(s*1390,-15,i*730),Vector3.up,Vector3.right,Vector3.forward,22,16);
        }

        // The edge of a framed floor where no neighbour stands. Its open side looks in.
        void Rim()
        {
            Channel(new Vector3(-1500,-128,-22),new Vector3(1500,-128,-22),Vector3.forward,244,58);
            if(level>0) return;
            for(int i=-3;i<=3;i++) foreach(int y in new[]{-1,1}) Head(new Vector3(i*430,-128+y*70,-51),Vector3.back,10,8);
        }
    }
}
