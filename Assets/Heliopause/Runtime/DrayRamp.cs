using UnityEngine;

namespace Heliopause
{
    // Two leaves and a lip. Folded, they stand in the stern as the hold's outer
    // door. The outer leaf leads on the way down, so its edge never digs in.
    sealed class DrayRamp : SternGate
    {
        // From this stroke on the leaves lie flat enough to stand on.
        internal const float Flat=.9f;
        // Degrees that the open ramp can follow the ground either way.
        const float Give=7;
        // A leaf reaches from its pin to its edge in the parked pose, where the
        // treads face each other: the inner one forward, the outer one aft.
        const float InnerTread=-8.456f, OuterTread=-8.824f, Low=-.17f, Edge=.05f, High=2.83f, HalfWidth=1.96f;

        readonly ShipRig rig;
        readonly Transform inner,outer,toe;
        readonly BoxCollider[] leaves;
        readonly string[] rams;
        readonly TouchPlate panel;
        readonly float inside;
        readonly float slope;
        readonly Collider[] near=new Collider[48];
        readonly RaycastHit[] surfaces=new RaycastHit[24];
        Matrix4x4 innerWas,outerWas;
        int motionFrame=-1;

        internal DrayRamp(ShipRig rig,bool contacts=true):base(contacts)
        {
            this.rig=rig;
            // The leaves belong to the hull's model. This only marks the gate.
            Root=rig.Root;
            inner=rig.Body("Ramp inner");
            outer=rig.Body("Ramp outer");
            toe=rig.Body("Ramp toe");
            rams=rig.Links("Ramp ram");
            var places=rig.Plan.Door("Ramp").panels;
            panel=new TouchPlate(rig.Root,places,Sign.Ramp,contacts);
            foreach(var place in places) inside=Mathf.Max(inside==0 ? float.NegativeInfinity : inside,place.position.z);
            slope=rig.Plan.ramp.slope;
            leaves=contacts ? new[]{ rig.Solid("Ramp inner","Ramp inner leaf"),rig.Solid("Ramp outer","Ramp outer leaf"),rig.Solid("Ramp toe","Ramp toe") } :
                System.Array.Empty<BoxCollider>();
            if(contacts) Bridge();
            Pose(0,slope);
        }

        // The plate over the hinge. Wheels would drop into the crevice that it covers.
        // Vehicles know the floor of a hold by its name.
        void Bridge()
        {
            var plate=new GameObject("Hold deck").AddComponent<BoxCollider>();
            plate.transform.SetParent(rig.Body("Ramp bridge"),false);
            // At full slope the first tread starts at z = -8.702. Overlap it
            // so both wheel rays cannot fall through the hinge together.
            plate.center=new(0,.01f,-8.55f);
            plate.size=new(3.68f,.036f,.32f);
        }

        private protected override float Duration => 7;
        private protected override float Level => slope;
        internal override Vector2 Foot => new(.18f,HalfWidth-.03f);
        internal override Vector3 Sill => rig.Plan.ramp.hinge;
        internal override float Switch => inside;
        internal static readonly Vector2 Opening=new(HalfWidth,High);
        internal override Vector2 Portal => Opening;
        public override bool Walkable => Progress>=Flat;
        public override BoxCollider Interlock => Safe && contacts ? leaves[0] : null;

        public override bool Blocked(Vector3 p) => Mathf.Abs(p.x)<2.27f && p.z is <-8.2f and >-15.2f && p.y is <2.9f and >-4;

        public override bool BlocksLowering(Vector3 feet)
        {
            if(!Blocked(feet) || feet.z>=Sill.z && feet.y>-.3f) return false;
            return !Walkable || !Tread(feet,inner.worldToLocalMatrix,outer.worldToLocalMatrix,out _);
        }

        // Which leaf carries these boots, looking no farther than a step.
        bool Tread(Vector3 feet,Matrix4x4 toInner,Matrix4x4 toOuter,out bool far)
        {
            var world=rig.Root.TransformPoint(feet);
            var a=toInner.MultiplyPoint3x4(world);
            var b=toOuter.MultiplyPoint3x4(world);
            far=a.y>High;
            if(Mathf.Abs(feet.x)>HalfWidth) return false;
            return far ? b.y>Edge-.3f && b.y<=High+.1f && Mathf.Abs(b.z-OuterTread)<.32f :
                a.y>=Low && Mathf.Abs(a.z-InnerTread)<.32f;
        }

        internal float TreadHeight(float z)
        {
            var tread=rig.Root.InverseTransformPoint(inner.TransformPoint(0,0,InnerTread));
            return tread.y+(z-tread.z)*Mathf.Tan(SlopeDegrees*Mathf.Deg2Rad);
        }

