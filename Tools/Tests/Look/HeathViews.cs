using System;
using System.Collections;
using UnityEngine;

namespace Heliopause
{
    public static partial class LookViews
    {
        // Six ages of Hollowheath in a row on the mild heath of hp-aam3c, in the real turf and light.
        [LookView("heath-ages")]
        static IEnumerator HeathAges(Vector3 spot,Vector3 light)
        {
            Helmet(false);
            game.enabled=false;
            Time.captureDeltaTime=1f/30;
            OceanWorld.World=0;
            double globe=OceanWorld.Radius;
            const double bx=626008.6,bz=1948329.6;
            var away=new Vector2(.8f,.6f);
            var along=new Vector2(.6f,-.8f);
            BinarySystem.Reset(Hour(new Strand{East=bx,North=bz,Out=away},.45f,.75f,-.2f));
            double sx=bx-75*away.x,sz=bz-75*away.y;
            game.Local.ManualEntry(sx/globe,sz/globe,OceanWorld.Height(sx,sz)+3,Vector3.zero);
            game.StopTurn(Quaternion.identity);
            game.weather.DebugPanel.Set(game,WeatherPreset.Clear);
            IEnumerator Run(int frames)
            {
                for(int i=0;i<frames || UnityEditor.ShaderUtil.anythingCompiling;i++)
                {
                    game.weather.Simulate(game,1f/30);
                    yield return Frames(1);
                }
            }
            yield return Run(200);
            HideShip(true);
            var field=game.weather.GetComponent<FloraField>();
            field.Refresh(true);

            float[] ages={6,16,32,55,80,110}, sides=new float[6];
            for(int i=1;i<6;i++) sides[i]=sides[i-1]+Hollowheath.Reach*(ages[i-1]+ages[i])+.55f;
            float middle=.5f*sides[5];
            double Clear(float f,float s,int i)
            {
                double x=bx+f*away.x+(s+sides[i]-middle)*along.x,z=bz+f*away.y+(s+sides[i]-middle)*along.y;
                return OceanWorld.OverlapsRock(x,z,Hollowheath.Reach*ages[i]+.3f) ? 1 : 0;
            }
            // The first strip without a boulder under any of the six.
            float row=float.NaN,shift=0;
            for(float f=-45;f<35 && float.IsNaN(row);f+=2)
            for(float s=-24;s<=24;s+=3)
            {
                double hit=0;
                for(int i=0;i<6;i++) hit+=Clear(f,s,i);
                if(hit>0) continue;
                row=f;
                shift=s;
                break;
            }
            if(float.IsNaN(row)) throw new InvalidOperationException("No strip free of boulders");
            var plumb=Quaternion.Inverse(game.Rotation)*Vector3.up;
            // Forward and side in metres from the middle of the row.
            Vector3 At(float f,float s,float up)
            {
                double x=bx+(row+f)*away.x+(shift+s)*along.x,z=bz+(row+f)*away.y+(shift+s)*along.y;
                return Place(x,z,OceanWorld.Height(x,z)+up);
            }
            var bodies=new MeshFilter[6];
            var meshes=new Mesh[6,3];
            for(int i=0;i<6;i++)
            {
                double x=bx+row*away.x+(shift+sides[i]-middle)*along.x,z=bz+row*away.y+(shift+sides[i]-middle)*along.y;
                float level=OceanWorld.Height(x,z);
                // The fast side of the plant looks downhill.
                var fall=new Vector2(OceanWorld.Height(x-2,z)-OceanWorld.Height(x+2,z),OceanWorld.Height(x,z-2)-OceanWorld.Height(x,z+2)).normalized;
                if(fall==Vector2.zero) fall=Vector2.right;
                var fore=new Vector2(-fall.y,fall.x);
                float Ground(float a,float b) => OceanWorld.Height(x+a*fall.x+b*fore.x,z+a*fall.y+b*fore.y)-level;
                int seed=Hollowheath.Seeds[i],alive=0,dead=0;
                float widest=0;
                foreach(var s in Hollowheath.Grow(seed,ages[i]))
                {
                    if(s.Alive) alive++; else dead++;
                    widest=Mathf.Max(widest,s.Root.magnitude);
                }
                if(alive==0 || widest>Hollowheath.Reach*ages[i]+.05f)
                    throw new InvalidOperationException($"Hollowheath of {ages[i]} years is {widest:F2} m wide with {alive} shoots");
                for(int d=0;d<3;d++) meshes[i,d]=Hollowheath.Build(seed,ages[i],d,Ground);
                Log($"HOLLOWHEATH {ages[i]} years, {widest:F2} m from the seed, {alive} living and {dead} dead shoots, triangles {meshes[i,0].GetIndexCount(0)/3} {meshes[i,1].GetIndexCount(0)/3} {meshes[i,2].GetIndexCount(0)/3}");
                var body=new GameObject("Hollowheath",typeof(MeshFilter),typeof(MeshRenderer));
                var ahead=Place(x+fore.x,z+fore.y,level)-Place(x,z,level);
                body.transform.SetPositionAndRotation(Place(x,z,level),Quaternion.LookRotation(ahead,plumb));
                body.GetComponent<MeshRenderer>().sharedMaterial=field.leaves;
                bodies[i]=body.GetComponent<MeshFilter>();
            }
            void Detail(int d) { for(int i=0;i<6;i++) bodies[i].sharedMesh=meshes[i,d]; }
            IEnumerator Shoot(string name,Vector3 eye,Vector3 mark,float fov,int detail)
            {
                Detail(detail);
                game.eyes.transform.SetPositionAndRotation(eye,Quaternion.LookRotation(mark-eye,plumb));
                game.eyes.fieldOfView=fov;
                yield return Run(20);
                Save("heath-ages-"+name);
            }
            float Side(int i) => sides[i]-middle;
            yield return Shoot("young",At(-2.6f,Side(1)-.2f,1.6f),At(0,Side(1)+.35f,.1f),58,0);
            yield return Shoot("grown",At(-4.2f,Side(3)+.4f,1.75f),At(0,Side(3)+.5f,.1f),62,0);
            yield return Shoot("old",At(-4.1f,Side(5)-.9f,1.75f),At(-.3f,Side(5)-.1f,.1f),64,0);
            yield return Shoot("rim",At(-2.9f,Side(5)-.6f,1.3f),At(-1.2f,Side(5),.15f),52,0);
            yield return Shoot("row",At(-15,-3,8),At(0,.5f,0),62,0);
            yield return Shoot("row-1",At(-15,-3,8),At(0,.5f,0),62,1);
            foreach(int d in new[]{0,2})
            {
                yield return Shoot("60m-"+d,At(-48,0,36),At(0,0,0),60,d);
                yield return Shoot("above-"+d,At(-1,0,60),At(0,0,0),15,d);
            }
            Time.captureDeltaTime=0;
        }
    }
}
