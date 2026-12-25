using UnityEngine;

namespace Heliopause
{
    // The exterior particle system stops at the pressure liner. Inside the
    // opening, sweep individual drops against the moving suit and cabin.
    sealed class HatchRain
    {
        const int Capacity = 256;
        readonly bool kestrel;
        float InnerLip => kestrel ? 2.57f : 1.59f;
        float HalfOpening => game.steps.HatchBounds.extents.z*game.HatchAperture;
        float ForwardJamb => kestrel ? KestrelWalk.Entrance+HalfOpening : -2.78f;
        readonly Expedition game;
        readonly CharacterController body;
        readonly BoxCollider liner;
        readonly float closedZ, pressurePlane;
        readonly RaycastHit[] hits = new RaycastHit[16];
        readonly System.Random random = new(713);
        readonly ParticleSystem spray, prints;
        readonly Material film;
        readonly ParticleSystem.Particle[] particles = new ParticleSystem.Particle[Capacity];
        readonly Drop[] drops = new Drop[Capacity];
        float rainCarry, dripCarry, stem, radiusSquared;
        Vector3 bodyCenter;
        int count;

        enum Kind { Rain, Drip, Splash }
        struct Drop
        {
            public Vector3 point, velocity;
            public float life, size;
            public Kind kind;
        }

        public int IngressCount { get; private set; }
        public int SillDrips { get; private set; }
        public int DeckHits { get; private set; }
        public int BodyHits { get; private set; }

        public HatchRain(Expedition game, BoxCollider liner, Material water)
        {
            this.game = game;
            kestrel=game.Model;
            this.liner = liner;
            body = game.GetComponent<CharacterController>();
            closedZ = game.hatch.position.z;
            pressurePlane = liner.center.x + .5f*liner.size.x;
            spray = RainContact.Droplets(liner.transform.parent,"Threshold rain",water,Capacity,.012f);
            film = new Material(water);
            film.SetFloat("_Runoff",2);
            prints = RainContact.Droplets(liner.transform.parent,"Wet deck",film,768,0);
            var fade = new Gradient();
            fade.SetKeys(new[]{new GradientColorKey(Color.white,0),new GradientColorKey(Color.white,1)},
                new[]{new GradientAlphaKey(1,0),new GradientAlphaKey(0,1)});
            var color = prints.colorOverLifetime;
            color.enabled = true;
            color.color = fade;
        }

        float Sample() => (float)random.NextDouble();

        // The leaf moves aft, exposing the forward jamb first. The leading
        // steel strike sits 20 mm proud of the inner seal in the shut pose.
        float Edge => kestrel ? KestrelWalk.Entrance-HalfOpening : Mathf.Max(-3.86f,-2.74f + game.hatch.position.z - closedZ);

        public bool Aperture(Vector3 p)
        {
            return p.x > pressurePlane-.035f && p.z > Edge && p.z < ForwardJamb && p.y > .025f && p.y < 2.03f;
        }

        // Continue the actual drops that reach the otherwise watertight
        // liner. A fast-moving drop may arrive between two hatch poses.
        public void Admit(Vector3 point, Vector3 velocity)
        {
            if(velocity.x>=0 || !Aperture(point)) return;
            point.x = pressurePlane;
            Emit(point,velocity,Kind.Rain);
        }

        void Emit(Vector3 point, Vector3 velocity, Kind kind)
        {
            if(count >= Capacity || kind==Kind.Splash && TouchesSuit(point,Vector3.zero)) return;
            drops[count++] = new Drop
            {
                kind = kind, point = point, velocity = velocity,
                size = kind == Kind.Splash ? .0035f+.005f*Sample() : .005f+.005f*Sample(),
                life = kind == Kind.Splash ? .07f+.13f*Sample() : .85f
            };
        }

        bool Hit(Vector3 from, Vector3 delta, out RaycastHit hit)
        {
            hit = default;
            float length = delta.magnitude;
            if(length < .00001f) return false;
            int n = Physics.RaycastNonAlloc(from,delta/length,hits,length,Physics.AllLayers,QueryTriggerInteraction.Ignore);
            for(int i=0;i<n;i++)
            {
                var candidate = hits[i];
                if(candidate.distance > length || candidate.collider==liner || candidate.collider==game.seal) continue;
                hit = candidate;
                length = candidate.distance;
            }
            return hit.collider;
        }

        void Feed(float dt, Vector3 velocity, float amount)
        {
            float width = ForwardJamb - Edge;
            if(width <= 0 || amount <= 0)
            {
                rainCarry = dripCarry = 0;
                return;
            }

            // Resolve sub-centimetre rain at the aperture at higher density
            // than the 56 m exterior emitter. Only incoming flux contributes.
            rainCarry += dt*amount*width*Mathf.Max(0,-velocity.x)*17;
            for(;rainCarry>=1;rainCarry--)
            {
                var p = new Vector3(kestrel?2.78f:2.065f,.044f+1.96f*Sample(),ForwardJamb-width*Sample());
                var upwind = -velocity.normalized*(kestrel ? 2.25f : 1.25f);
                if(!Hit(p+upwind,-upwind,out _)) Emit(p,velocity,Kind.Rain);
            }
            // Water collected by the exposed upper seal drains off its
            // inner edge, even during lulls in the crosswind.
            dripCarry += dt*amount*width*7;
            for(;dripCarry>=1;dripCarry--)
            {
                var p = new Vector3(kestrel?2.59f:1.61f,2.01f,ForwardJamb-width*Sample());
                if(!Hit(p,Vector3.up*.15f,out var lip) || lip.collider==body) continue;
                var v = new Vector3(-.27f+.022f*Mathf.Min(0,velocity.x),-.24f,.014f*velocity.z);
                Emit(lip.point+Vector3.down*.007f,v,Kind.Drip);
                SillDrips++;
            }
        }

