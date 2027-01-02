using System;
using UnityEngine;
using UnityEngine.Rendering;
using static Heliopause.OceanWorld;

namespace Heliopause
{
    // Plants that pull themselves into the ground. A shoot that hides folds its
    // leaves together, slides down a tube of its own and shuts a lid over itself.
    // Tube and lid stay, so the place can be found while nothing stands there.
    // It hides from the sun or from the dark by the clock of its place, and from
    // whatever makes the ground shake.
    //
    // Nothing runs for a hidden plant. Its pose follows from three moments: when it
    // felt something, until when it stays down, and what the sun does.
    public sealed partial class FloraField
    {
        // Brook Lantern Mats of Vesper. Their leaves are soft and full of water, and
        // a night is 55 hours long. Contractile roots take them in at dusk.
        internal static bool Hides(in FloraLineage line) => line.World==0 && line.Species==2 && line.Variant==2;

        static class Shy
        {
            internal const float Dive=.85f, Climb=14;   // Seconds after a fright
            internal const float Dusk=50, Dawn=90;      // Seconds by the clock
            const float Speed=16;                       // Metres a second that a shudder runs

            internal static float Roll(uint site) => (site*2654435769u>>8)*(1f/16777216);

            // 0 stands in full, 1 is under its lid.
            internal static float Hidden(in Specimen plant,in SunClock sun,double now)
            {
                float roll=Roll(plant.lineageSite);
                float away=sun.Length>0?sun.Away(now,240+1500*roll,300+1800*(1-roll),Dusk,Dawn):0;
                return Math.Max(away,Fright(in plant,now));
            }

            static float Fright(in Specimen plant,double now) => now<plant.until
                ? SunClock.Ease((now-plant.felt)/Dive) : 1-SunClock.Ease((now-plant.until)/Climb);

            internal static void Startle(ref Specimen plant,double now,float distance,bool digging)
            {
                float roll=Roll(plant.lineageSite^0x51ed270bu), hold=digging?200+200*roll:22+45*roll;
                if(now>=plant.until)
                {
                    // One that is still on its way up turns round where it is.
                    float down=Fright(in plant,now);
                    plant.felt=down>0?now-Dive*SunClock.Unease(down):now+distance/Speed;
                }
                plant.until=Math.Max(plant.until,now+hold);
            }

            // How the body goes: together first, then down, and the lid last.
            internal static void Pose(float hidden,out float fold,out float tall,out float sink)
            {
                float shut=SunClock.Ease(hidden/.55f);
                fold=1-.86f*shut;
                tall=1+.10f*shut;
                sink=.66f*SunClock.Ease((hidden-.22f)/.62f);
            }
            internal static float Lid(float hidden) => SunClock.Ease((hidden-.74f)/.26f);
        }

        SunClock sun;
        double sunEast=double.NaN;
        int felt;

        // The edge of light needs a minute for two kilometres. One clock does for
        // everything that can be seen from here.
        void Keep(double now)
        {
            if(!sun.Stale(now) && Math.Abs(sunEast-east)+Math.Abs(sunNorth-north)<2000) return;
            sun=SunClock.At(east,north,0,now);
            (sunEast,sunNorth)=(east,north);
        }
        double sunNorth;

        void Shudder(double now)
        {
            while(Tremor.Next(ref felt,out var beat))
            {
                var layer=layers[2];
                int side=layer.side;
                for(int j=(int)Math.Floor((beat.North-beat.Reach)/side);j<=(int)Math.Floor((beat.North+beat.Reach)/side);j++)
                for(int i=(int)Math.Floor((beat.East-beat.Reach)/side);i<=(int)Math.Floor((beat.East+beat.Reach)/side);i++)
                {
                    var patch=layer.At(i,j);
                    if(patch.x!=i || patch.z!=j) continue;
                    float u=(float)(beat.East-i*(double)side),v=(float)(beat.North-j*(double)side);
                    var plants=patch.plants;
                    for(int k=0;k<patch.count;k++)
                    {
                        ref var plant=ref plants[k];
                        if(!plant.shy) continue;
                        float x=plant.root.x-u,z=plant.root.z-v,far=x*x+z*z;
                        // Some feel a step sooner than others.
                        float reach=beat.Reach*(.8f+.4f*Shy.Roll(plant.lineageSite));
                        if(far<reach*reach) Shy.Startle(ref plant,now,Mathf.Sqrt(far),beat.Digging);
                    }
                }
            }
        }

        // --- What stays: the mouth and its lid ---

        const float Doors=26;
        const int DoorLimit=400;
        Mesh collar,valve;
        Material earth,horn;
        readonly Matrix4x4[] collars=new Matrix4x4[DoorLimit],valves=new Matrix4x4[DoorLimit];
        // The lid turns about its rim.
        static readonly Matrix4x4 hinge=Matrix4x4.Translate(new Vector3(0,0,.047f));
        internal int Openings { get; private set; }
        internal int Closed { get; private set; }

