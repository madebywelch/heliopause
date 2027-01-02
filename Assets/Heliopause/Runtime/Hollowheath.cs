using System;
using System.Collections.Generic;
using UnityEngine;
using static UnityEngine.Mathf;

namespace Heliopause
{
    // A shrub that is grown, not drawn. Every rooted shoot spreads to free soil beside it,
    // ages and dies, and the soil under it rests before the living edge can creep back.
    // Carteni et al. 2012 (doi 10.1016/j.jtbi.2012.08.008) get the rings of clonal plants from
    // that tired soil. Vasek 1980 describes creosote clones that spread unevenly, break into
    // segments and rot in the middle, but at .7 to .8 mm a year. The pace here is that of a
    // creeping heather and an assumption: at most 3 cm a year in any direction.
    internal static class Hollowheath
    {
        internal struct Shoot
        {
            public Vector2 Root, Out; // Out points from its neighbours to the open side
            public float Years, Left; // since it rooted, until it dies. Dead ones have less than none left
            public float Chance;
            public bool Alive => Left>0;
            public float Height => (.05f+.37f*(1-Exp(-Years/10)))*(.80f+.38f*Chance);
        }

        // What passed over a shoot, from FloraHarm. Way is the heading it lies along, east and north.
        internal struct Hurt
        {
            public Vector2 Way;
            public float Lie, Hinge, Dead, Lost;

            internal readonly bool Any => Lie>0 || Dead>0 || Lost>0;

            internal readonly bool Near(in Hurt other) =>
                Abs(Lie-other.Lie)<.05f && Abs(Dead-other.Dead)<.04f && Abs(Lost-other.Lost)<.05f &&
                Dead>0==other.Dead>0 && Abs(Hinge-other.Hinge)<.01f && (Lie<.2f || Vector2.Dot(Way,other.Way)>.8f);
        }

        internal const float Reach=.03f; // metres a year
        const double Spacing=.10;
        // Plants whose outline stays uneven at every age. From above none looks like a letter.
        internal static readonly int[] Seeds={7,4,16,23,11,10};

        static double Hash(int x,int y,int salt)
        {
            unchecked
            {
                uint h=(uint)(x*73856093^y*19349663^salt*83492791);
                h=(h^(h>>16))*0x45d9f3b;
                h=(h^(h>>16))*0x45d9f3b;
                return ((h^(h>>16))&0xffffff)/16777216.0;
            }
        }

        static double Noise((double x,double y) p,double cell,int salt)
        {
            double x=(p.x+50)/cell, y=(p.y+50)/cell;
            int i=(int)Math.Floor(x), j=(int)Math.Floor(y);
            double u=x-i, v=y-j;
            u*=u*(3-2*u);
            v*=v*(3-2*v);
            double a=Hash(i,j,salt)*(1-u)+Hash(i+1,j,salt)*u;
            double b=Hash(i,j+1,salt)*(1-u)+Hash(i+1,j+1,salt)*u;
            return a*(1-v)+b*v;
        }

