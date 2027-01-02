using System;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.Rendering;
using static UnityEngine.Mathf;

namespace Heliopause
{
    // A hand at work somewhere away from the sleeve: on a tool, a stick, a case or
    // a rope. A gloved one is a mesh of its own. A bare one belongs to an arm, so
    // the man looks here for where his hand has to be and what it does.
    internal sealed class HeldHand : MonoBehaviour
    {
        internal static readonly List<HeldHand> All=new();
        internal bool Left { get; private set; }
        // Fingers part of the way from one shape to another. A cast has one shape.
        internal Glove.Shape Open, Shut;
        internal float Closed;
        internal Quaternion[] Knuckles;
        internal bool Working { get; private set; }
        MeshFilter cast;
        Mesh known;
        Renderer skin;
        PilotBody owner;
        int asked=-1;

        internal static HeldHand On(GameObject hand,bool left,bool working)
        {
            var held=hand.AddComponent<HeldHand>();
            held.Left=left;
            held.Working=working;
            return held;
        }

        void OnEnable() => All.Add(this);
        void OnDisable() => All.Remove(this);

        // A cast drawn by a renderer that is switched off holds nothing.
        internal bool Holds
        {
            get
            {
                if(!skin) skin=GetComponent<Renderer>();
                return skin && skin.enabled;
            }
        }

        internal void Hide(bool bare)
        {
            if(!skin) skin=GetComponent<Renderer>();
            if(skin && skin.forceRenderingOff!=bare) skin.forceRenderingOff=bare;
        }

        // Copied figures bring their hands along, whose side is only in the name.
        internal PilotBody Owner
        {
            get
            {
                if(asked==PilotBody.Changes) return owner;
                asked=PilotBody.Changes;
                Left=name.StartsWith("Left",StringComparison.Ordinal) || Working && transform.parent && transform.parent.name.StartsWith("Left",StringComparison.Ordinal);
                return owner=PilotBody.Whose(transform);
            }
        }

        // Where the wrist of the glove would be, and how the palm lies.
        internal void Read(out Vector3 at,out Quaternion palm,out float size)
        {
            if(!Working)
            {
                if(!cast) cast=GetComponent<MeshFilter>();
                var mesh=cast.sharedMesh;
                if(mesh!=known) { known=mesh; Open=Shut=Glove.ShapeOf(mesh); Closed=0; }
            }
            at=Working?transform.position:transform.TransformPoint(-Glove.Grip(Glove.Shape.Handle).position);
            palm=transform.rotation;
            size=Abs(transform.lossyScale.y);
        }
    }

    // The man himself on the joints of a suit. SuitRig, a seat or a saddle move the
    // suit as before, seen or unseen. He has legs and arms of his own length, so he
    // puts his soles where its boots stand and his hands where its gloves hold on,
    // and works out his own knees and elbows between them.
    [DefaultExecutionOrder(450)]
    internal sealed class PilotBody : MonoBehaviour
    {
        // Where he is not reaching for anything his arms hang as arms do. The suit holds
        // its sleeves out in front. Left, then right, each with X away from the body:
        // nobody's arms are mirror images. The forearms lead out a little, or the
        // fingertips would be in his shorts.
        static readonly Vector3[] HangUpper={new Vector3(.150f,-.985f,-.100f).normalized,new Vector3(.170f,-.985f,-.120f).normalized},
            HangFore={new Vector3(.085f,-.970f,.150f).normalized,new Vector3(.070f,-.970f,.200f).normalized}, HangThumb={new(-.30f,.05f,.95f),new(-.18f,.05f,.98f)};
        static readonly Vector3 Eyes=new(0,1.4f,.1f);
        const float Rise=.083f, Sole=.171f;

        static readonly Dictionary<Transform,PilotBody> figures=new();
        internal static int Changes { get; private set; }
        static PilotBody local;
        static Expedition player;

        // The player at this machine stands there without a suit.
        internal static bool IsBare(Transform suit) => suit.TryGetComponent<PilotBody>(out var wearer) && wearer.outfit==Outfit.None;
        internal static bool Undressed => local && local.outfit==Outfit.None;
        // In everyday clothes his own hands come out of the sleeves and his own head out of the collar.
        bool Clad => outfit==Outfit.Clothes;

        [SerializeField] Outfit outfit=Outfit.Field;
        // Degrees that the neck of the suit is already bent back in a chair.
        [SerializeField] float reclined;