        internal override bool IsRider(Vector3 feet) => Walkable && !disposed &&
            Tread(feet,inner.worldToLocalMatrix,outer.worldToLocalMatrix,out _);

        internal override bool IsTread(in RaycastHit hit) => Walkable && !disposed && System.Array.IndexOf(leaves,hit.collider)>=0 &&
            Vector3.Dot(hit.normal,hit.transform==leaves[0].transform ? inner.forward : -outer.forward)>.9f;

        internal override bool SupportsWheels(Collider shape) => Walkable && System.Array.IndexOf(leaves,shape)>=0;

        internal override bool RiderMotion(Vector3 feet,out Vector3 carry)
        {
            carry=Vector3.zero;
            int frame=motionFrame;
            motionFrame=-1;
            if(frame<0 || Time.frameCount-frame>1 || disposed ||
                !Tread(feet,innerWas,outerWas,out bool far)) return false;
            var world=rig.Root.TransformPoint(feet);
            var now=far ? outer.TransformPoint(outerWas.MultiplyPoint3x4(world)) : inner.TransformPoint(innerWas.MultiplyPoint3x4(world));
            carry=rig.Root.InverseTransformPoint(now)-feet;
            return carry.sqrMagnitude>1e-12f;
        }

        public override bool Aim(Ray ray) => contacts && !disposed && Root.gameObject.activeInHierarchy && panel.Aim(ray,Expedition.HandReach);

        // Solid things in the way of the leaves, or the soil itself. The hull's
        // own boxes and the crew do not count, and only ground is a mesh.
        bool Touching(bool soil)
        {
            foreach(var leaf in leaves)
            {
                int count=Physics.OverlapBoxNonAlloc(leaf.transform.position,leaf.size*.5f,near,leaf.transform.rotation,
                    Physics.DefaultRaycastLayers,QueryTriggerInteraction.Ignore);
                if(count==near.Length) return true;
                for(int i=0;i<count;i++)
                {
                    var other=near[i];
                    if(other is CharacterController || other.transform.IsChildOf(rig.Root) ||
                        rig.Structure && other.transform.IsChildOf(rig.Structure)) continue;
                    if(soil==GroundBed.Terrain(other)) return true;
                }
            }
            return false;
        }

        // The ground is a skin, not a solid. A leaf wholly beneath it touches
        // nothing, so look for soil overhead along the outer leaf.
        bool Buried()
        {
            for(int i=0;i<4;i++)
            {
                var tread=outer.TransformPoint(new(0,Mathf.Lerp(Edge,High,i/3f),OuterTread));
                int count=Physics.RaycastNonAlloc(tread+rig.Root.up*9,-rig.Root.up,surfaces,9,
                    Physics.DefaultRaycastLayers,QueryTriggerInteraction.Ignore);
                for(int j=0;j<count;j++) if(GroundBed.Terrain(surfaces[j].collider)) return true;
            }
            return false;
        }

        bool Footing(Vector3 tip)
        {
            int count=Physics.RaycastNonAlloc(rig.Root.TransformPoint(tip+Vector3.up*.2f),-rig.Root.up,surfaces,.5f,
                Physics.DefaultRaycastLayers,QueryTriggerInteraction.Ignore);
            for(int i=0;i<count;i++)
                if(HullSweep.Firm(surfaces[i].collider) && Vector3.Dot(rig.Root.up,surfaces[i].normal)>.74f) return true;
            return false;
        }

        internal override bool Fit(out float fitted,bool flight=false)
        {
            fitted=slope;
            Footed=false;
            Physics.SyncTransforms();
            try
            {
                // Everything the leaves pass on their way down.
                for(int i=2;i<=10;i++)
                {
                    Apply(i*.1f,slope-Give);
                    if(Touching(false)) return false;
                }
                if(flight) return true;
                // Down until the lip meets the ground, as far as the rams go.
                bool Grounded(float angle)
                {
                    Apply(1,angle);
                    return Touching(true) || Buried();
                }
                float lower=slope-Give, upper=slope+Give;
                if(Grounded(lower)) upper=lower;
                else if(!Grounded(upper)) lower=upper;
                for(int i=0;i<12 && upper>lower;i++)
                {
                    float middle=(lower+upper)*.5f;
                    if(Grounded(middle)) upper=middle;
                    else lower=middle;
                }
                fitted=lower;
                Apply(1,lower);
                var tip=Lip();
                Footed=Footing(tip) && Footing(tip+Vector3.back*.12f);
                return true;
            }
            finally { Apply(Progress,SlopeDegrees); }
        }

        Vector3 Lip() => rig.Root.InverseTransformPoint(toe.TransformPoint(new(0,Edge,-8.80f)));