        // The state of one plant at an age. The same seed is the same plant all its life.
        // Its faster side, downhill or in the lee, is +x.
        internal static List<Shoot> Grow(int seed,float age)
        {
            int salt=seed*16;
            const int none=int.MinValue;
            double lean=Hash(1,2,salt)*6.283, dx=Math.Cos(lean), dy=Math.Sin(lean);
            (double x,double y) Site(int i,int j) => (
                (i+.5*(j&1)+.6*(Hash(i,j,salt+1)-.5))*Spacing,
                (j*.866+.6*(Hash(i,j,salt+2)-.5))*Spacing);
            var born=new Dictionary<(int,int),double>();
            var dies=new Dictionary<(int,int),double>();
            var events=new SortedSet<(double when,int i,int j,int fromI,int fromJ)> { (0,0,0,none,0) };
            // A few of its own seedlings come up beside it and later grow into it.
            for(int n=0;n<4;n++)
            {
                int i=(int)Math.Floor((Hash(n,4,salt)-.5)*17+.5), j=(int)Math.Floor((Hash(n,5,salt)-.5)*17+.5);
                var (x,y)=Site(i,j);
                events.Add((Math.Max(10+30*Hash(n,3,salt),36*Math.Sqrt(x*x+y*y)),i,j,none,0));
            }
            while(events.Count>0)
            {
                var next=events.Min;
                events.Remove(next);
                var (now,i,j,fromI,fromJ)=next;
                if(now>age) break;
                var key=(i,j);
                bool seedling=fromI==none;
                if(!seedling && dies[(fromI,fromJ)]<now || seedling && born.ContainsKey(key)) continue;
                var p=Site(i,j);
                if(dies.TryGetValue(key,out double died))
                {
                    if(now<died) continue;
                    double rest=Noise(p,.8,salt+6), free=died+6+14*Hash(i,j,salt+7)+50*rest*rest;
                    if(now<free)
                    {
                        events.Add((free,i,j,fromI,fromJ));
                        continue;
                    }
                }
                double soil=Math.Clamp((.65*Noise(p,.75,salt+3)+.35*Noise(p,.28,salt+4)-.33)/.30,0,1);
                if(!seedling && soil<=0) continue; // a stone or poor ground
                born[key]=now;
                dies[key]=now+8+95*Math.Pow(Noise(p,.7,salt+5),2.2)+9*Hash(i,j,salt+8);
                for(int b=-2;b<=2;b++)
                for(int a=-2;a<=2;a++)
                {
                    if(a==0 && b==0) continue;
                    var q=Site(i+a,j+b);
                    double ex=q.x-p.x, ey=q.y-p.y, far=Math.Sqrt(ex*ex+ey*ey);
                    if(far>1.75*Spacing) continue;
                    double pace=Reach*(.72+.28*(ex*dx+ey*dy)/far)*(.42+.58*soil);
                    events.Add((now+far/pace,i+a,j+b,i,j));
                }
            }

            var shoots=new List<Shoot>(born.Count);
            foreach(var (key,when) in born)
            {
                var (i,j)=key;
                var p=Site(i,j);
                var open=Vector2.zero;
                for(int b=-2;b<=2;b++)
                for(int a=-2;a<=2;a++)
                {
                    var near=(i+a,j+b);
                    if(near==key || !dies.TryGetValue(near,out double end) || end<=age) continue;
                    var q=Site(i+a,j+b);
                    open+=new Vector2((float)(p.x-q.x),(float)(p.y-q.y));
                }
                Vector2 Turn(double x,double y) => new((float)(x*dx+y*dy),(float)(y*dx-x*dy));
                shoots.Add(new Shoot {
                    Root=Turn(p.x,p.y), Out=Vector2.ClampMagnitude(Turn(open.x,open.y)*1.6f,1),
                    Years=(float)(age-when), Left=(float)(dies[key]-age), Chance=(float)Hash(i,j,salt+9)
                });
            }
            return shoots;
        }

        static readonly Color Wine=new(.30f,.145f,.18f), Rust=new(.39f,.205f,.235f), Olive=new(.32f,.31f,.18f),
            Bell=new(.82f,.68f,.62f), Bark=new(.27f,.20f,.16f), Dry=new(.40f,.30f,.21f), Grey=new(.60f,.55f,.48f), Soil=new(.10f,.118f,.125f); // as dark as the bare earth of the heath once the light is on it

        // How far the leaves unroll, 0 shut to 1 open. They want water in the air, light to work
        // with and no frost. Many leaves of dry open places roll as they lose water and flatten
        // when they are full again. The thresholds are chosen, not measured.
        internal static float Opening(float damp,float light,float celsius) =>
            SmoothStep(0,1,InverseLerp(.52f,.80f,damp))*SmoothStep(0,1,InverseLerp(.02f,.20f,light))*SmoothStep(0,1,InverseLerp(-1,3,celsius));

