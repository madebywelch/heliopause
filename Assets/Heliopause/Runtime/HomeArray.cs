using System.Collections.Generic;
using UnityEngine;
using UnityEngine.Rendering;
using static UnityEngine.Mathf;
using Part=Heliopause.HomeParts.Part;

namespace Heliopause
{
    // The large solar array: twenty leaves of the small panel on one mast, folded on the pallet
    // it stands on. Tools/Blender/home.py draws its parts with the same measures.
    // Tools/Tests/Home/array_check.py proves that nothing goes through anything on the way.
    internal static class HomeArray
    {
        // Metres above the ground. Below ten degrees the lower edge would come near the stays.
        internal const float Folded=2.6f, Hub=4.55f, Lowest=10;
        // Half of what it covers when it turns, and from the mast to a foot.
        internal const float Sweep=6.45f, Reach=2.58f;
        // The corners travel farther than the ends when the head lies flat.
        internal const float Clearance=7.4f;
        const float Wide=2.53f, Edge=1.265f, Tall=1.8f, Low=.016f, Neck=.068f, Back=-.036f;
        static readonly Vector3 pin=new(1.1f,.19f,.77f);
        internal const float LegLength=1.24f;

        // Travel on the back with the mast along the hold. Upright the head hits the hatch.
        // Origin at deck level under the centre of the load. Folded height is 2.866 m from base to head.
        internal static readonly Vector3 CargoSize=new(2.56f,1.90f,2.88f);
        internal static readonly Matrix4x4 CargoPose=Matrix4x4.TRS(new Vector3(0,CargoSize.y/2,-1.433f),
            Quaternion.Euler(90,0,0),Vector3.one);

        // Share of the way at which each stage begins and ends. A stage waits for what is in its way:
        // the collar for the packs above it, the right wing for the left one that lies on it.
        static readonly (float from,float to) legs=(0,.09f), jacks=(.09f,.14f), mast=(.14f,.30f), collar=(.30f,.37f),
            halves=(.37f,.52f), rows=(.52f,.65f), left=(.65f,.76f), right=(.76f,.87f), spars=(.87f,.94f), face=(.94f,1);

        static float Stage(float open,(float from,float to) s) => SmoothStep(0,1,InverseLerp(s.from,s.to,open));

        // Foot 0 to 3 from the middle of the pallet, when the legs are out.
        internal static Vector2 Foot(int i)
        {
            var at=Pivot(i);
            return new Vector2(at.x,at.z)+new Vector2(Sign(at.x),Sign(at.z))*(LegLength*.70710678f);
        }

        // Clockwise from the front right.
        static Vector3 Pivot(int i) => new(i is 0 or 1?pin.x:-pin.x,pin.y,i is 0 or 3?pin.z:-pin.z);

        static Matrix4x4 At(float x,float y,float z) => Matrix4x4.Translate(new Vector3(x,y,z));
        static Matrix4x4 Turn(Vector3 at,Vector3 axis,float angle) => Matrix4x4.TRS(at,Quaternion.AngleAxis(angle,axis),Vector3.one)*Matrix4x4.Translate(-at);

        // Every part in the axes of the pallet, front forward. Open runs from 0 on the pallet to 1 at work.
        // Yaw and elevation are where it faces, ground is how far each foot has to go down.
        internal static void Pose(float open,float yaw,float elevation,Vector4 ground,List<(Part part,Matrix4x4 pose)> to)
        {
            to.Clear();
            to.Add((Part.ArrayBase,Matrix4x4.identity));
            float swing=Stage(open,legs), down=Stage(open,jacks), rise=Stage(open,mast), lift=Stage(open,collar);
            float hub=Lerp(Folded,Hub,rise), ring=Lerp(.46f,1.75f,lift);
            for(int i=0;i<4;i++)
            {
                // Each leg lies along the next side and swings out by 135 degrees.
                var at=Pivot(i);
                float leg=90*i+180-135*swing;
                var turn=Quaternion.Euler(0,leg,0);
                to.Add((Part.ArrayLeg,Matrix4x4.TRS(at,turn,Vector3.one)));
                var foot=at+turn*new Vector3(0,0,LegLength);
                foot.y=Lerp(.018f,ground[i],down);
                to.Add((Part.ArrayJack,Matrix4x4.TRS(foot,turn,Vector3.one)));
                var low=new Vector3(at.x,.34f,at.z);
                var high=new Vector3(at.x,0,at.z).normalized*.3f+Vector3.up*ring;
                to.Add((Part.ArrayStay,Matrix4x4.TRS(low,Quaternion.LookRotation(high-low),Vector3.one)));
                to.Add((Part.ArrayRod,Matrix4x4.TRS(high,Quaternion.LookRotation(low-high),Vector3.one)));
            }
            to.Add((Part.ArrayMid,At(0,Lerp(.33f,1.305f,rise),0)));
            to.Add((Part.ArrayInner,At(0,hub-2.19f,0)));
            to.Add((Part.ArrayCollar,At(0,ring,0)));
            float tip=Stage(open,face);
            var head=Matrix4x4.TRS(new Vector3(0,hub,0),Quaternion.Euler(0,Mathf.LerpAngle(0,yaw,tip),0),Vector3.one);
            to.Add((Part.ArrayHead,head));
            // Both halves hang from the tube, spread like wings, then lean together towards the sun.
            float spread=90*Stage(open,halves), lean=Lerp(90,Max(elevation,Lowest),tip)-90;
            float row=Stage(open,rows), first=Stage(open,left), second=Stage(open,right), run=Stage(open,spars);
            for(int side=1;side>=-1;side-=2)
            {
                float a=(spread+side*lean)*Deg2Rad;
                var normal=new Vector3(0,Sin(a),side*Cos(a));
                var outward=new Vector3(0,-Cos(a),side*Sin(a));
                var half=head*Matrix4x4.Rotate(Quaternion.LookRotation(normal,outward));
                to.Add((Part.ArrayHalf,half));
                Wings(half*At(0,.015f,.72f),first,second,run,to);
                var outer=half*At(0,1.89f,.611f)*Matrix4x4.Rotate(Quaternion.AngleAxis(-180*(1-row),Vector3.right));
                to.Add((Part.ArrayRow,outer));
                Wings(outer*At(0,-.045f,.109f),first,second,run,to);
            }
        }

