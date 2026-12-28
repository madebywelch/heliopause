using System.Collections.Generic;
using UnityEngine;

namespace Heliopause
{
    // Metres in the stationary ship frame. Use compound primitives here:
    // the moving landscape and the landing solver reserve mesh hits for terrain.
    public static class KestrelWalk
    {
        // New stores project farther into the utility room than the old vanity.
        // Restore an old pilot beside the case, on the same side of the seal.
        internal static Vector3 ClearStores(Vector3 feet,CharacterController pilot)
        {
            if(feet.y is <=-.15f or >=1.02f || feet.x < -3.60f) return feet;
            var nearest=new Vector3(Mathf.Min(feet.x,-2.932f),feet.y,Mathf.Clamp(feet.z,-4.123f,-2.981f));
            float clearance=pilot.radius+pilot.skinWidth;
            return (nearest-feet).sqrMagnitude<clearance*clearance ? new(-2.10f,.04f,-3.552f) : feet;
        }

        internal const string StructureName="Kestrel pressure structure";
        public static Vector3 HelmExit => (Fleet.Active.Deck??ShipType.Kestrel.Deck).HelmExit;
        public static Vector3 BerthApproach => (Fleet.Active.Deck??ShipType.Kestrel.Deck).BerthApproach;
        public const float Entrance=-4.10f;
        public const float Seal=2.67f;

        // Half width, keel and crown at fore-and-aft stations measured on the
        // Kestrel loft. WalkHull holds what lies below and outside of it.
        static readonly (float z,float beam,float keel,float crown)[] Stations={
            (-12.7f,4.98f,.90f,1.06f),(-12,5.75f,.45f,1.56f),
            (-11.25f,5.90f,-.04f,1.97f),(-10.25f,5.95f,-.51f,2.32f),
            (-9.68f,5.91f,-.64f,2.34f),(-8.7f,5.81f,-.88f,2.37f),
            (-7.1f,5.25f,-1.03f,2.39f),(-6.2f,4.76f,-1.12f,2.45f),
            (-5.3f,4.35f,-1.22f,2.56f),(-2.9f,4.35f,-1.22f,2.81f),
            (-1.36f,4.31f,-1.28f,3.02f),(.72f,4.225f,-1.315f,3.20f),
            (2.12f,4.14f,-1.28f,3.225f),(3.42f,4.05f,-1.265f,3.238f),
            (5.2f,3.915f,-1.221f,3.214f),(8.1f,3.48f,-1.104f,3.042f),
            (10.05f,3.02f,-.935f,2.86f),(11.5f,2.48f,-.69f,2.72f),
            (12.54f,1.83f,-.41f,2.52f),(13.08f,1.22f,-.158f,2.381f),
            (13.36f,.696f,.005f,2.289f),(13.50f,.004f,.135f,2.251f)
        };
        // Where the cabin begins in them. Aft of it WalkHull has the walls.
        const int Cabin=8;

        // The flanks bulge past the landing sections, most of all at the lounge
        // glass. Someone drifting beside them has to meet the real width.
        internal static IEnumerable<Bounds> Flanks()
        {
            for(int i=1;i<Stations.Length;i++)
            {
                var a=Stations[i-1];
                var b=Stations[i];
                float beam=(a.beam+b.beam)*.5f, mid=(a.z+b.z)*.5f;
                float top=mid < -5.3f ? Mathf.Min(1.9f,(a.crown+b.crown)*.5f) : Mathf.Min(2.3f,(a.crown+b.crown)*.5f);
                bool recess=a.z>=-5.3f && b.z<=-2.9f;
                var flank=new Bounds();
                flank.SetMinMax(new(-beam,(a.keel+b.keel)*.3f,a.z),new(recess?2.58f:beam,top,b.z));
                yield return flank;
            }
        }

        const float ShellHalf=.09f, Coaming=.22f, GlassStart=5.2f, GlassOffset=.072f;