        // The collar and hinged lid use the burrow material, so they miss the
        // hull clip on the leaves. Keep the whole ring out of Swift's cabin.
        bool InsideSwift(Vector3 aboard,float scale)
        {
            if(!game.Local.InGround || game.Hull!=ShipType.Swift || aboard.sqrMagnitude>100) return false;
            float radius=.14f*scale; // .125 m rim, including roughness and growth
            return (aboard-game.Hull.Walls.Inside(aboard)).sqrMagnitude<=radius*radius;
        }

        void Mouths(Vector3 camera,Quaternion inverse,double now)
        {
            Openings=Closed=0;
            if(shut) return;
            var layer=layers[2];
            foreach(var patch in layer.patches)
            {
                if(patch.count==0 || !patch.shy) continue;
                var offset=new Vector3((float)(patch.x*(double)layer.side-east),-height,(float)(patch.z*(double)layer.side-north));
                float x=camera.x-offset.x,z=camera.z-offset.z;
                x-=Mathf.Clamp(x,0,layer.side);
                z-=Mathf.Clamp(z,0,layer.side);
                if(x*x+z*z>=Doors*Doors) continue;
                var plants=patch.plants;
                for(int i=0;i<patch.count && Openings<DoorLimit;i++)
                {
                    ref readonly var plant=ref plants[i];
                    if(!plant.shy) continue;
                    var p=new Vector3(plant.root.x,plant.ground,plant.root.z)+offset;
                    var delta=p-camera;
                    float square=delta.sqrMagnitude;
                    if(square>=Doors*Doors || view.cone!=Vector3.zero && !view.Visible(delta,square,.3f,4)) continue;
                    var aboard=inverse*p;
                    if(InsideSwift(aboard,plant.adultScale)) continue;
                    // The last metres of the ring grow out of the ground instead of popping.
                    float size=plant.adultScale*1.05f*(1-Blend(.8f,1,Mathf.Sqrt(square)/Doors));
                    float closed=Shy.Lid(Shy.Hidden(in plant,in sun,now));
                    var stand=Matrix4x4.TRS(aboard,inverse*plant.rotation,Vector3.one*size);
                    collars[Openings]=stand;
                    valves[Openings++]=stand*Matrix4x4.TRS(new Vector3(0,.017f,-.047f),Quaternion.AngleAxis(-112*(1-closed),Vector3.right),Vector3.one)*hinge;
                    if(closed>.5f) Closed++;
                }
            }
            if(Openings==0 || !SystemInfo.supportsInstancing) return;
            if(!collar)
            {
                collar=Burrows.Ring();
                valve=Burrows.Valve();
                var shader=Resources.Load<Shader>("Burrow");
                earth=new Material(shader){enableInstancing=true,hideFlags=HideFlags.HideAndDontSave};
                horn=new Material(shader){enableInstancing=true,hideFlags=HideFlags.HideAndDontSave};
                earth.SetVector("_Soil",Loam);
                // Loose soil has 22 mm of relief, enough to bury the curve of
                // the lid in shadow. Keep finer grain on the lip and smooth horn.
                earth.SetFloat("_BurrowHeight",.004f);
                horn.SetFloat("_BurrowHeight",.0008f);
                horn.SetVector("_Soil",new Vector4(.46f,.155f,.036f,1));
            }
            var draw=new RenderParams(earth){layer=Scenery,receiveShadows=true,shadowCastingMode=ShadowCastingMode.Off,lightProbeUsage=LightProbeUsage.Off,
                worldBounds=new Bounds(inverse*camera,Vector3.one*(2*Doors+4))};
            Graphics.RenderMeshInstanced(draw,collar,0,collars,Openings);
            draw.material=horn;
            Graphics.RenderMeshInstanced(draw,valve,0,valves,Openings);
        }

        // What somebody finds who looks at the ground at one point.
        internal bool Opening(double e,double n,out string name,out bool closed)
        {
            (name,closed)=(null,false);
            if(!Foraging) return false;
            var layer=layers[2];
            var patch=layer.At((int)Math.Floor(e/layer.side),(int)Math.Floor(n/layer.side));
            if(patch.count==0 || patch.x!=(int)Math.Floor(e/layer.side) || patch.z!=(int)Math.Floor(n/layer.side)) return false;
            float u=(float)(e-patch.x*(double)layer.side),v=(float)(n-patch.z*(double)layer.side);
            foreach(ref readonly var plant in patch.plants[..patch.count])
            {
                if(!plant.shy || (plant.root.x-u)*(plant.root.x-u)+(plant.root.z-v)*(plant.root.z-v)>.13f*.13f) continue;
                var p=new Vector3((float)(e-east)+plant.root.x-u,plant.ground-height,(float)(n-north)+plant.root.z-v);
                if(InsideSwift(Quaternion.Inverse(game.Rotation)*p,plant.adultScale)) continue;
                name=lines[plant.line].Name;
                closed=Shy.Hidden(in plant,in sun,game.EcologyTime)>.6f;
                return true;
            }
            return false;
        }

        void ForgetDoors()
        {
            if(collar) Destroy(collar);
            if(valve) Destroy(valve);
            if(earth) Destroy(earth);
            if(horn) Destroy(horn);
        }
    }