        void Splash(RaycastHit hit, Vector3 v)
        {
            if(hit.collider==body)
            {
                BodyHits++;
                return;
            }
            var n = hit.normal;
            if(hit.point.x<InnerLip && n.y>.97f && hit.point.y>.01f && hit.point.y<.05f)
            {
                DeckHits++;
                // Place each wet mark on the struck deck panel or raised
                // aisle tread. The shader draws a short outward contact wave.
                prints.Emit(new ParticleSystem.EmitParams
                {
                    position = hit.point+Vector3.up*.00065f, velocity = Vector3.zero,
                    rotation = Sample()*360, startSize = .019f+.058f*Sample()*Sample(),
                    startLifetime = 3.7f+2.1f*Sample()
                },1);
            }
            Vector3 tangent = Vector3.ProjectOnPlane(v,n)*.05f;
            var u = Vector3.Cross(n,Mathf.Abs(n.y)>.8f ? Vector3.right : Vector3.up).normalized;
            var w = Vector3.Cross(u,n);
            for(int i=0;i<4;i++)
            {
                float a = Sample()*(2*Mathf.PI);
                var fan = (u*Mathf.Cos(a)+w*Mathf.Sin(a))*(.19f+1.1f*Sample());
                Emit(hit.point+n*.006f,fan+tangent+n*(.33f+.93f*Sample()),Kind.Splash);
            }
        }

        // A CharacterController query can miss part of the contact skin.
        // Sweep the complete visible capsule, including its rounded ends.
        bool TouchesSuit(Vector3 from, Vector3 delta)
        {
            var v = bodyCenter-from;
            float lateral = delta.x*delta.x+delta.z*delta.z;
            float t = lateral>0 ? Mathf.Clamp01((v.x*delta.x+v.z*delta.z)/lateral) : 0;
            var near = v-delta*t;
            if(near.x*near.x+near.z*near.z >= radiusSquared) return false;
            if(Mathf.Abs(near.y)<=stem) return true;
            v.y -= Mathf.Sign(near.y)*stem;
            t = delta.sqrMagnitude>0 ? Mathf.Clamp01(Vector3.Dot(v,delta)/delta.sqrMagnitude) : 0;
            return (v-delta*t).sqrMagnitude<radiusSquared;
        }

        bool Step(ref Drop drop, float dt, Vector3 down)
        {
            drop.life -= dt;
            if(drop.life<=0) return false;
            if(drop.point.x < InnerLip && drop.kind==Kind.Rain)
                drop.velocity *= Mathf.Exp(-4.2f*dt);
            drop.velocity += down*(9.81f*dt);
            Vector3 delta = drop.velocity*dt;
            if(TouchesSuit(drop.point,delta))
            {
                BodyHits++;
                return false;
            }
            if(Hit(drop.point,delta,out var hit))
            {
                if(drop.kind!=Kind.Splash) Splash(hit,drop.velocity);
                return false;
            }
            // Check the opening again where this step crosses the seal.
            // The leaf can move between particle emission and contact.
            if(drop.kind==Kind.Rain && drop.point.x>=pressurePlane && drop.point.x+delta.x<pressurePlane)
            {
                float t = (pressurePlane-drop.point.x)/delta.x;
                if(!Aperture(drop.point+delta*t)) return false;
                IngressCount++;
            }
            drop.point += delta;
            return true;
        }

        public void Tick(float dt, Vector3 down, Vector3 velocity, float amount)
        {
            Feed(dt,velocity,amount);
            if(count==0) return;
            bodyCenter = body.transform.TransformPoint(body.center);
            stem = .5f*body.height-body.radius;
            float radius = body.radius+.009f;
            radiusSquared = body.enabled ? radius*radius : 0;
            for(int i=count-1;i>=0;i--)
            {
                if(!Step(ref drops[i],dt,down)) drops[i] = drops[--count];
            }
            for(int i=0;i<count;i++)
            {
                ref var d = ref drops[i];
                particles[i] = new ParticleSystem.Particle
                {
                    position = d.point, velocity = d.velocity, startLifetime = 1, remainingLifetime = d.life,
                    startColor = new Color(1,1,1,Mathf.Min(1,d.life*20)), startSize = d.size
                };
            }
            spray.SetParticles(particles,count);
        }

        public void Dispose() => Object.Destroy(film);

        public void Clear()
        {
            count = 0;
            rainCarry = dripCarry = 0;
            if(spray) spray.Clear();
            if(prints) prints.Clear();
        }
    }
}