        // The side sheets lean in and the bow rakes aft. Split the thickness of
        // the actual windscreen so feet on either face see the right air, even
        // on a capsized ship. Both sides use the same mirrored pane planes.
        static class Windscreen
        {
            internal static readonly Plane[] Starboard=Planes();
            static Plane[] Planes()
            {
                var planes=new List<Plane>();
                foreach(var pane in KestrelHull.Glass)
                {
                    if(pane.center.z<GlassStart || pane.center.x<0) continue;
                    var normal=pane.rotation*Vector3.forward;
                    planes.Add(new Plane(normal,pane.center+normal*GlassOffset));
                }
                return planes.ToArray();
            }
        }

        internal static bool Outside(Vector3 feet,bool stern)
        {
            float x=feet.x,z=feet.z;
            if(stern && z < -9.35f)
                return z < -17.6f || feet.y < -.22f || feet.y>2.65f || Mathf.Abs(x)>2.18f;
            // Nobody aboard stands higher than the headliner, even upside down.
            if(feet.y<-.3f || feet.y>2.75f || z < -9.68f || z>13.08f) return true;
            if(z < -5.424f) return Mathf.Abs(x)>2.06f || feet.y>2.13f;
            if(z < -1.36f)
                return feet.y>2.17f || x < -3.66f || x>(z < -2.9f ? Seal : 3.67f);
            if(feet.y>Headroom(z)+.1f) return true;
            feet.x=Mathf.Abs(x);
            if(z>=GlassStart && feet.y>Coaming)
            {
                foreach(var plane in Windscreen.Starboard)
                    if(plane.GetSide(feet)) return true;
                return false;
            }
            // The controller already keeps the pilot clear of the wall.
            // A second allowance for the shoulders puts a strip of deck outside.
            for(int i=Cabin+3;i<Stations.Length;i++)
            {
                var a=Stations[i-1];
                var b=Stations[i];
                if(z>b.z) continue;
                float t=Mathf.InverseLerp(a.z,b.z,z);
                return feet.x>Mathf.Lerp(a.beam,b.beam,t)-ShellHalf;
            }
            return true;
        }

        // The headliner from the hatch to the bow. The roof above it is not much
        // thicker, and whoever stands on that is outside.
        static readonly (float z,float y)[] Ceiling={
            (-1.203f,2.05f),(-.68f,2.33f),(.72f,2.46f),(5.2f,2.58f),(8.1f,2.36f),(10.05f,2.275f),(11.5f,2.20f),(12.68f,2.16f)
        };

        static float Headroom(float z)
        {
            int i=1;
            while(i<Ceiling.Length-1 && z>Ceiling[i].z) i++;
            return Mathf.Lerp(Ceiling[i-1].y,Ceiling[i].y,Mathf.InverseLerp(Ceiling[i-1].z,Ceiling[i].z,z));
        }

        internal static void Build(Transform ship,bool stern)
        {
            var root=new GameObject(StructureName).transform;
            root.SetParent(ship,false);
            var structure=new Structure(root);
            structure.Shell(stern);
            structure.Bridge();
            structure.Saloon();
            structure.Aft(stern);
            WalkHull.Build(root,stern);
            if(!stern) return;
            Engineering.BuildBulkhead(root);
            CargoInterior.BuildWalk(root);
        }

        sealed class Structure
        {
            readonly Transform root;
            public Structure(Transform parent) => root=parent;

            void Block(string name,Vector3 center,Vector3 size,float yaw=0,float pitch=0)
            {
                var t=new GameObject(name).transform;
                t.SetParent(root,false);
                t.localPosition=center;
                if(yaw!=0 || pitch!=0) t.localRotation=Quaternion.Euler(pitch,yaw,0);
                t.gameObject.AddComponent<BoxCollider>().size=size;
            }

            void Box(string name,float left,float right,float bottom,float top,float aft,float fore) =>
                Block(name,new((left+right)*.5f,(bottom+top)*.5f,(aft+fore)*.5f),
                    new(right-left,top-bottom,fore-aft));

            void Wall(string name,float x0,float z0,float x1,float z1,float low,float high,float width)
            {
                var edge=new Vector2(x1-x0,z1-z0);
                Block(name,new((x0+x1)*.5f,(low+high)*.5f,(z0+z1)*.5f),
                    new(width,high-low,edge.magnitude+.035f),Mathf.Atan2(edge.x,edge.y)*Mathf.Rad2Deg);
            }