        // Share of the water that the air could hold. A clear night cools until dew falls, so the
        // coldest hour tells how much there is (Allen et al. 1998, FAO paper 56, equation 48) and
        // the warmth of the day how far that goes. Cloud and rain bring more.
        internal static float Damp(float celsius,float coldest,float rain,float cover)
        {
            static float Full(float t) => Exp(17.27f*t/(t+237.3f));
            float dry=1-Clamp01(Full(coldest)/Full(celsius));
            return 1-dry*(1-.3f*Clamp01(cover))*Exp(-6*Max(0,rain));
        }

        // Of the sun straight above. Thick cloud lets a quarter through.
        internal static float Light(float sun,float cover) => Max(0,sun)*(1-.75f*Clamp01(cover));

        internal static Mesh Build(int seed,float age,int detail=0,Func<float,float,float> ground=null)
        {
            var body=new Body();
            body.Add(seed,age,Grow(seed,age),detail,ground);
            return body.Finish();
        }

        // Workers fill it with one plant or a whole group, the main thread makes the mesh.
        internal sealed class Body
        {
            readonly List<Vector3> points=new(), normals=new();
            readonly List<Color32> colors=new();
            readonly List<Vector4> blades=new(), joints=new(), crowns=new();
            // Where a point goes when the leaves open, and in w how green it turns. See Unfurl in Flora.shader.
            readonly List<Vector4> folds=new();
            readonly List<int> faces=new();