    // Meshes for things that live in holes, drawn with the Burrow shader. In the
    // colours red is how far inside the dark mouth a point lies, and green how near
    // to the edge, where the earth breaks up into crumbs.
    internal static class Burrows
    {
        internal static Mesh Lathe(string name,float[] radii,float[] rise,Func<int,float,Color> paint,int sides,float rough)
        {
            var (points,colours,faces)=Surface(radii,rise,paint,sides,rough);
            return Finish(name,points,colours,faces);
        }

        static (Vector3[],Color[],int[]) Surface(float[] radii,float[] rise,Func<int,float,Color> paint,int sides,float rough)
        {
            var points=new Vector3[radii.Length*sides];
            var colours=new Color[points.Length];
            for(int r=0;r<radii.Length;r++)
            for(int s=0;s<sides;s++)
            {
                float a=2*Mathf.PI*s/sides, uneven=1+rough*(.6f*Mathf.Sin(3*a+1.3f)+.4f*Mathf.Sin(7*a+r));
                points[r*sides+s]=new Vector3(Mathf.Sin(a)*radii[r]*uneven,rise[r]*(1+2*rough*Mathf.Sin(5*a+r*2)),Mathf.Cos(a)*radii[r]*uneven);
                colours[r*sides+s]=paint(r,a);
            }
            var faces=new int[(radii.Length-1)*sides*6];
            int f=0;
            for(int r=0;r<radii.Length-1;r++)
            for(int s=0;s<sides;s++)
            {
                int p=r*sides+s,q=r*sides+(s+1)%sides;
                (faces[f++],faces[f++],faces[f++],faces[f++],faces[f++],faces[f++])=(p,p+sides,q,q,p+sides,q+sides);
            }
            return (points,colours,faces);
        }

        static Mesh Finish(string name,Vector3[] points,Color[] colours,int[] faces)
        {
            var mesh=new Mesh{name=name,vertices=points,colors=colours,triangles=faces,hideFlags=HideFlags.HideAndDontSave};
            mesh.RecalculateNormals();
            mesh.RecalculateBounds();
            mesh.UploadMeshData(true);
            return mesh;
        }

        // A tube that ends in a low lip, 9 cm across. Its floor is dark and lies
        // just above the turf, for the ground below it is not really open.
        internal static Mesh Ring() => Lathe("Shy collar",
            new[]{0,.030f,.041f,.046f,.052f,.062f,.085f,.125f},
            new[]{.004f,.005f,.010f,.019f,.024f,.020f,.007f,-.008f},
            // The blue channel brings the root colour up around the tube.
            (r,_)=>new Color(r<2?.75f:r==2?.48f:0,r==7?1:r==6?.35f:0,r==4?.6f:r==3||r==5?.3f:0,1),18,.05f);

        // The pale underside faces the walker when the lid stands open.
        internal static Mesh Valve()
        {
            var (points,colours,faces)=Surface(
                new[]{0,.018f,.034f,.044f,.049f,.044f,.020f,0},
                new[]{.016f,.0145f,.0105f,.005f,0,-.002f,-.0005f,0},
                (r,_)=>new Color(r<4?.51f:0,0,r>=5?.85f:r==4?.45f:0,1),18,.02f);

            // Four turns of thirteen scales. Each root sinks into the dome,
            // with a high keel swept sideways over the next scale's dark edge.
            const int rows=4, count=13;
            int v=points.Length,f=faces.Length;
            Array.Resize(ref points,v+rows*count*5);
            Array.Resize(ref colours,points.Length);
            Array.Resize(ref faces,f+rows*count*12);
            for(int row=0;row<rows;row++)
            for(int i=0;i<count;i++)
            {
                float a=i*2*Mathf.PI/count+row*.27f;
                float tip=.044f-row*.010f;
                float mid=tip*.76f;
                void Point(float radius,float turn,float lift,float shade,float gold)
                {
                    float y=.016f-5.6f*radius*radius+lift;
                    points[v]=new Vector3(Mathf.Sin(a+turn)*radius,y,Mathf.Cos(a+turn)*radius);
                    colours[v++]=new Color(shade,0,gold,1);
                }
                int root=v;
                Point(Mathf.Max(0,tip-.022f),.55f,-.001f,.55f,0);
                Point(mid,-.16f,.0006f,.46f,0);
                Point(mid,.17f,.004f,.1f,.42f);
                Point(mid,.49f,.0012f,.28f,0);
                Point(tip,0,.002f,.12f,.55f);
                for(int side=1;side<=2;side++)
                {
                    faces[f++]=root;
                    faces[f++]=root+side;
                    faces[f++]=root+side+1;
                    faces[f++]=root+side;
                    faces[f++]=root+4;
                    faces[f++]=root+side+1;
                }
            }
            return Finish("Shy lid",points,colours,faces);
        }

        // Loose earth that closes a mouth from below.
        internal static Mesh Plug() => Lathe("Burrow plug",
            new[]{0,.028f,.055f,.082f},new[]{.030f,.026f,.012f,-.012f},(_,_)=>new Color(0,0,0,1),14,.09f);
    }
}