            // A capsized crew walks on the headliner. Approximate the curve
            // with continuous planes, including the cove down to the aft lobby.
            void Headliner(float z0,float y0,float z1,float y1,float halfWidth)
            {
                float grade=Mathf.Atan2(y0-y1,z1-z0);
                var normal=new Vector3(0,Mathf.Cos(grade),Mathf.Sin(grade));
                var center=new Vector3(0,(y0+y1)*.5f,(z0+z1)*.5f);
                Block("Cabin overhead",center+normal*.15f,
                    new(halfWidth*2,.30f,(z1-z0)/normal.y+.016f),pitch:grade*Mathf.Rad2Deg);
            }

            public void Shell(bool stern)
            {
                var wide=new[]{3.55f,3.55f,3.57f,3.3f,2.9f,2.2f,1.35f};
                for(int i=0;i<wide.Length;i++) Headliner(Ceiling[i].z,Ceiling[i].y,Ceiling[i+1].z,Ceiling[i+1].y,wide[i]);
                // At the bow the glass rakes aft by 85 cm. Carry the actual
                // pane planes down to the coaming, leaving a walkable foredeck.
                foreach(var pane in KestrelHull.Glass)
                {
                    if(pane.center.z<GlassStart) continue;
                    var frame=new GameObject("Windscreen").transform;
                    frame.SetParent(root,false);
                    frame.localRotation=pane.rotation;
                    frame.localPosition=pane.center+pane.rotation*Vector3.forward*GlassOffset;
                    frame.gameObject.AddComponent<BoxCollider>().size=new(pane.size.x+.018f,pane.size.y+.04f,.116f);
                }
                for(int i=Cabin+1;i<Stations.Length;i++)
                {
                    var a=Stations[i-1];
                    var b=Stations[i];
                    float mid=(a.z+b.z)*.5f;
                    float beam=(a.beam+b.beam)*.5f;
                    if(a.z>=13.08f)
                    {
                        Box("End shell",-beam,beam,-.1f,.3f,a.z,b.z);
                        continue;
                    }
                    bool hatch=a.z>=-5.3f && b.z<=-2.9f;
                    float right=hatch?2.59f:beam;
                    float crown=(a.crown+b.crown)*.5f;
                    float top=mid< -1.36f ? 2.18f : 2.21f;
                    Box("Pressure deck",.3f-beam,hatch?right:beam-.3f,-.2f,.018f,a.z,b.z);
                    // Ahead of here the glass leans in under the headliner.
                    bool walls=b.z<=8.1f;
                    if(walls)
                    {
                        float ceiling=mid< -1.36f ? 2.05f : Mathf.Min(2.59f,crown-.17f);
                        float roofWidth=beam*.87f;
                        Box("Cabin overhead",-roofWidth,Mathf.Min(right,roofWidth),ceiling,ceiling+.2f,a.z,b.z);
                    }
                    for(int side=-1;side<=1;side+=2)
                    {
                        if(side>0 && hatch) continue;
                        float reach=beam*.84f;
                        float extra=Mathf.Max(.05f,beam-reach);
                        float lower=mid < -1.36f ? 2.04f : 1.91f;
                        if(walls)
                            Block("Shoulder",new Vector3(side*(reach+extra*.5f),.5f*(lower+top+.05f),mid),
                                new(extra,top+.05f-lower,b.z-a.z));
                        Wall("Pressure shell",side*(a.beam-ShellHalf),a.z,side*(b.beam-ShellHalf),b.z,
                            0,mid>=GlassStart?Coaming:top,2*ShellHalf);
                    }
                }
                // The engine room is a narrow tube. WalkHull fills everything
                // that is drawn outside of the rooms.
                float aft=stern?-9.35f:-9.68f;
                Box("Pressure deck",-2.2f,2.2f,-.2f,.016f,aft,-5.3f);
                Box("Cabin overhead",-2.12f,2.12f,1.98f,2.3f,aft,-5.3f);
                // Return the shell to the pressure collar on each side of
                // the cutout. The independently moving stair begins at x 2.59.
                Box("Aft reveal",2.55f,4.34f,-1.19f,2.19f,-5.39f,-5.30f);
                Box("Forward reveal",2.55f,4.34f,-1.19f,2.19f,-2.9f,-2.81f);
                Box("Lobby wall",3.588f,4.21f,0,2.06f,-2.9f,-1.36f);
                Box("Port lining",-4.16f,-3.597f,0,2.06f,-5.43f,-1.36f);
            }