        ManModel man;
        Transform frame, torso, chestPart, helmet, root;
        readonly Transform[] bones=new Transform[ManModel.Bones];
        readonly Pose[] pose=new Pose[ManModel.Bones];
        readonly float[] scale=new float[ManModel.Bones];
        // Close by and from some way off, each with a renderer of its own on the same bones.
        // HelmetMirror draws in LateUpdate, before Unity skins again. A mesh swapped in that
        // frame no longer fits the skinned one, and Unity stops drawing it.
        readonly SkinnedMeshRenderer[] body=new SkinnedMeshRenderer[2], head=new SkinnedMeshRenderer[2], arms=new SkinnedMeshRenderer[2], hands=new SkinnedMeshRenderer[2];
        SkinnedMeshRenderer glimpse;
        readonly bool[] sleeved={true,true}, lap=new bool[2];
        MeshRenderer chest, dome;
        MeshRenderer[] parts;
        readonly Limb[] limbs=new Limb[2];
        uint worn;
        int level;

        sealed class Limb
        {
            internal int Side;
            internal Transform Arm, Elbow, Wrist, Thigh, Knee, Ankle;
            internal readonly Quaternion[] Bends=new Quaternion[3*ManModel.Digits];
            // How far the hand has left the hip for whatever it works on.
            internal float Busy;
            internal Vector3 At;
            internal Quaternion Palm=Quaternion.identity;
        }

        // ---------------------------------------------------------------- outfits

        internal static void Install(Expedition game)
        {
            player=game;
            local=null;
            figures.Clear();
            Changes++;
            if(!game.suit) return;
            local=On(game.suit);
        }

        // For every figure that wears something. None shows the man, a suit hides him.
        internal static void Wear(Transform figure,Outfit outfit)
        {
            if(!figure) return;
            // A suit on a hanger has no joints and nobody in it.
            foreach(var spine in figure.GetComponentsInChildren<Transform>(true))
                if(spine.name=="Spine" && spine.parent) On(spine.parent).Dress(outfit);
        }

        // One forearm and hand of the man while the rest of him is still dressed.
        internal static void Bare(Transform figure,bool left,bool shown)
        {
            if(!figure) return;
            foreach(var man in figure.GetComponentsInChildren<PilotBody>(true)) man.sleeved[left?0:1]=!shown;
        }

        // How far a chair bends the neck of whoever sits in it.
        internal static void Recline(Transform suit,float degrees) => On(suit).reclined=degrees;

        // Whether each hand at rest lies on a knee. The suit has thicker ones than he has.
        internal static void Lap(Transform suit,bool left,bool right) => (On(suit).lap[0],On(suit).lap[1])=(left,right);

        static PilotBody On(Transform suit) => suit.TryGetComponent<PilotBody>(out var man)?man:suit.gameObject.AddComponent<PilotBody>();

        internal static PilotBody Whose(Transform hand)
        {
            for(var t=hand;t;t=t.parent) if(figures.TryGetValue(t,out var man)) return man;
            return local;
        }

        void Dress(Outfit next)
        {
            if(outfit==Outfit.None && next!=Outfit.None)
            {
                // A copy may have been made while the first one wore nothing.
                foreach(var part in Parts())
                {
                    // A glove at work has put the hanging one away.
                    bool away=part && part.name.EndsWith("Glove",StringComparison.Ordinal) &&
                        HeldHand.All.Exists(h=>h.Working && h.Owner==this && h.Left==part.name.StartsWith("Left",StringComparison.Ordinal));
                    if(part && !away) part.forceRenderingOff=false;
                }
                foreach(var hand in HeldHand.All) if(hand.Owner==this) hand.Hide(false);
            }
            outfit=next;
            worn=0;
            if(isActiveAndEnabled) Follow();
        }

        void OnEnable()
        {
            // A copy of a figure knows none of its own joints yet, and its man still
            // hangs on those of the original.
            if(!root && transform.Find("Man") is {} old) { old.name="Gone"; Destroy(old.gameObject); }
            if(transform.parent && transform.Find("Spine")) figures[transform.parent]=this;
            Changes++;
            Follow();
        }

        void OnDisable()
        {
            if(transform.parent && figures.TryGetValue(transform.parent,out var man) && man==this) figures.Remove(transform.parent);
            Changes++;
        }

        void LateUpdate() => Follow();

        void Follow()
        {
            bool bare=outfit==Outfit.None, part=Clad || !sleeved[0] || !sleeved[1];
            if(!bare && !part && !root) return;
            if(!root && !Build()) return;
            Veil(bare);
            if(root.gameObject.activeSelf!=(bare || part)) root.gameObject.SetActive(bare || part);
            if(!bare && !part) return;
            Solve();
            for(int i=0;i<bones.Length;i++)
            {
                bones[i].SetLocalPositionAndRotation(pose[i].position,pose[i].rotation);
                bones[i].localScale=Vector3.one*scale[i];
            }
            Appear(bare);
        }

        // Everything that is drawn of the suit itself. In a chair the helmet hangs beside it.
        MeshRenderer[] Parts()
        {
            var mine=new List<MeshRenderer>(transform.GetComponentsInChildren<MeshRenderer>(true));
            var apart=transform.parent?transform.parent.Find("PilotHelmet"):null;
            if(apart) mine.AddRange(apart.GetComponentsInChildren<MeshRenderer>(true));
            return mine.ToArray();
        }

