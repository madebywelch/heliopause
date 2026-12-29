using UnityEngine;

namespace Heliopause
{
    // The exterior particle system stops at the pressure liner. Inside the
    // opening, sweep individual drops against the moving suit and cabin.
    sealed class HatchRain
    {
        const int Capacity = 256;
        readonly bool kestrel,stern,heron;
        readonly Bounds lockFrame;
        // The Heron's plug travels forward, past a 32 mm stop around the opening.
        const float Stop=.032f;
        // The side the door opens to. Everything across it counts outboard.
        readonly int side=1;
        float InnerLip => heron ? pressurePlane : side<0 ? 2.40f : kestrel ? 2.57f : 1.59f;
        float ForwardJamb => heron ? Mathf.Min(lockFrame.max.z-Stop,lockFrame.min.z+game.hatch.localPosition.z) :
            kestrel ? game.steps.HatchBounds.max.z : -2.78f;
        readonly Expedition game;
        readonly CharacterController body;
        readonly BoxCollider liner;
        readonly float closedZ, pressurePlane, sill;
        readonly Vector2 portal;
        RaycastHit[] hits = new RaycastHit[16];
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

        public HatchRain(Expedition game, BoxCollider liner, Material water, bool stern=false)
        {
            this.game = game;
            this.stern = stern;
            kestrel=game.Model;
            this.liner = liner;
            body = game.GetComponent<CharacterController>();
            closedZ = game.hatch.position.z;
            if(!stern && kestrel)
            {
                var ship=game.ObservedHull;
                side=ship.Entry.Out;
                heron=ship==ShipType.Heron;
                if(heron)
                {
                    var opening=ShipPlan.Load(ship.Plan).Door(ship.Air.Leaf(ShipAir.Control.Hatch));
                    lockFrame=new Bounds(opening.center,opening.size);
                }
            }
            sill = game.ObservedRamp?.Sill.z ?? game.ObservedHull.Aft.Sill.z;
            portal = game.ObservedRamp?.Portal ?? new Vector2(1.90f,2.60f);
            pressurePlane = stern ? sill : side*liner.center.x + .5f*liner.size.x;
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

        // One leaf slides aft. Its leading seal is 837 mm forward of the
        // pivot (Game/boarding.py), clearing the strike after 21 mm of travel.
        float Edge => heron ? lockFrame.min.z+Stop : side<0 ? Mathf.Max(game.steps.HatchBounds.min.z, game.steps.HatchBounds.max.z + game.hatch.localPosition.z) :
            kestrel ? Mathf.Max(game.steps.HatchBounds.min.z, game.hatch.position.z + .837f)
            : Mathf.Max(-3.86f,-2.74f + game.hatch.position.z - closedZ);

        public bool Aperture(Vector3 p)
        {
            if(stern)
                return game.ObservedRamp is SternGate ramp && ramp.Aperture>0 &&
                    Mathf.Abs(p.z-pressurePlane)<.035f && Mathf.Abs(p.x)<portal.x && p.y>.02f && p.y<portal.y;
            return p.x*side > pressurePlane-.035f && p.z > Edge && p.z < ForwardJamb &&
                (heron ? HeronWalls.Gasket(p)<-Stop : p.y > .025f && p.y < 2.03f);
        }

        // Continue the actual drops that reach the otherwise watertight
        // liner. A fast-moving drop may arrive between two hatch poses.
        public void Admit(Vector3 point, Vector3 velocity)
        {
            if((stern ? velocity.z<=0 : velocity.x*side>=0) || !Aperture(point)) return;
            if(stern) point.z=pressurePlane;
            else point.x = pressurePlane*side;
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
            var ray = new Ray(from,delta);
            int n = DrawnFaces.Obstacles(ray,length,Physics.AllLayers,ref hits);
            for(int i=0;i<n;i++)
            {
                var candidate = hits[i];
                if(candidate.distance > length || candidate.collider==liner || candidate.collider==game.seal) continue;
                if(stern && candidate.collider==game.ObservedRamp?.Interlock) continue;
                if(game.Foam?.Drawn is { } drawn && !drawn.Refine(ray,length,ref candidate)) continue;
                hit = candidate;
                length = candidate.distance;
            }
            return hit.collider;
        }

        // Follow the wind backwards from the stern to test the actual
        // hood, folding leaf and extended deck before admitting a drop.
        void SternFlow(float dt,Vector3 velocity,float amount)
        {
            float opening=game.ObservedRamp?.Aperture??0;
            if(opening<=0 || amount<=0)
            {
                rainCarry=dripCarry=0;
                return;
            }
            float width=(2*portal.x-.01f)*opening;
            rainCarry+=dt*amount*width*Mathf.Max(0,velocity.z)*17;
            var upwind=-velocity.normalized*7.8f;
            for(;rainCarry>=1;rainCarry--)
            {
                var p=new Vector3((2*portal.x-.01f)*(Sample()-.5f),.035f+(portal.y-.05f)*Sample(),pressurePlane-.025f);
                if(!Hit(p+upwind,-upwind,out _)) Emit(p,velocity,Kind.Rain);
            }
            dripCarry+=dt*amount*width*7;
            for(;dripCarry>=1;dripCarry--)
            {
                var p=new Vector3((2*portal.x-.01f)*(Sample()-.5f),portal.y-.07f,pressurePlane-.016f);
                if(!Hit(p,Vector3.up*.19f,out var lip) || lip.collider==body) continue;
                Emit(lip.point+Vector3.down*.007f,new Vector3(.014f*velocity.x,-.24f,.022f*velocity.z),Kind.Drip);
                SillDrips++;
            }
        }

        void Feed(float dt, Vector3 velocity, float amount)
        {
            if(stern)
            {
                SternFlow(dt,velocity,amount);
                return;
            }
            float jamb=ForwardJamb, width=jamb-Edge;
            if(width <= 0 || amount <= 0)
            {
                rainCarry = dripCarry = 0;
                return;
            }

            // Resolve sub-centimetre rain at the aperture at higher density
            // than the 40 m exterior emitter. Only incoming flux contributes.
            rainCarry += dt*amount*width*Mathf.Max(0,-velocity.x*side)*17;
            for(;rainCarry>=1;rainCarry--)
            {
                var p = heron ? new Vector3(lockFrame.max.x+.04f,Mathf.Lerp(lockFrame.min.y+.04f,lockFrame.max.y-.04f,Sample()),jamb-width*Sample()) :
                    new Vector3(side<0?-2.72f:kestrel?2.78f:2.065f,.044f+1.96f*Sample(),jamb-width*Sample());
                if(heron && !Aperture(p)) continue;
                var upwind = -velocity.normalized*(kestrel ? 2.25f : 1.25f);
                if(!Hit(p+upwind,-upwind,out _)) Emit(p,velocity,Kind.Rain);
            }
            // Water collected by the exposed upper seal drains off its
            // inner edge, even during lulls in the crosswind.
            dripCarry += dt*amount*width*7;
            for(;dripCarry>=1;dripCarry--)
            {
                var p = heron ? new Vector3(pressurePlane+.02f,lockFrame.max.y-.08f,jamb-width*Sample()) :
                    new Vector3(side<0?-2.42f:kestrel?2.59f:1.61f,side<0?2.10f:2.01f,jamb-width*Sample());
                if(heron && !Aperture(p)) continue;
                if(!Hit(p,Vector3.up*.15f,out var lip) || lip.collider==body) continue;
                var v = new Vector3(side*(-.27f+.022f*Mathf.Min(0,velocity.x*side)),-.24f,.014f*velocity.z);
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
            bool deck=heron ? Mathf.Abs(hit.point.y-HeronWalls.Deck)<.035f : hit.point.y>.01f && hit.point.y<.05f;
            if(Inside(hit.point) && n.y>.97f && deck)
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

        bool Inside(Vector3 point) => stern ? point.z>pressurePlane : point.x*side<InnerLip;

        bool Step(ref Drop drop, float dt, Vector3 down)
        {
            drop.life -= dt;
            if(drop.life<=0) return false;
            if(Inside(drop.point) && drop.kind==Kind.Rain)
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
            float outside=stern ? pressurePlane-drop.point.z : drop.point.x*side-pressurePlane;
            float advance=stern ? delta.z : -delta.x*side;
            if(drop.kind==Kind.Rain && outside>=0 && advance>outside)
            {
                float t=outside/advance;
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