            public void Bridge()
            {
                Box("Helm mat",-2.21f,2.21f,.017f,.0315f,8.007f,10.824f);
                Box("Fascia",-.53f,.53f,.031f,.73f,9.61f,10.36f);
                Box("Instrument cradle",.36f,1.46f,.727f,1.14f,9.806f,10.08f);
                Box("Center plinth",-.128f,.128f,.031f,.081f,9.63f,10.47f);
                const float x=.91f;
                Box("Helm",x-.247f,x+.247f,.031f,.15f,8.356f,9.304f);
                Box("Helm",x-.33f,x+.33f,.15f,.59f,8.53f,9.156f);
                Box("Helm",x-.314f,x+.314f,.44f,1.36f,8.36f,8.68f);
                Box("Helm",x-.41f,x+.41f,.5f,.693f,8.64f,9.041f);
                for(int side=-1;side<=1;side+=2)
                {
                    // Short cantilevers clear a standing approach from either side.
                    Wall("Fascia",side*.43f,9.973f,side*1.45f,9.73f,.031f,.73f,.726f);
                    Block("Console return",new(side*1.635f,.3805f,9.6275f),new(.61f,.699f,.925f));
                }
            }

            public void Saloon()
            {
                Box("Salon carpet",.35f,2.81f,.017f,.0315f,1.435f,5.285f);
                Box("Window shelf",3.34f,3.48f,.018f,.944f,-1.36f,5.55f);
                Box("Settee",2.374f,3.258f,.03f,.55f,1.57f,4.79f);
                Box("Backrest",2.91f,3.285f,.52f,1.01f,1.57f,4.79f);
                Box("Settee",.99f,3.25f,.03f,.57f,.66f,1.54f);
                Box("Backrest",.905f,3.25f,.53f,.987f,.655f,.976f);
                Box("Tea table",1.174f,1.985f,.034f,.50f,2.21f,4.0f);
                Box("Planter",1.34f,3.07f,.021f,.863f,5.448f,6.212f);
                Box("Pot",1.85f,2.28f,.863f,1.115f,5.616f,6.044f);
                Box("Planting",1.93f,2.37f,1.11f,2.4f,5.53f,6.27f);
                // The headliner is drawn down into the walls. A jump beside the
                // settee or the galley would put the helmet through it.
                Box("Cabin cove",2.93f,3.17f,2.13f,2.6f,-1.27f,7.87f);
                Box("Cabin cove",2.63f,3.17f,2.33f,2.6f,-1.27f,7.87f);
                Box("Cabin cove",2.83f,3.87f,2.03f,2.47f,-1.27f,.27f);
                Box("Cabin cove",2.43f,3.47f,2.23f,2.6f,-1.27f,.77f);
                Box("Cabin cove",2.58f,2.77f,2.18f,2.6f,6.98f,8.77f);
                Box("Cabin cove",2.43f,2.62f,2.03f,2.47f,8.33f,9.82f);
                Box("Cabin cove",1.93f,2.47f,2.03f,2.17f,9.83f,10.87f);
                Box("Cabin cove",-3.27f,-2.83f,2.23f,2.6f,-1.27f,7.47f);
                Box("Cabin cove",-3.27f,-2.63f,2.33f,2.6f,-1.27f,7.47f);
                Box("Cabin cove",-2.87f,-2.43f,2.03f,2.2f,7.63f,10.17f);
                Box("Cabin cove",-2.42f,-1.93f,2.03f,2.2f,9.83f,11.02f);
                // Grip returns and the moving drawer fronts lie proud of
                // these cabinet bodies and remain accessible to a gaze ray.
                Box("Galley",-3.238f,-2.586f,.018f,.854f,-.277f,5.545f);
                Box("Galley wall",-3.34f,-3.20f,.85f,2.17f,-.29f,5.539f);
                Box("Galley lockers",-3.25f,-2.817f,1.515f,1.876f,-.282f,1.91f);
                Box("Cold store",-3.435f,-1.295f,.018f,2.09f,-1.278f,-.359f);
                Box("Sideboard",1.238f,3.464f,.018f,.944f,-1.28f,-.561f);
                Box("Sideboard lockers",1.24f,3.466f,1.09f,1.49f,-1.264f,-.70f);
                Box("Berth",-2.97f,-1.806f,.018f,.606f,5.71f,7.915f);
                Box("Berth pillow",-2.922f,-1.89f,.605f,.857f,7.381f,7.826f);
                Box("Headboard",-2.97f,-1.796f,.017f,1.364f,7.864f,7.967f);
                Box("Footboard",-2.97f,-1.796f,.017f,1.798f,5.659f,5.761f);
                Box("Lounge arch",-3.681f,-.693f,0,2.171f,-1.439f,-1.284f);
                Box("Lounge arch",.693f,3.681f,0,2.171f,-1.439f,-1.284f);
                Box("Lounge lintel",-.70f,.70f,2.049f,2.43f,-1.44f,-1.19f);
            }