        bool Build()
        {
            torso=transform.Find("Spine");
            // A copy made to read its meshes stands in no frame.
            if(!torso || !transform.parent) return false;
            man=ManModel.Get();
            frame=transform.parent;
            chestPart=torso.Find("Chest");
            chest=chestPart?chestPart.GetComponent<MeshRenderer>():null;
            helmet=transform.Find("SuitHelmet");
            if(!helmet) helmet=frame.Find("PilotHelmet");
            if(helmet) dome=helmet.GetComponent<MeshRenderer>();
            for(int k=0;k<2;k++)
            {
                string side=k==0?"Left":"Right";
                var limb=limbs[k]=new Limb { Side=2*k-1 };
                limb.Arm=torso.Find(side+"Arm pivot");
                limb.Elbow=limb.Arm.Find(side+"Forearm pivot");
                limb.Wrist=limb.Elbow.Find(side+"Glove pivot");
                limb.Thigh=transform.Find(side+"Leg pivot");
                limb.Knee=limb.Thigh.Find(side+"Shin pivot");
                limb.Ankle=limb.Knee.Find(side+"Boot pivot");
            }
            parts=Parts();
            root=new GameObject("Man").transform;
            root.SetParent(transform,false);
            for(int i=0;i<bones.Length;i++)
            {
                bones[i]=new GameObject("Bone").transform;
                bones[i].SetParent(root,false);
                bones[i].localPosition=man.Pivot[i];
                scale[i]=1;
            }
            int layer=chest?chest.gameObject.layer:gameObject.layer;
            uint lit=chest?chest.renderingLayerMask:1;
            SkinnedMeshRenderer Skin(string name,Mesh mesh,Material[] coats,int on)
            {
                var skin=new GameObject(name){layer=on}.AddComponent<SkinnedMeshRenderer>();
                skin.transform.SetParent(root,false);
                skin.sharedMesh=mesh;
                skin.sharedMaterials=coats;
                skin.bones=bones;
                skin.rootBone=bones[0];
                skin.localBounds=new Bounds(Vector3.zero,Vector3.one*2.3f);
                skin.renderingLayerMask=lit;
                return skin;
            }
            for(int l=0;l<2;l++)
            {
                string far=l==0?"":" far";
                body[l]=Skin("Man body"+far,man.Shape(false,l),man.Coats(false),layer);
                head[l]=Skin("Man head"+far,man.Shape(true,l),man.Coats(true),layer);
                body[l].enabled=head[l].enabled=false;
            }
            for(int k=0;k<2;k++)
            {
                arms[k]=Skin("Man arm",man.Arm(2*k-1),man.Skin,layer);
                hands[k]=Skin("Man hand",man.Arm(2*k-1,true),man.Skin,layer);
            }
            // The washroom mirror has a layer that his own eyes do not look at.
            if(this==local)
            {
                glimpse=Skin("Man in the mirror",man.Shape(true,0),man.Coats(true),WetMirror.Silvered);
                glimpse.shadowCastingMode=ShadowCastingMode.Off;
            }
            return true;
        }

        // Nothing of the suit is drawn on a man without one, whoever switches its parts.
        void Veil(bool bare)
        {
            if(bare) foreach(var part in parts) if(part && !part.forceRenderingOff) part.forceRenderingOff=true;
            if(!bare) for(int k=0;k<2;k++) if(limbs[k].Busy>0) limbs[k].Busy=0;
            foreach(var hand in HeldHand.All) if(hand.Owner==this && hand.Holds) hand.Hide(bare || Clad || !sleeved[hand.Left?0:1]);
        }

        // The crowd draws his head and his idle hands. A face close by and a hand at work stay here.
        internal void Lend(bool lent,bool face,bool left,bool right)
        {
            if(!root) return;
            foreach(var skin in head) if(skin.forceRenderingOff!=(lent && !face)) skin.forceRenderingOff=lent && !face;
            for(int k=0;k<2;k++)
            {
                bool away=lent && !(k==0?left:right);
                if(hands[k].forceRenderingOff!=away) hands[k].forceRenderingOff=away;
            }
        }