        // Two leaves to each side of the middle one, and the spars that lock them.
        static void Wings(Matrix4x4 middle,float left,float right,float run,List<(Part,Matrix4x4)> to)
        {
            var half=Turn(new Vector3(0,Tall/2,0),Vector3.forward,180);
            var near=middle*Turn(new Vector3(Edge,0,Low),Vector3.up,-180*(1-right))*At(Wide,0,0);
            to.Add((Part.ArrayNear,near));
            to.Add((Part.ArrayOuter,near*Turn(new Vector3(Edge,0,Back),Vector3.up,180*(1-right))*At(Wide,0,0)));
            var over=middle*Turn(new Vector3(-Edge,0,Neck),Vector3.up,180*(1-left))*At(-Wide,0,0);
            to.Add((Part.ArrayOver,over));
            to.Add((Part.ArrayOuter,over*Turn(new Vector3(-Edge,0,Back),Vector3.up,-180*(1-left))*At(-Wide,0,0)*half));
            for(int side=0;side<2;side++)
            {
                var housing=(side==0?middle:middle*half)*At(-1.2f,.45f,-.069f);
                to.Add((Part.ArraySpar,housing*At(2.13f*run,0,0)));
                to.Add((Part.ArrayTip,housing*At(.01f+4.26f*run,0,0)));
            }
        }

        // Beyond this the far level goes without what is thinner than a hand.
        const float Thin=130;
        static readonly Matrix4x4[] poses=new Matrix4x4[8];
        static readonly Vector4[] shifts=new Vector4[8], rooms=new Vector4[8];
        static readonly MaterialPropertyBlock[] blocks=new MaterialPropertyBlock[(int)Part.ArrayTip+1];

        static bool Slim(Part part) => part is Part.ArrayCollar or Part.ArrayRod or Part.ArrayJack or Part.ArraySpar or Part.ArrayTip;

        // One draw for each kind of part. The frame is the pallet in the world.
        internal static void Draw(in Matrix4x4 frame,Vector3 eye,List<(Part part,Matrix4x4 pose)> parts,Vector4 shift,Vector4 room)
        {
            HomeParts.Load();
            var middle=frame.MultiplyPoint3x4(new Vector3(0,Hub,0));
            float distance=(middle-eye).magnitude-Sweep*.5f;
            int level=distance<13?0:distance<46?1:2;
            for(var part=Part.ArrayBase;part<=Part.ArrayTip;part++)
            {
                if(distance>Thin && Slim(part)) continue;
                int n=0;
                foreach(var (kind,pose) in parts) if(kind==part) poses[n++]=frame*pose;
                if(n==0) continue;
                for(int i=0;i<n;i++) (shifts[i],rooms[i])=(shift,room);
                var block=blocks[(int)part]??=new MaterialPropertyBlock();
                block.SetVectorArray("_HomeShift",shifts);
                block.SetVectorArray("_HomeRoom",rooms);
                Graphics.RenderMeshInstanced(new RenderParams(HomeParts.Solid) { matProps=block, shadowCastingMode=ShadowCastingMode.Off, receiveShadows=true, layer=Sightlines.Landscape },HomeParts.Of(part,level),0,poses,n);
                if(distance<Thin)
                    Graphics.RenderMeshInstanced(new RenderParams(HomeParts.Caster) { shadowCastingMode=ShadowCastingMode.ShadowsOnly, receiveShadows=false, layer=Sightlines.Landscape },HomeParts.Shade(part),0,poses,n);
            }
        }
    }
}