            public void Aft(bool stern)
            {
                Box("Entry mat",1.019f,2.424f,.018f,.034f,-4.92f,-3.263f);
                Box("Stowage return",2.579f,3.62f,0,2.1f,-2.947f,-2.89f);
                Box("Washroom deck",-3.575f,-1.135f,.017f,.026f,-5.31f,-1.59f);
                Box("Washroom bulkhead",-3.64f,-1.14f,.018f,2.099f,-1.61f,-1.47f);
                Box("Wet room partition",-1.266f,-1.03f,.018f,2.098f,-2.691f,-1.47f);
                Box("Wet room partition",-1.266f,-1.03f,.018f,2.098f,-5.35f,-3.929f);
                Box("Wet room lintel",-1.228f,-1.066f,2.026f,2.124f,-3.93f,-2.69f);
                // The drawer supplies its own moving contact. A solid front
                // across this opening would catch a hand before it hit the pull.
                Box("Stores plinth",-3.465f,-2.999f,.026f,.110f,-4.0595f,-3.0445f);
                Box("Stores back",-3.536f,-3.501f,.110f,1.020f,-4.123f,-2.981f);
                Box("Stores sill",-3.501f,-2.932f,.110f,.168f,-4.123f,-2.981f);
                Box("Stores top",-3.501f,-2.932f,.959f,1.020f,-4.123f,-2.981f);
                Box("Stores cheek",-3.501f,-2.932f,.168f,.959f,-4.123f,-4.075f);
                Box("Stores cheek",-3.501f,-2.932f,.168f,.959f,-3.029f,-2.981f);
                Box("Engineering deck",-.80f,.80f,.015f,.048f,stern?-9.30f:-9.618f,-5.374f);
                if(!stern) Box("Engine room liner",-2.13f,2.13f,0,2.102f,-9.77f,-9.306f);
                Box("Engineering lintel",-.823f,.823f,2.024f,2.13f,-5.50f,-5.345f);
                for(int side=-1;side<=1;side+=2)
                {
                    float end=side<0?3.62f:2.58f;
                    Block("Engine room pocket",new(side*(end+.814f)*.5f,1.075f,-5.38f),
                        new(end-.814f,2.15f,.22f));
                    Block("Induction compressor",new(side*1.43f,.981f,-7.66f),
                        new(1.217f,1.91f,3.27f));
                    float aft=stern?-9.30f:-9.7945f;
                    Block("Service lining",new(side*2.04f,1.031f,(aft-5.4795f)*.5f),
                        new(.078f,2.062f,-5.4795f-aft));
                }
            }
        }
    }
}