        void Appear(bool bare)
        {
            var view=player?player.eyes:null;
            bool own=this==local;
            bool outside=!dome || dome.shadowCastingMode!=ShadowCastingMode.ShadowsOnly;
            int detail=0;
            if(view && !(own && !outside))
            {
                float far=(view.transform.position-root.position).magnitude*Tan(view.fieldOfView*.5f*Deg2Rad);
                detail=far>(level==0?4.6f:4.2f)?1:0;
            }
            level=detail;
            var shade=outside?ShadowCastingMode.On:ShadowCastingMode.ShadowsOnly;
            for(int l=0;l<2;l++)
            {
                bool seen=bare && l==level, faced=(bare || Clad) && l==level;
                if(body[l].enabled!=seen) body[l].enabled=seen;
                if(head[l].enabled!=faced) head[l].enabled=faced;
                if(head[l].shadowCastingMode!=shade) head[l].shadowCastingMode=shade;
            }
            for(int k=0;k<2;k++)
            {
                if(arms[k].enabled==(bare || Clad || sleeved[k])) arms[k].enabled=!bare && !Clad && !sleeved[k];
                if(hands[k].enabled!=Clad) hands[k].enabled=Clad;
            }
            // A ship without that mirror never took the layer from his eyes.
            bool met=glimpse && (bare || Clad) && !outside && view && (view.cullingMask & 1<<WetMirror.Silvered)==0;
            if(glimpse && glimpse.enabled!=met) glimpse.enabled=met;
            // Breath, rain, snow and the line he waded to, as for the suit.
            uint value=chest?chest.GetShaderUserValue() & ~(1u<<25):1u<<31;
            if(value==worn) return;
            worn=value;
            foreach(var skin in body) skin.SetShaderUserValue(value);
            foreach(var skin in head) skin.SetShaderUserValue(value);
            if(glimpse) glimpse.SetShaderUserValue(value);
            foreach(var arm in arms) arm.SetShaderUserValue(value);
            foreach(var hand in hands) hand.SetShaderUserValue(value);
        }

        // ---------------------------------------------------------------- posture

        // A turn that brings one bone and the way its joint folds onto another pair.
        static Quaternion Along(Vector3 bone,Vector3 fold) => Quaternion.LookRotation(bone,fold);

        // The joints of the suit in the frame of its wearer, from the soles up.
        Quaternion back;
        Vector3 origin;
        float unit;
        Vector3 At(Transform t) => back*(t.position-origin)/unit;
        Quaternion Turn(Transform t) => back*t.rotation;
        void Set(int bone,Vector3 at,Quaternion turn,float size=1) { pose[bone]=new Pose(at,turn); scale[bone]=size; }
        Vector3 On(int bone,int of) => pose[of].position+pose[of].rotation*(man.Pivot[bone]-man.Pivot[of]);

        void Solve()
        {
            unit=frame.lossyScale.x;
            root.SetPositionAndRotation(transform.position,frame.rotation);
            root.localScale=Vector3.one*(unit/Max(1e-4f,transform.lossyScale.x));
            back=Quaternion.Inverse(frame.rotation);
            origin=transform.position;
            var trunk=Turn(torso);
            if(Clad) { Collared(trunk); return; }
            var hips=.5f*(At(limbs[0].Thigh)+At(limbs[1].Thigh));
            // Standing, a man in socks carries his hips higher than the suit with its thick
            // soles. In a chair he sits where it sits.
            float upright=0;
            float low=float.PositiveInfinity;
            foreach(var l in limbs)
            {
                upright+=.5f*SmoothStep(0,1,InverseLerp(.62f,.97f,(At(l.Thigh)-At(l.Knee)).normalized.y));
                low=Min(low,(At(l.Ankle)-Turn(l.Ankle)*new Vector3(0,Sole,0)).y);
            }
            upright=Max(upright,SmoothStep(0,1,InverseLerp(.68f,.80f,hips.y-low)));
            var seat=hips+new Vector3(0,Rise*upright,0)+.7f*(At(torso)-hips);
            var pivot=man.Pivot;
            int thighL=ManModel.Of(-1,ManModel.Thigh), thighR=ManModel.Of(1,ManModel.Thigh);
            var middle=.5f*(pivot[thighL]+pivot[thighR]);
            var pelvis=Quaternion.Slerp(Quaternion.identity,trunk,.45f);

            // Both feet have to reach the ground.
            float thigh=(pivot[thighL+1]-pivot[thighL]).magnitude, shin=(pivot[thighL+2]-pivot[thighL+1]).magnitude;
            float give=0, spare=.16f;
            foreach(var l in limbs)
            {
                var to=Sock(l,out _)-(seat+pelvis*(pivot[ManModel.Of(l.Side,ManModel.Thigh)]-middle));
                float High(float reach) => Sqrt(Max(0,reach*reach-to.x*to.x-to.z*to.z));
                give=Max(give,-to.y-High(thigh+shin-.006f));
                spare=Min(spare,to.y+High(.988f*(thigh+shin)));
            }
            // The suit walks with its knees a little bent. He stands up straight on the leg that carries him.
            seat.y+=give>0?-Min(give,.16f):Clamp(low+middle.y-seat.y,0,Max(0,spare)*.85f)*upright;

            Set(ManModel.Pelvis,seat+pelvis*(pivot[ManModel.Pelvis]-middle),pelvis);
            Set(ManModel.Loin,On(ManModel.Loin,ManModel.Pelvis),Quaternion.Slerp(Quaternion.identity,trunk,.8f));
            Set(ManModel.Chest,On(ManModel.Chest,ManModel.Loin),trunk);
            var gaze=Gaze(trunk);
            Set(ManModel.Neck,On(ManModel.Neck,ManModel.Chest),Quaternion.Slerp(trunk,gaze,.42f));
            Set(ManModel.Head,On(ManModel.Head,ManModel.Neck),gaze);

            foreach(var l in limbs) Leg(l,thigh,shin);
            foreach(var l in limbs) Reach(l);
        }

