using System;
using UnityEngine;

namespace Heliopause
{
    // The fixed sill is also the FBX bind reference for landing gear and debris.
    // The moving pieces use a common frame at the hinge, in ship metres.
    public sealed class BoardingSteps : MonoBehaviour
    {
        static readonly Vector3 Hinge = new(2.218f,-.064f,-3.32f);
        const float Stroke = .989f, Length = 1.552f+Stroke, Sole = .062f;
        const float Duration = 1.5f;
        [SerializeField] Expedition game;
        [SerializeField] BoxCollider deck, toe;
        [SerializeField] BoxCollider[] guards;
        readonly RaycastHit[] hits = new RaycastHit[16];
        readonly Transform[] posts = new Transform[4], grips = new Transform[4];
        Transform ramp, tongue;
        Quaternion bind, lastRotation;
        Vector3 lastPosition;
        float pitch;
        bool sampled;
        float retry;

        public float Deployment { get; private set; } = 1;
        public bool Stowed => Deployment == 0;
        public bool Blocked { get; private set; }
        public bool Ready => Deployment == 1 && !Blocked && Landed;
        public Vector3 RampTip { get; private set; }
        bool Grounded => !game.Hovering && !game.InOrbit && !game.WaterSite;
        bool Landed => Grounded && game.GearDown && game.damage.LegsIntact >= 3;

        public void Initialize(Expedition owner)
        {
            game = owner;
            BoxCollider Part(string name, Vector3 size)
            {
                var part = new GameObject(name).AddComponent<BoxCollider>();
                part.transform.SetParent(transform.parent,false);
                part.size = size;
                return part;
            }
            deck = Part("Steps",new(1.312f,.10f,1.026f));
            toe = Part("Toe board",new(1.392f,.058f,.944f));
            guards = new[] { Part("Rail",Vector3.one), Part("Rail",Vector3.one) };
            Bind();
            Pose();
#if UNITY_EDITOR
            foreach(Transform child in transform)
                if(child.name.StartsWith("Boarding ",StringComparison.Ordinal))
                    UnityEditor.PrefabUtility.RecordPrefabInstancePropertyModifications(child);
#endif
        }

        void Awake() => Bind();

        void Bind()
        {
            Transform Part(string name) => transform.Find("Boarding "+name)
                ?? throw new InvalidOperationException("Missing boarding mesh "+name+". Rebuild Hull.fbx.");
            bind = transform.Find("Gear").rotation;
            ramp = Part("ramp");
            tongue = Part("tongue");
            for(int i=0;i<4;i++)
            {
                string key = (i<2 ? "Aft " : "Fore ") + (i%2==0 ? "In" : "Out");
                posts[i] = Part(key+" post");
                grips[i] = Part(key+" grip");
            }
            pitch = AngleFor(-1.096f);
        }

        static float AngleFor(float floor) =>
            (Mathf.Atan2(Sole,Length)-Mathf.Asin(Mathf.Clamp((Hinge.y-floor) /
                Mathf.Sqrt(Length*Length+Sole*Sole),-1,1)))*Mathf.Rad2Deg;

        float Height(float x,float z)
        {
            int count=Physics.RaycastNonAlloc(new Vector3(x,2.45f,z),Vector3.down,hits,4.85f,
                Physics.DefaultRaycastLayers,QueryTriggerInteraction.Ignore);
            float y=float.NegativeInfinity;
            for(int i=0;i<count;i++)
                if(hits[i].collider is MeshCollider)
                    y=Mathf.Max(y,hits[i].point.y);
            return y;
        }