            // Detail 0 is for the feet, 1 from about six metres, 2 for low flight. Ground gives the
            // height of the soil at x and z beside the plant, an old one is too wide for a flat foot.
            // The plant stands at a place in the mesh and its faster side looks downhill.
            internal void Add(int seed,float age,List<Shoot> shoots,int detail,Func<float,float,float> ground=null,
                Vector2 place=default,Vector2? downhill=null,Func<Vector2,Hurt> harm=null)
            {
                var fall=downhill??Vector2.right;
                Vector3 Turn(Vector3 p) => new(p.x*fall.x-p.z*fall.y,p.y,p.x*fall.y+p.z*fall.x);
                var random=new System.Random(seed*131+(int)age);
                float Draw(float from,float to) => from+(to-from)*(float)random.NextDouble();
                float Level(Vector2 p) => ground==null ? 0 : ground(p.x,p.y);
                Vector3 Foot(Vector2 p) => new(p.x,Level(p),p.y);
                float phase=0;
                // Lay a finished shoot down as Fold does in Flora.shader: from the soil, or from the break
                // when a stub is left. What rots or grows back shrinks into its foot.
                void Fell(int first,Vector2 root,in Hurt h)
                {
                    var middle=new Vector3(place.x,0,place.y);
                    float Under(Vector3 p)
                    {
                        p-=middle;
                        return Level(new Vector2(p.x*fall.x+p.z*fall.y,p.z*fall.x-p.x*fall.y));
                    }
                    var foot=Turn(Foot(root))+middle;
                    // A few shoots of a living plant slip out from under the tread.
                    float lie=h.Lie*(h.Dead>0 ? 1 : .5f+.5f*SmoothStep(0,1,phase/.24f)), fan=(phase-.5f)*.8f;
                    var way=new Vector3(h.Way.x*Cos(fan)+h.Way.y*Sin(fan),0,h.Way.y*Cos(fan)-h.Way.x*Sin(fan));
                    var axis=Vector3.Cross(Vector3.up,way);
                    float mat=.010f+.020f*phase, dry=Clamp01(3*h.Dead);
                    for(int i=first;i<points.Count;i++)
                    {
                        var p=points[i];
                        float height=(p.y-Under(p))*(1-h.Lost), over=height-h.Hinge;
                        var flat=new Vector3(p.x-foot.x,0,p.z-foot.z)*(1-h.Lost);
                        if(over>0 && lie>0)
                        {
                            float turn=lie*Lerp(1.46f,2.02f,4*h.Hinge)*SmoothStep(0,1,over/(.05f+.05f*h.Hinge));
                            float along=Vector3.Dot(flat,way), low=mat+.05f*Clamp01(flat.magnitude);
                            float level=h.Hinge*Lerp(1,.94f,lie)+over*Cos(turn)-along*Sin(turn);
                            level=Lerp(level,low+Lerp(.14f,.30f,8*h.Hinge)*Max(0,level-low),lie*lie);
                            height=Max(level,Lerp(-1,low,SmoothStep(0,1,(lie-.2f)/.55f)));
                            flat+=way*(along*Cos(turn)+over*Sin(turn)-along);
                            // The normals of the leaves stand for the whole cushion, so they turn less.
                            normals[i]=Quaternion.AngleAxis(.35f*turn*Rad2Deg,axis)*normals[i];
                        }
                        p=foot+flat;
                        p.y=Under(p)+height;
                        points[i]=p;
                        Vector4 fold=folds[i];
                        folds[i]=new Vector4(fold.x*(1-lie),fold.y*(1-lie),fold.z*(1-lie),fold.w)*(1-dry);
                        if(dry<=0) continue;
                        Color old=colors[i], brown=Dry*(.55f+1.1f*old.grayscale);
                        brown.a=old.a;
                        colors[i]=Color.Lerp(old,brown,dry);
                    }
                }
                int Point(Vector3 p,Vector3 normal,Color color,bool leaf,float shelter,float flex,Vector3 open=default,float green=0)
                {
                    points.Add(Turn(p)+new Vector3(place.x,0,place.y));
                    normals.Add(Turn(normal));
                    color.a=leaf?1:0;
                    colors.Add(color);
                    blades.Add(new Vector4(0,.5f,flex,100));
                    joints.Add(new Vector4(0,0,phase,2));
                    crowns.Add(new Vector4(shelter,0,0,1));
                    open=Turn(open);
                    folds.Add(new Vector4(open.x,open.y,open.z,green));
                    return points.Count-1;
                }
                void Face(int a,int b,int c) { faces.Add(a); faces.Add(b); faces.Add(c); }
                void Twig(Vector3 from,Vector3 to,float width,Color color,float flex)
                {
                    var side=Vector3.Cross(to-from,new Vector3(Draw(-1,1),.2f,Draw(-1,1))).normalized;
                    for(int k=0;k<2;k++)
                    {
                        var face=Vector3.Cross(side,to-from).normalized;
                        if(face.y<0) face=-face;
                        Face(Point(from-side*width,face,color*.75f,false,.45f,0),Point(from+side*width,face,color*.75f,false,.45f,0),
                            Point(to,face,color,false,0,flex));
                        side=face;
                    }
                }
                // A closed body of old leaves. Near the eye it fills the shade between the twigs.
                void Mound(Vector2 at,Vector2 way,float radius,float height,Color color,float shade,float green=1)
                {
                    float turn=Draw(0,6.28f);
                    var foot=Foot(at);
                    int top=Point(foot+new Vector3(way.x*.3f*height,height,way.y*.3f*height),
                        new Vector3(way.x*.4f,1,way.y*.4f).normalized,color,true,0,0,default,green);
                    for(int k=0;k<5;k++)
                    {
                        float a=turn+k*1.2566f, wide=radius*Draw(.82f,1.2f);
                        var round=new Vector2(Cos(a),Sin(a));
                        Point(Foot(at+round*wide)+Vector3.up*-.015f,new Vector3(round.x,.65f,round.y).normalized,color*shade,true,.5f,0,default,green);
                    }
                    for(int k=0;k<5;k++) Face(top,top+1+(k+1)%5,top+1+k);
                }
                void Litter(Vector2 at,float radius,float chance)
                {
                    int first=points.Count;
                    float turn=Draw(0,6.28f);
                    for(int k=0;k<6;k++)
                    {
                        float a=turn-k*1.0472f;
                        var p=Foot(at+new Vector2(Cos(a),Sin(a))*(radius*Draw(.75f,1.15f)));
                        Point(p+Vector3.up*(.006f+.012f*chance),Vector3.up,Soil*(.97f+.06f*chance),false,.1f,0);
                    }
                    for(int k=1;k<5;k++) Face(first,first+k,first+k+1);
                }

                if(detail==2)
                {
                    // One body for every quarter metre square, as wide as what lives in it.
                    var cells=new Dictionary<(int,int,bool),(Vector2 at,Vector2 way,float height,float chance,float dead,float lost,int count)>();
                    foreach(var s in shoots)
                    {
                        var key=(FloorToInt(s.Root.x*4),FloorToInt(s.Root.y*4),s.Alive);
                        cells.TryGetValue(key,out var c);
                        var h=harm?.Invoke(s.Root)??default;
                        cells[key]=(c.at+s.Root,c.way+s.Out,c.height+s.Height*(1-.8f*h.Lie)*(1-h.Lost),c.chance+s.Chance,
                            c.dead+Clamp01(3*h.Dead),c.lost+h.Lost,c.count+1);
                    }
                    foreach(var (key,c) in cells)
                    {
                        float n=c.count, radius=.075f*Sqrt(n)+.02f;
                        if(key.Item3) Mound(c.at/n,c.way/n,radius,.88f*c.height/n,
                            Color.Lerp(Color.Lerp(Color.Lerp(Wine,Rust,.42f*Draw(.4f,1.6f)),Dry,c.dead/n)*.70f,Soil,c.lost/n),.80f,(1-c.dead/n)*(1-c.lost/n));
                        else Litter(c.at/n,radius*1.15f,c.chance/n);
                    }
                }
                else foreach(var s in shoots)
                {
                    phase=s.Chance;
                    // Its own chances, so what breaks one shoot never moves another.
                    random=new System.Random(unchecked(seed*131+(int)age+(int)(s.Chance*16777216)));
                    var hurt=harm?.Invoke(s.Root)??default;
                    if(!s.Alive || hurt.Lost>.85f)
                    {
                        Litter(s.Root,.095f,s.Chance);
                        if(s.Alive) continue;
                        // Dead wood stands for some years, then it lies about.
                        float gone=-s.Left;
                        if(gone>30 || s.Chance>(detail==0 ? .75f : .25f)) continue;
                        for(int k=0;k<(detail==0 ? 4 : 2);k++)
                        {
                            float a=Draw(0,6.28f), rise=Lerp(.26f,.03f,gone/30)*Draw(.5f,1.2f), run=Draw(.06f,.19f);
                            var from=Foot(s.Root)+Vector3.up*-.01f;
                            Twig(from,from+new Vector3(Cos(a)*run,rise+.02f,Sin(a)*run),detail==0 ? .0045f : .006f,Grey*Draw(.7f,1.1f),0);
                        }
                        continue;
                    }
                    // In its last years a shoot sprawls and loses leaves.
                    float worn=1-Clamp01(s.Left/7), height=s.Height*(1-.25f*worn), young=Exp(-s.Years/5);
                    var root=Foot(s.Root);
                    int first=points.Count;
                    Mound(s.Root,s.Out,(detail==0 ? .082f : .095f)*(1-.35f*worn),height*(detail==0 ? .38f : .70f),Wine*(detail==0 ? .50f : .68f),.60f);
                    // One leader above two successively lower pairs of side branches.
                    // From further away the mound carries the sides and only the leader needs leaves.
                    int twigs=detail==0 ? 5 : 1;
                    float size=Min(.058f,height*.28f)*(detail==0 ? 1 : 1.45f);
                    for(int k=0;k<twigs;k++)
                    {
                        int step=(k+1)/2, pairs=4-step;
                        float a=s.Chance*40+step*1.45f+(k%2)*PI;
                        float wide=step*(.012f+.058f*height)*(1+.5f*worn);
                        var away=new Vector3(Cos(a)*wide+s.Out.x*height*.34f,0,Sin(a)*wide+s.Out.y*height*.34f);
                        float rise=step==0 ? .93f : .93f-.19f*step+Draw(-.035f,.035f);
                        var top=root+away+Vector3.up*(height*rise);
                        var from=root+away*.15f+Vector3.up*(height*.05f);
                        var axis=(top-from).normalized;
                        Twig(from,top,detail==0 ? .004f : .006f,Bark,.016f);
                        for(int l=0;l<pairs;l++)
                        {
                            float t=1-(pairs-1-l)*.13f/rise;
                            var at=Vector3.Lerp(from,top,t);
                            float spin=a+l*PI*.5f;
                            var across=new Vector3(Cos(spin),0,Sin(spin));
                            for(int sign=-1;sign<=1;sign+=2)
                            {
                                if(Draw(0,1)<Max(.62f*worn,Min(.9f,1.5f*hurt.Dead))) continue;
                                var round=across*sign;
                                float length=size*Draw(.88f,1.12f);
                                var blade=(round*.72f+axis*.75f)*length;
                                var side=Vector3.Cross(axis,round).normalized*(.27f*length);
                                var normal=(round*.45f+Vector3.up*.9f+new Vector3(s.Out.x,0,s.Out.y)*.3f).normalized;
                                var color=Draw(0,1)<.12f+.40f*young+.10f*t ? Olive : Color.Lerp(Wine,Rust,Draw(0,.55f)+.45f*t);
                                color*=(detail==0 ? 1 : .88f)*(.76f+.30f*t);
                                float shelter=.32f*(1-t), flex=.016f*t;
                                var open=(round*.36f-axis*.30f)*length;
                                int tip=Point(at+blade,normal,color*1.2f,true,shelter,flex,open,1);
                                if(detail>0)
                                {
                                    Face(Point(at-side,normal,color,true,shelter,flex,-.8f*side,1),
                                        Point(at+side,normal,color,true,shelter,flex,.8f*side,1),tip);
                                    continue;
                                }
                                // The margins curl below the ridge. In damp air both lift and spread flat.
                                var curl=(axis-round)*(.09f*length);
                                var middle=at+blade*.56f-curl;
                                var lift=open*.56f+curl;
                                int foot=Point(at,normal,color*.72f,true,shelter,flex,default,1);
                                int left=Point(middle-side,normal,color*.85f,true,shelter,flex,lift-.8f*side,1);
                                int right=Point(middle+side,normal,color,true,shelter,flex,lift+.8f*side,1);
                                Face(foot,right,tip);
                                Face(foot,tip,left);
                            }
                        }
                        if(detail>0 || s.Years<6 || Draw(0,1)>.24f*(1-worn)) continue;
                        for(int b=0;b<2;b++)
                        {
                            // Pale bells hang under the tip.
                            float turn=Draw(0,6.28f);
                            var hang=top+new Vector3(Cos(turn),0,Sin(turn))*.012f-Vector3.up*(.012f+.016f*b);
                            int neck=Point(hang,Vector3.up,Bell*.86f,true,0,.016f);
                            for(int q=0;q<3;q++)
                            {
                                var rim=new Vector3(Cos(turn+q*2.0944f),0,Sin(turn+q*2.0944f));
                                Point(hang+rim*.0062f-Vector3.up*.015f,(rim+Vector3.up*.4f).normalized,Bell,true,0,.016f);
                            }
                            for(int q=0;q<3;q++) Face(neck,neck+1+(q+1)%3,neck+1+q);
                        }
                    }
                    if(hurt.Any) Fell(first,s.Root,hurt);
                }
            }

            internal Mesh Finish()
            {
                var mesh=new Mesh { name="Hollowheath",hideFlags=HideFlags.DontSave,
                    indexFormat=points.Count>65535 ? UnityEngine.Rendering.IndexFormat.UInt32 : UnityEngine.Rendering.IndexFormat.UInt16 };
                mesh.SetVertices(points);
                mesh.SetNormals(normals);
                mesh.SetColors(colors);
                mesh.SetUVs(0,blades);
                mesh.SetUVs(1,joints);
                mesh.SetUVs(2,folds);
                mesh.SetUVs(3,crowns);
                mesh.SetTriangles(faces,0);
                return mesh;
            }
        }
    }
}