        // Between the shoulders of the suit at rest.
        static readonly Vector3 Yoke=new(0,1.343f,-.008f);

        // The jacket, the sleeves and the trousers are the suit's. He fills the collar and the cuffs.
        void Collared(Quaternion trunk)
        {
            var middle=.5f*(At(limbs[0].Arm)+At(limbs[1].Arm));
            Set(ManModel.Chest,middle+trunk*(man.Pivot[ManModel.Chest]+ManModel.Fitted-Yoke),trunk);
            var gaze=Gaze(trunk);
            Set(ManModel.Neck,On(ManModel.Neck,ManModel.Chest),Quaternion.Slerp(trunk,gaze,.42f));
            Set(ManModel.Head,On(ManModel.Head,ManModel.Neck),gaze);
            foreach(var l in limbs) Cuffed(l);
        }

        // His hand is where the glove of the suit would be, on whatever that one holds.
        void Cuffed(Limb l)
        {
            int collar=ManModel.Of(l.Side,ManModel.Collar);
            var pivot=man.Pivot;
            float side=l.Side, size=1, closed=0;
            var held=Holding(l);
            Vector3 to=l.Wrist.position;
            var lies=l.Wrist.rotation*Glove.Rest(side<0);
            Glove.Shape open=Glove.Shape.Relaxed, shut=open;
            if(held)
            {
                held.Read(out to,out lies,out size);
                (open,shut,closed)=(held.Open,held.Shut,held.Closed);
                size/=unit;
            }
            var palm=back*lies;
            var wrist=back*(to-origin)/unit+palm*(size*new Vector3(side*man.Wrist.x,man.Wrist.y,man.Wrist.z));
            var shoulder=At(l.Arm);
            var chestTurn=pose[ManModel.Chest].rotation;
            Set(collar,On(collar,ManModel.Chest),chestTurn);
            // Only its end is seen, so the forearm is laid back from the wrist through the middle
            // of the cuff. A grip holds the wrist a little beside the end of the sleeve.
            float lower=(pivot[collar+4]-pivot[collar+2]).magnitude*size;
            var elbow=wrist-(wrist-Vector3.Lerp(At(l.Wrist),At(l.Elbow),.3f)).normalized*lower;
            man.Close(open,shut,closed,l.Bends);
            if(!held && lap[side<0?0:1]) man.Flatten(Spread,l.Bends);
            Arm(l,shoulder,elbow,wrist,palm,chestTurn,size,size,held);
        }

        HeldHand Holding(Limb l)
        {
            HeldHand held=null;
            foreach(var h in HeldHand.All) if(h.Holds && h.Left==l.Side<0 && h.Owner==this) held=h;
            return held;
        }

        void Leg(Limb l,float a,float b)
        {
            var pivot=man.Pivot;
            int hip=ManModel.Of(l.Side,ManModel.Thigh);
            var from=On(hip,ManModel.Pelvis);
            var ankle=Sock(l,out var foot);
            var bend=At(l.Knee)-Vector3.Lerp(At(l.Thigh),At(l.Ankle),.55f);
            var ahead=foot*Vector3.forward;
            bend=bend.sqrMagnitude>.0009f?bend.normalized+.15f*ahead:ahead;
            Two(from,ankle,a,b,bend,out var knee,out var end);
            var bind=Bow(pivot[hip],pivot[hip+1],pivot[hip+2],Vector3.forward);
            var fold=Bow(from,knee,end,bend);
            var up=Along(knee-from,fold)*Quaternion.Inverse(Along(pivot[hip+1]-pivot[hip],bind));
            var low=Along(end-knee,fold)*Quaternion.Inverse(Along(pivot[hip+2]-pivot[hip+1],bind));
            Set(hip,from,up);
            Set(hip+1,knee,low);
            Set(hip+2,end,foot);
            Set(hip+3,end+foot*(pivot[hip+3]-pivot[hip+2]),foot);
        }