        readonly Footprints.Bearing bearing=new();
        // Two nearly equal leaves share the old gate's mass between sill and toe.
        const float ToeKg=(520+170)*.5f;
        // Bottom edge of the steel wedge in dray/hull.py, above the solid box.
        internal static readonly Vector3 Heel=new(0,Edge,-8.776f);

        internal override void Bed(Expedition game,bool landed,float dt)
        {
            float before=Sunk;
            if(Open && landed)
            {
                var edge=toe.TransformPoint(Heel);
                var facing=Quaternion.LookRotation(-toe.up,-toe.forward);
                var swing=Tip-Sill;
                float load=ToeKg;
                if(game.TryGetComponent<Footprints>(out var land)) load+=land.Crossing(Root.TransformPoint(Sill),edge);
                Sunk=bearing.Press(game,new(edge+toe.up*Foot.x,facing,new(Foot.y,Foot.x),0,true,
                    Root.rotation*new Vector3(0,-1,swing.y/swing.z)),load,dt);
            }
            else
            {
                bearing.Lift(game,Safe ? 0 : 1);
                Sunk=0;
            }
            if(before!=Sunk || Sunk>0 && drawnChildren!=Children) Drape();
        }

        internal override void Depart(Expedition game)
        {
            bearing.Release(game);
            if(Sunk==0) return;
            Sunk=0;
            Drape();
        }

        internal override float Drop(Vector3 deck) => Sunk==0 || Mathf.Abs(deck.x)>HalfWidth || deck.z<Tip.z-.02f ? 0 :
            Sunk*Mathf.InverseLerp(Sill.z,Tip.z,deck.z);

        // Meshes are in the parked frame of each leaf. Swing only those about
        // the sill, leaving the tread, curbs and rider queries on the fitted pose.
        // A coarser set of meshes can arrive while the ship is standing still.
        int drawnChildren;
        int Children => inner.childCount+outer.childCount+toe.childCount;
        void Drape()
        {
            drawnChildren=Children;
            var turn=Quaternion.AngleAxis(-Mathf.Atan2(Sunk,Mathf.Abs(Tip.z-Sill.z))*Mathf.Rad2Deg,Vector3.right);
            var pin=Root.TransformPoint(Sill);
            Swing(inner);
            Swing(outer);
            Swing(toe);

            void Swing(Transform body)
            {
                var pivot=body.InverseTransformPoint(pin);
                var offset=pivot-turn*pivot;
                for(int i=0;i<body.childCount;i++)
                {
                    var child=body.GetChild(i);
                    if(child.TryGetComponent<MeshRenderer>(out _)) child.SetLocalPositionAndRotation(offset,turn);
                }
            }
        }

        void Apply(float progress,float degrees)
        {
            var folds=rig.Plan.ramp.schedule;
            int i=1;
            while(i<folds.Length-1 && folds[i].t<progress) i++;
            var (a,b)=(folds[i-1],folds[i]);
            float t=Mathf.InverseLerp(a.t,b.t,progress);
            // Only the last part of the stroke knows about the ground.
            float ground=(degrees-slope)*Mathf.SmoothStep(0,1,Mathf.InverseLerp(.5f,1,progress));
            float innerAngle=Mathf.Lerp(a.inner,b.inner,t)+ground;
            rig.Turn("Ramp inner",innerAngle);
            rig.Turn("Ramp outer",Mathf.Lerp(a.outer,b.outer,t));
            rig.Turn("Ramp toe",5*Mathf.InverseLerp(.86f,1,progress));
            // The short plate rests on the leaf, not the ground. Sample its
            // clearance at the actual hinge angle, including the slope correction.
            while(i>1 && folds[i-1].inner>innerAngle) i--;
            while(i<folds.Length-1 && folds[i].inner<innerAngle) i++;
            (a,b)=(folds[i-1],folds[i]);
            rig.Turn("Ramp bridge",Mathf.Lerp(a.bridge,b.bridge,Mathf.InverseLerp(a.inner,b.inner,innerAngle)));
            foreach(var ram in rams) rig.Follow(ram);
        }

        public override void Pose(float progress,float slopeDegrees)
        {
            if(disposed || !float.IsFinite(progress) || !float.IsFinite(slopeDegrees)) return;
            motionFrame=Walkable && progress>Progress ? Time.frameCount : -1;
            innerWas=inner.worldToLocalMatrix;
            outerWas=outer.worldToLocalMatrix;
            Progress=Mathf.Clamp01(progress);
            SlopeDegrees=Mathf.Clamp(slopeDegrees,slope-Give,slope+Give);
            Aperture=Mathf.SmoothStep(0,1,Mathf.InverseLerp(0,.45f,Progress));
            Apply(Progress,SlopeDegrees);
            Tip=Lip();
            if(Sunk>0) Drape();
            panel.Show(Progress);
        }
    }
}