        bool FitToGround()
        {
            Physics.SyncTransforms();
            // Tilting the ramp changes its horizontal reach. Re-sample the toe
            // at the corrected reach, with the high corner as the hard stop.
            float angle=pitch;
            for(int pass=0;pass<4;pass++)
            {
                var end=Hinge+Quaternion.AngleAxis(angle,Vector3.forward)*new Vector3(Length,-Sole,0);
                float high=float.NegativeInfinity, low=float.PositiveInfinity;
                for(int side=-2;side<=2;side++)
                {
                    float y=Height(end.x,end.z+side*.254f);
                    high=Mathf.Max(high,y);
                    low=Mathf.Min(low,y);
                }
                if(high-low>.18f || !float.IsFinite(high)) return false;
                if(Mathf.Abs(end.y-high)<.004f) break;
                angle=AngleFor(high);
                if(angle is < -39 or > -6 || pass==3) return false;
            }
            // Check under both panels for rocks between the hinge and the toe.
            var slope=Quaternion.AngleAxis(angle,Vector3.forward);
            for(int i=1;i<12;i++)
            {
                var under=Hinge+slope*new Vector3(i*Length/12,i<=6?-.09f:-.063f,0);
                for(int side=-1;side<=1;side++)
                    if(Height(under.x,under.z+side*.5f)>under.y) return false;
            }
            pitch=angle;
            return true;
        }

        void LateUpdate()
        {
            if(Time.deltaTime<=0 || game.Lost || game.DoorOpen || game.Outside) return;
            bool landed=Landed;
            var site=game.weather.landscape;
            var position=site.gameObject.activeInHierarchy ? site.position : game.Local.Position;
            bool moved=landed && (!sampled || (lastPosition-position).sqrMagnitude>.000004f
                || Quaternion.Angle(lastRotation,game.Rotation)>.05f || Blocked && Time.time>=retry);
            if(moved)
            {
                lastPosition=position;
                lastRotation=game.Rotation;
                Blocked=!FitToGround();
                // Terrain colliders can still be streaming at touchdown.
                retry=Time.time+.5f;
            }
            sampled=landed;
            if(!landed) Blocked=Grounded;
            float goal=landed && !Blocked ? 1 : 0;
            if(Deployment==goal && !moved) return;
            Deployment=Mathf.MoveTowards(Deployment,goal,Time.deltaTime/Duration);
            Pose();
        }

        void Pose()
        {
            // Unfold the nested deck, slide the tongue, swing the rails upright,
            // then extend the risers. Reverse the same path on departure.
            float Phase(float start,float span) => Mathf.SmoothStep(0,1,(Deployment-start)/span);
            var tilt=Quaternion.AngleAxis(Mathf.Lerp(90,pitch,Phase(0,.84f)),Vector3.forward);
            float reach=Stroke*Phase(.27f,.61f);
            float fold=90*(1-Phase(.48f,.27f));
            float rise=.314f*Phase(.75f,.25f);
            var slide=Vector3.right*reach;
            var root=tilt*bind;
            ramp.SetPositionAndRotation(Hinge,root);
            tongue.SetPositionAndRotation(Hinge+tilt*slide,root);
            deck.transform.SetPositionAndRotation(Hinge+tilt*new Vector3(.672f,-.018f,0),tilt);
            toe.transform.SetPositionAndRotation(Hinge+tilt*new Vector3(.856f+reach,-.033f,0),tilt);
            RampTip=Hinge+tilt*new Vector3(1.552f+reach,-Sole,0);
            for(int i=0;i<4;i++)
            {
                int side=i<2 ? -1 : 1;
                bool outer=i%2==1;
                var pivot=new Vector3(outer?1.465f:.17f,.084f,side*.565f);
                var swing=Quaternion.AngleAxis(-side*fold,Vector3.right);
                var basePoint=Hinge+tilt*(pivot-swing*pivot+(outer?slide:Vector3.zero));
                var turn=tilt*swing;
                posts[i].SetPositionAndRotation(basePoint,turn*bind);
                grips[i].SetPositionAndRotation(basePoint+turn*(Vector3.up*rise),turn*bind);
                if(outer) continue;
                var rail=guards[i/2];
                float span=1.295f+reach, height=.506f+rise;
                rail.size=new(span+.052f,height+.058f,.058f);
                rail.transform.SetPositionAndRotation(Hinge+tilt*pivot+turn*new Vector3(span*.5f,height*.5f,0),turn);
            }
        }
    }
}