        // The way a knee points, square to the line of the leg.
        static Vector3 Bow(Vector3 a,Vector3 b,Vector3 c,Vector3 otherwise)
        {
            var line=(c-a).normalized;
            var out_=Vector3.ProjectOnPlane(otherwise,line);
            return out_.sqrMagnitude>1e-8f?out_.normalized:Vector3.ProjectOnPlane(Vector3.forward,line).normalized;
        }

        static void Two(Vector3 from,Vector3 to,float a,float b,Vector3 pole,out Vector3 joint,out Vector3 end)
        {
            var line=to-from;
            float span=Clamp(line.magnitude,Abs(a-b)+.02f,a+b-.0015f);
            var axis=line.sqrMagnitude>1e-8f?line.normalized:Vector3.down;
            float along=(a*a-b*b+span*span)/(2*span);
            var out_=Vector3.ProjectOnPlane(pole,axis).normalized;
            joint=from+axis*along+out_*Sqrt(Max(0,a*a-along*along));
            end=from+axis*span;
        }

        // His ankle in a sock that stands where the sole of the boot stands.
        Vector3 Sock(Limb l,out Quaternion foot)
        {
            foot=Turn(l.Ankle);
            return At(l.Ankle)+foot*new Vector3(0,man.Pivot[ManModel.Of(l.Side,ManModel.Foot)].y-Sole,0);
        }

        // Where he looks. His own eyes are the camera. Of others the suit tells only how
        // far its neck gives, a small part of what the head inside it does.
        Quaternion Gaze(Quaternion trunk)
        {
            var level=Quaternion.Slerp(Quaternion.identity,trunk,.18f);
            if(this==local && player && !player.Exterior && (player.eyes.transform.position-frame.TransformPoint(Eyes)).sqrMagnitude<.16f)
            {
                var look=back*player.eyes.transform.forward;
                float yaw=Clamp(Atan2(look.x,look.z)*Rad2Deg,-68,68), pitch=Clamp(-Asin(Clamp(look.y,-1,1))*Rad2Deg,-42,48);
                return Quaternion.Euler(pitch,yaw,0);
            }
            if(!helmet || !chestPart) return level;
            var nod=back*(helmet.rotation*Quaternion.Inverse(chestPart.rotation))*frame.rotation;
            nod.ToAngleAxis(out float angle,out var axis);
            if(angle>180) angle-=360;
            float given=(angle*axis.x-reclined)/SuitRig.NeckGive;
            return level*Quaternion.Euler(Clamp(float.IsFinite(given)?given:0,-38,43)*.85f,0,0);
        }

        // On his own knees each finger straightens until it lies on the shorts, index to
        // little finger, then the thumb. Relaxed ones reach through the cloth. Fitted
        // together with Plump and the tilt in PilotSeat. body-table on Dray measures them.
        static readonly float[] Spread={.70f,.95f,.70f,.20f,.75f};
        // How much thicker the thigh in shorts is there than the bare one below.
        const float Plump=.031f;

        // A hand at rest lies on his thigh and not in it.
        Vector3 Clear(Limb l,Vector3 hand)
        {
            int hip=ManModel.Of(l.Side,ManModel.Thigh);
            Vector3 a=pose[hip].position, along=pose[hip+1].position-a;
            float t=Clamp01(Vector3.Dot(hand-a,along)/along.sqrMagnitude);
            var off=hand-(a+along*t);
            bool rests=lap[l.Side<0?0:1];
            float deep=Lerp(.098f,.070f,t)+.022f+(rests?Plump:0)-off.magnitude;
            if(deep<=0 && !rests) return Vector3.zero;
            // Up rather than sideways, or both would slip between his knees.
            var out_=(off.normalized+Vector3.up).normalized;
            return out_*(deep/Max(.5f,Vector3.Dot(out_,off.normalized)));
        }

        static Quaternion Mirror(Quaternion q) => new(q.x,-q.y,-q.z,q.w);

        void Reach(Limb l)
        {
            int collar=ManModel.Of(l.Side,ManModel.Collar), upper=collar+1, fore=collar+2, roll=collar+3, hand=collar+4;
            var pivot=man.Pivot;
            float side=l.Side, a=(pivot[fore]-pivot[upper]).magnitude, b=(pivot[hand]-pivot[fore]).magnitude;
            var chestTurn=pose[ManModel.Chest].rotation;
            var root_=pose[ManModel.Chest].position+chestTurn*(pivot[collar]-pivot[ManModel.Chest]);
            var shoulder=root_+chestTurn*(pivot[upper]-pivot[collar]);

            // As it hangs, with the swing that the sleeve would have.
            Vector3 Mine(Vector3 v) => new(side*v.x,v.y,v.z);
            var swing=Turn(l.Arm);
            var bent=Turn(l.Elbow);
            int own=side<0?0:1;
            Vector3 down=swing*Mine(HangUpper[own]), low=bent*Mine(HangFore[own]);
            if(this==local && player && outfit==Outfit.None)
            {
                var shake=player.Tremor;
                low=Quaternion.Euler(5*shake.y,0,side*4*shake.x)*low;
            }
            var elbow=shoulder+down*a;
            // Half dressed, the arm comes out of the sleeve.
            if(outfit!=Outfit.None) (elbow,low)=(At(l.Elbow),(At(l.Wrist)-At(l.Elbow)).normalized);
            var wrist=elbow+low*b;
            var fingers=(low+.10f*(bent*Vector3.forward)).normalized;
            var hang=Quaternion.LookRotation(fingers,bent*Mine(HangThumb[own]));
            var palm=hang;
            Glove.Shape open=Glove.Shape.Relaxed, shut=open;
            float closed=0, size=1;

            var held=Holding(l);
            bool laid=!held && Quaternion.Angle(l.Wrist.localRotation,Quaternion.identity)>.5f;
            if(held || laid)
            {
                Vector3 to;
                Quaternion lies;
                if(held)
                {
                    held.Read(out to,out lies,out size);
                    (open,shut,closed)=(held.Open,held.Shut,held.Closed);
                    size/=unit;
                }
                else
                {
                    to=l.Wrist.position;
                    lies=l.Wrist.rotation*Glove.Rest(side<0);
                }
                palm=back*lies;
                wrist=back*(to-origin)/unit+palm*(size*Mine(man.Wrist));
                if(laid) wrist+=Clear(l,wrist+palm*new Vector3(0,0,.085f));
                // A hand lets go of a rope and drops. One that has a tool has it at once.
                l.Busy=held && held.Working?MoveTowards(l.Busy,1,Time.deltaTime/.14f):1;
                (l.At,l.Palm)=(wrist,palm);
                if(l.Busy<1)
                {
                    float t=SmoothStep(0,1,l.Busy);
                    wrist=Vector3.Lerp(elbow+low*b,wrist,t);
                    palm=Quaternion.Slerp(hang,palm,t);
                }
            }
            else if(l.Busy>0)
            {
                l.Busy=MoveTowards(l.Busy,0,Time.deltaTime/.2f);
                float t=SmoothStep(0,1,l.Busy);
                wrist=Vector3.Lerp(wrist,l.At,t);
                palm=Quaternion.Slerp(palm,l.Palm,t);
            }
            bool reaching=l.Busy>0;
            var shrug=Quaternion.identity;
            if(reaching)
            {
                // His own eyes are closer to his shoulder than those of the suit were. In his
                // own view the arm comes up from where the sleeve did, clear of what he looks at.
                if(this==local && helmet && dome && dome.shadowCastingMode==ShadowCastingMode.ShadowsOnly) shoulder=Vector3.Lerp(shoulder,At(l.Arm),SmoothStep(0,1,l.Busy));
                // The shoulder goes along with a long reach, and only then the arm gives.
                float far=(wrist-shoulder).magnitude-.93f*(a+b);
                if(far>0)
                {
                    var moved=shoulder+(wrist-shoulder).normalized*Min(far,.055f);
                    shrug=Quaternion.FromToRotation(shoulder-root_,moved-root_);
                    shoulder=root_+shrug*(shoulder-root_);
                }
                var line=At(l.Wrist)-At(l.Arm);
                var pole=Vector3.ProjectOnPlane(At(l.Elbow)-At(l.Arm),line.normalized);
                if(pole.sqrMagnitude<.0004f) pole=chestTurn*new Vector3(side*.55f,-.8f,-.25f);
                float span=(wrist-shoulder).magnitude, stretch=Clamp(span/(a+b-.004f),1,1.6f);
                Two(shoulder,wrist,a*stretch,b*stretch,pole,out elbow,out _);
            }
            Set(collar,root_,shrug*chestTurn);
            float shape=reaching?SmoothStep(0,1,l.Busy):0;
            if(shape<1 && !held) { closed=0; }
            man.Close(open,shut,closed,l.Bends);
            if(shape<1 && held) { man.Close(Glove.Shape.Relaxed,open,shape,l.Bends); }
            if(laid && lap[side<0?0:1]) man.Flatten(Spread,l.Bends);
            Arm(l,shoulder,elbow,wrist,palm,chestTurn,1,size,held);
        }

        // Bones from the shoulder to the fingertips, whose bends are known. near is how thick
        // the forearm is, size how large the hand.
        void Arm(Limb l,Vector3 shoulder,Vector3 elbow,Vector3 wrist,Quaternion palm,Quaternion chestTurn,float near,float size,HeldHand held)
        {
            int collar=ManModel.Of(l.Side,ManModel.Collar), upper=collar+1, fore=collar+2, roll=collar+3, hand=collar+4;
            var pivot=man.Pivot;
            float side=l.Side, b=(pivot[hand]-pivot[fore]).magnitude;
            Vector3 Mine(Vector3 v) => new(side*v.x,v.y,v.z);
            Vector3 u=(elbow-shoulder).normalized, f=(wrist-elbow).normalized;
            var fold=Vector3.Cross(u,f);
            fold=fold.sqrMagnitude>1e-5f?fold.normalized:chestTurn*Vector3.left;
            Vector3 u0=(pivot[fore]-pivot[upper]).normalized, f0=(pivot[hand]-pivot[fore]).normalized, fold0=Vector3.Cross(u0,f0).normalized;
            var above=Along(u,fold)*Quaternion.Inverse(Along(u0,fold0));
            var below=Along(f,fold)*Quaternion.Inverse(Along(f0,fold0));
            Set(upper,shoulder,above);
            Set(fore,elbow,below,near);
            var bindPalm=side<0?Mirror(man.Palm):man.Palm;
            var end=palm*Quaternion.Inverse(bindPalm);
            // Half of the turn of the hand happens in the forearm.
            var twist=Quaternion.Inverse(below)*end;
            float d=twist.x*f0.x+twist.y*f0.y+twist.z*f0.z;
            var about=new Quaternion(d*f0.x,d*f0.y,d*f0.z,twist.w);
            about=about.x*about.x+about.y*about.y+about.z*about.z+about.w*about.w>1e-6f?about.normalized:Quaternion.identity;
            Set(roll,Vector3.Lerp(elbow,wrist,(pivot[roll]-pivot[fore]).magnitude/b),below*Quaternion.Slerp(Quaternion.identity,about,.6f),Lerp(near,size,.6f));
            Set(hand,wrist,end,size);

            if(held && held.Knuckles is {} turns)
                for(int k=0;k<ManModel.Digits;k++) l.Bends[3*k]=turns[k]*l.Bends[3*k];
            for(int k=0;k<ManModel.Digits;k++)
            {
                var chain=Quaternion.identity;
                var place=man.Joints[3*k];
                for(int j=3*k;j<3*k+3;j++)
                {
                    chain*=l.Bends[j];
                    var lies=palm*(side<0?Mirror(chain):chain);
                    Set(collar+ManModel.Finger+j,wrist+palm*(size*Mine(place-man.Wrist)),lies*Quaternion.Inverse(bindPalm),size);
                    if(j<3*k+2) place+=chain*(man.Joints[j+1]-man.Joints[j]);
                }
            }
        }

        // ---------------------------------------------------------------- the crowd

        // The man as he stands in the rest pose of the suit, cut up for the crowd's own bones.
        internal static IEnumerable<(Mesh mesh,int bone,Material[] coats)> Pieces(bool clothes=false)
        {
            if(!local || !local.root && !local.Build()) return null;
            var stand=new GameObject("Man at rest").transform;
            stand.gameObject.SetActive(false);
            var suit=new GameObject("Suit").transform;
            suit.SetParent(stand,false);
            Transform Joint(string name,Transform parent,int bone)
            {
                var t=new GameObject(name).transform;
                t.SetParent(parent,false);
                t.position=SuitPose.Pivot(bone);
                return t;
            }
            var spine=Joint("Spine",suit,SuitPose.Chest);
            for(int k=0;k<2;k++)
            {
                string side=k==0?"Left":"Right";
                Joint(side+"Glove pivot",Joint(side+"Forearm pivot",Joint(side+"Arm pivot",spine,SuitPose.Arm+k),SuitPose.Forearm+k),SuitPose.Glove+k);
                Joint(side+"Boot pivot",Joint(side+"Shin pivot",Joint(side+"Leg pivot",suit,SuitPose.Leg+k),SuitPose.Shin+k),SuitPose.Boot+k);
            }
            var man=suit.gameObject.AddComponent<PilotBody>();
            man.Build();
            if(clothes) man.outfit=Outfit.Clothes;
            man.Solve();
            var bones=(Pose[])man.pose.Clone();
            Destroy(stand.gameObject);
            return ManModel.Get().Pieces(bones,bone =>
            {
                if(bone is ManModel.Neck or ManModel.Head) return SuitPose.Helmet;
                if(bone<5) return SuitPose.Chest;
                int k=(bone-5)/ManModel.Side, part=(bone-5)%ManModel.Side;
                if(clothes && part is ManModel.Fore or ManModel.Roll) return SuitPose.Glove+k;
                return k+(part switch
                {
                    ManModel.Collar=>SuitPose.Chest-k, ManModel.Upper=>SuitPose.Arm, ManModel.Fore or ManModel.Roll=>SuitPose.Forearm,
                    ManModel.Thigh=>SuitPose.Leg, ManModel.Shin=>SuitPose.Shin, ManModel.Foot or ManModel.Toes=>SuitPose.Boot, _=>SuitPose.Glove
                });
            },clothes);
        }
    }
}
