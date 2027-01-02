using System;
using System.Collections.Generic;
using System.IO;
using UnityEngine;
using UnityEngine.Rendering;
using static UnityEngine.Mathf;
using Object=UnityEngine.Object;
using Tool=Heliopause.Inventory.Tool;

namespace Heliopause
{
    // Stored in journeys and in two bits of each crew drop.
    internal enum FoamTint : byte { Cream, Coral, Blue, Green }

    // Sealing foam: the can in the hand, the stream, and every lump of it that
    // sits on a hull, on a home or on the ground, until it has dried and gone.
    internal sealed partial class FoamYard : IDisposable
    {
        // What one gulp of the can leaves where it lands.
        internal struct Drop
        {
            internal Vector3 At, Normal;
            internal float Seconds;
            internal bool Cold, Outer;
            internal FoamTint Tint;
        }
        struct Bead { internal FoamTint tint; internal Vector3 p, v; internal float age, wide; internal bool gap; internal int number; }
        struct Blob { internal FoamTint tint; internal Vector3 p, v; internal float r, age, seed, seconds; internal bool falls; }
        struct Flake { internal FoamTint tint; internal Vector3 p, v, axis; internal float turn, spin, size, age, floor; }

        const float Rate=75, Gulp=.06f, Reach=9;
        const int Clumps=90;
        readonly Expedition game;
        readonly List<FoamClump> clumps=new();
        readonly List<Bead> beads=new();
        readonly List<Blob> blobs=new();
        readonly List<Flake> flakes=new();
        readonly System.Random random=new(5);
        readonly RaycastHit[] hits=new RaycastHit[12];
        readonly CharacterController player;
        readonly AudioSource spray, squelch, cough;
        // The socket in the ship and at home where cans are filled.
        internal readonly FoamFiller Filler;
        // What is drawn aboard, inside of every drawer too.
        internal readonly DrawnFaces Drawn;
        Mesh jet, ball, chip;
        GameObject stream;
        MaterialPropertyBlock look;
        int sent;
        float owed, carry, rising, crumb;
        bool told, dry;
        float choke;
        int last=-1;
        internal IReadOnlyList<FoamClump> All => clumps;
        internal CrewFoam Wire;
        // Zero at rest, one with the valve open. The hand shakes with it.
        internal float Force { get; private set; }

        // What every can holds until T is pressed. Zero stays cream, old saves count on it.
        internal const FoamTint Usual=FoamTint.Blue;
        FoamTint selected=Usual;
        static readonly int Pigment=Shader.PropertyToID("_Pigment");
        internal static void Colour(MaterialPropertyBlock look,FoamTint tint) => look.SetVector(Pigment,Dye(tint));
        static Vector4 Dye(FoamTint tint) => tint switch
        {
            FoamTint.Coral=>new Vector4(1,.09f,.045f,1),
            FoamTint.Blue=>new Vector4(.04f,.35f,1,1),
            FoamTint.Green=>new Vector4(.08f,.86f,.24f,1),
            _=>Vector4.zero
        };

        static Material material;
        internal static Material Material
        {
            get
            {
                if(material) return material;
                var shader=Resources.Load<Shader>("Foam");
                if(!shader) Debug.LogError("Missing foam shader");
                return material=new Material(shader) { name="Sealing foam" };
            }
        }

        internal FoamYard(Expedition game)
        {
            this.game=game;
            Drawn=new DrawnFaces(game);
            player=game.GetComponent<CharacterController>();
            AudioSource Voice(string name,float far)
            {
                var source=new GameObject(name).AddComponent<AudioSource>();
                source.playOnAwake=false;
                source.spatialBlend=1;
                source.minDistance=.6f;
                source.maxDistance=far;
                source.dopplerLevel=0;
                return source;
            }
            spray=Voice("Foam can",25);
            spray.loop=true;
            float low=0, slow=0;
            spray.clip=CrashPlume.Synthesize("Foam can",3,(white,t)=>
            {
                low+=.34f*(white-low);
                slow+=.0016f*(white-slow);
                // It spits: gas and foam take turns in the nozzle.
                float spit=.55f+.45f*Sin(2*PI*17*t+9*Sin(2*PI*1.7f*t))*Clamp01(.5f+16*slow);
                return .8f*(white-low)*.35f*spit+.7f*low*spit;
            });
            squelch=Voice("Wet foam",20);
            float held=0;
            squelch.clip=CrashPlume.Synthesize("Wet foam",.5f,(white,t)=>
            {
                held+=.09f*(white-held);
                float f=1-t/.5f;
                return 2.6f*held*f*f*(.5f+.5f*Sin(2*PI*(46-60*t)*t));
            });
            cough=Voice("Empty can",18);
            float thin=0;
            cough.clip=CrashPlume.Synthesize("Empty can",.62f,(white,t)=>
            {
                // Three gasps of gas with nothing in it, each weaker.
                thin+=.45f*(white-thin);
                float beat=t*6.2f, k=Floor(beat), f=beat-k;
                return k>2 ? 0 : (white-thin)*.5f*Exp(-7*f)*(1-.28f*k)*Clamp01(f*40);
            });
            Voices((name,far)=>Voice(name,far));
            Filler=new FoamFiller(game);
            Application.onBeforeRender+=Late;
        }

        // The left button belongs to the can while it is in the hand.
        internal bool Ready => game.Pack.Held==Tool.Foam && Inventory.OnFoot(game);

        // --------------------------------------------------------------- frames

        int Deck => game.Crew?.Visiting==true ? game.Crew.Me.Aboard : FoamClump.Mine;

        // Where the deck of a ship lies in this machine's metres.
        bool Frame(int ship,out Vector3 at,out Quaternion turn)
        {
            at=Vector3.zero;
            turn=Quaternion.identity;
            if(ship==Deck) return true;
            var crew=game.Crew;
            return crew?.Active==true && crew.DeckPose(ship==FoamClump.Mine?crew.LocalPeer:ship,out at,out turn);
        }

        // Down as somebody at this point feels it, or nothing at all.
        Vector3 Pull(Vector3 at)
        {
            if(game.InOrbit) return game.Outside || Walls(at) ? Vector3.zero : 9.8f*Vector3.down;
            return Quaternion.Inverse(game.Rotation)*Vector3.down*Max(1.6f,(float)Orbit.GravityAt(0));
        }
        bool Walls(Vector3 at) => game.ObservedHull.Walls?.Outside(at+Vector3.down*.4f)==true;

        // What the surface belongs to: a hull, or the planet under it.
        int Owner(Collider what,Vector3 at)
        {
            if(Drawn.Aboard(what)) return Deck;
            if(Drawn.Home(what)) return FoamClump.Planet;
            var root=what.transform.root;
            if(root.name.StartsWith("Remote ",StringComparison.Ordinal) && game.Crew?.Active==true)
            {
                int best=FoamClump.Planet;
                float near=60;
                foreach(var p in game.Crew.Pilots)
                {
                    int ship=p.Peer==game.Crew.LocalPeer?FoamClump.Mine:p.Peer;
                    if(ship==Deck || !Frame(ship,out var pos,out _) || (pos-at).magnitude>=near) continue;
                    near=(pos-at).magnitude;
                    best=ship;
                }
                return best;
            }
            if(GroundBed.Terrain(what)) return FoamClump.Planet;
            if(game.InOrbit || !game.Outside) return Deck;
            bool hull=Abs(at.x)<9 && Abs(at.z)<23 && at.y is >-5 and <8 && root.name!="Homes";
            return hull ? Deck : FoamClump.Planet;
        }

        // ---------------------------------------------------------------- the can

        internal void Tick(Hands k,float dt)
        {
            // A new valve needs a moment, and the last foam hangs after.
            int slot=Slot();
            Filler.Tick(k,slot,dt);
            Drawn.Tick(Ready || beads.Count+blobs.Count>0);
            if(clumps.Count>0 || Ready) Drawn.Sync();
            Drawn.Homes(Ready || beads.Count+blobs.Count>0);
            bool free=Ready && !Filler.Waiting && !game.Pack.Open && !game.Paused && Filler.Held<=0;
            if(free && k?.Context is Ctx.Foot or Ctx.Space && k.Down(Act.FoamColour))
            {
                selected=selected switch
                {
                    FoamTint.Blue=>FoamTint.Coral,
                    FoamTint.Coral=>FoamTint.Green,
                    FoamTint.Green=>FoamTint.Cream,
                    _=>FoamTint.Blue
                };
                game.CrewNotice($"Sealing foam   {selected}",2);
            }
            bool on=free && !Filler.AtHolder && k?.Held(Act.Click)==true && game.Tools.Spout;
            bool empty=on && (slot<0 || game.Pack.Store.Slots[slot].Charge>=Items.Can);
            if(empty && !told)
            {
                told=true;
                choke=.5f;
                game.CrewNotice("Empty can. Fill it at the foam socket");
                cough.transform.position=game.Tools.Spout.position;
                cough.volume=.22f*game.Settings.cues;
                cough.Play();
                Drip();
            }
            if(!on) told=false;
            on&=!empty;
            choke=Max(0,choke-dt);
            // It coughs in the hand as well.
            float strain=choke>0 ? .6f*choke/.5f*Max(0,Sin(2*PI*6.2f*(.5f-choke))) : 0;
            Force=MoveTowards(Force,on?1:strain,dt*(on?9:6));
            if(on)
            {
                ref var can=ref game.Pack.Store.Slots[slot];
                can.Charge=Math.Min(Items.Can,can.Charge+dt);
                Spray(dt,(float)(1-can.Charge/Items.Can));
            }
            Tread();
            Fly(dt);
            Drift(dt);
            Fall(dt);
            Age(dt);
            Voice(on);
            if(!on && carry>0) carry=0;
        }

        // The can in the hand. A pointer in the open pack does not change it.
        internal int Slot()
        {
            if(game.Pack.Held!=Tool.Foam) return -1;
            var slots=game.Pack.Store.Slots;
            bool Has(int i) => (uint)i<(uint)slots.Length && slots[i].Item==Tool.Foam;
            if(!game.Pack.Open && Has(game.Pack.Selected)) last=game.Pack.Selected;
            else if(!Has(last)) last=Array.FindIndex(slots,s=>s.Item==Tool.Foam);
            return last;
        }
        internal float Level => Slot() is >=0 and int slot ? (float)(1-game.Pack.Store.Slots[slot].Charge/Items.Can) : 0;

        // The last of it hangs on the nozzle and falls.
        void Drip()
        {
            var from=game.Tools.Spout.position;
            var v=game.eyes.transform.forward*.35f;
            sent+=2;
            for(int i=0;i<3;i++) beads.Add(new Bead { tint=selected, p=from-v*(.012f*i), v=v*(1-.1f*i), number=sent++, wide=.7f-.15f*i });
            sent+=2;
        }

        void Spray(float dt,float left)
        {
            var eye=game.eyes.transform;
            var from=game.Tools.Spout.position;
            var to=eye.position+eye.forward*6;
            if(StreamHit(eye.position,eye.forward,Reach,out _,out var target,out _)) to=target;
            bool loose=Pull(from)==Vector3.zero;
            float speed=loose?3.4f:7.8f, t=Time.time;
            var way=to-from;
            // Close to a wall the can still points ahead and not back at the glove.
            if(Vector3.Dot(way,eye.forward)<.05f) way=eye.forward;
            float far=way.magnitude;
            way=way.normalized;
            // Held a little high against the drop.
            way-=Pull(from)*(.5f*Min(far,4)/(speed*speed));
            owed+=dt*Rate;
            int n=(int)owed;
            owed-=n;
            for(int i=0;i<n;i++)
            {
                // The first to leave is the farthest by now.
                float ahead=dt*(n-1-i)/n, at=t-ahead;
                float press=.72f+.42f*PerlinNoise(at*8.3f,.5f);
                bool gap=PerlinNoise(at*19,7.7f)<.17f+.3f*Clamp01(1-left*9);
                var side=eye.right*(PerlinNoise(at*6.1f,2)-.5f)+eye.up*(PerlinNoise(at*7.7f,4)-.5f)+.35f*Ball();
                var v=(way+side*.045f)*(speed*press);
                beads.Add(new Bead { tint=selected, p=from+v*ahead, v=v, gap=gap, number=sent++, wide=(gap?.35f:1)*(.75f+.6f*(float)random.NextDouble()) });
            }
        }
        Vector3 Ball() => new((float)random.NextDouble()-.5f,(float)random.NextDouble()-.5f,(float)random.NextDouble()-.5f);

        bool Cast(Vector3 from,Vector3 way,float far,out RaycastHit hit,Collider self=null)
        {
            // A box of the ship does not count where the thing itself is drawn behind its face.
            float behind=game.Outside ? .3f : 1.2f;
            bool seen=Drawn.Cast(from,way,far+behind,out var drawn);
            hit=drawn;
            int n=Physics.RaycastNonAlloc(from,way,hits,far,Physics.DefaultRaycastLayers,QueryTriggerInteraction.Ignore), best=-1;
            for(int i=0;i<n;i++)
                if(hits[i].collider!=player && hits[i].collider!=self && (best<0 || hits[i].distance<hits[best].distance) && !Drawn.WalkingOnly(hits[i].collider) && !Drawn.Encloses(hits[i]) &&
                    !(seen && game.steps && hits[i].collider.transform==game.steps.OuterLeaf) &&
                    !(seen && drawn.distance<hits[i].distance+behind && Drawn.Covers(hits[i].collider))) best=i;
            if(seen && drawn.distance<=far && (best<0 || drawn.distance<hits[best].distance)) return true;
            if(best<0) return false;
            hit=hits[best];
            return true;
        }

        // Only the spray sticks to wet foam and bridges a tear. Leave Cast alone
        // for boots, falling crumbs and the search for a real supporting surface.
        bool StreamHit(Vector3 from,Vector3 way,float far,out RaycastHit hit,out Vector3 at,out Vector3 normal)
        {
            bool wall=Cast(from,way,far,out hit);
            at=hit.point;
            normal=hit.normal;
            if(wall) far=hit.distance;
            var damage=game.damage;
            if(!damage || !damage.LocalHull) return wall;
            bool inside=!game.Outside;
            bool caught=false;
            if(!damage.CanSeal)
                foreach(var m in damage.Mouths)
                {
                    if(m.Hole.Hatch) continue;
                    var face=inside?m.Into:-m.Hole.Normal;
                    var centre=m.Shift+(inside?m.Inner:m.Hole.Point);
                    if(!Cross(from,way,centre,face,m.Along,m.Wide,ref far)) continue;
                    caught=true;
                    normal=face;
                    at=from+way*far;
                }
            foreach(var c in clumps)
            {
                if(c.Ship!=Deck || c.Outer==inside || c.Loose || c.Riding) continue;
                var shift=c.Seal.Any ? damage.Carried(c.Seal.Hole) : Vector3.zero;
                // The cut stays in the mesh until the patch cures.
                if(c.Seal.Any && !c.Seal.Hole.Hatch)
                {
                    var face=inside?c.Seal.Into:-c.Seal.Hole.Normal;
                    var centre=shift+(inside?c.Seal.Inner:c.Seal.Hole.Point);
                    if(Cross(from,way,centre,face,c.Seal.Along,c.Seal.Wide,ref far))
                    {
                        caught=true;
                        normal=face;
                        at=from+way*far;
                    }
                }
                var offset=c.At+shift-from;
                if((offset-way*Clamp(Vector3.Dot(offset,way),0,far)).sqrMagnitude>.25f) continue;
                for(int i=0;i<c.Blobs.Count;i++)
                {
                    var b=c.Blobs[i];
                    var centre=offset+c.Lean*new Vector3(b.x,b.y,b.z);
                    float along=Vector3.Dot(centre,way);
                    if(along<0 || along>far+b.w) continue;
                    float radius=c.Radius(i);
                    float chord=radius*radius-(centre-way*along).sqrMagnitude;
                    if(chord<=0) continue;
                    float entry=Max(0,along-Sqrt(chord));
                    if(entry>far) continue;
                    far=entry;
                    caught=true;
                    normal=c.Lean*c.Up;
                    // Feed the struck lump at its contact so it swells in place.
                    at=c.At+shift+c.Lean*c.Foot(i);
                }
            }
            if(caught) hit=default;
            return wall || caught;
        }

        static bool Cross(Vector3 from,Vector3 way,Vector3 centre,Vector3 face,Vector3 along,float wide,ref float far)
        {
            float speed=-Vector3.Dot(way,face);
            if(speed<=.001f) return false;
            float distance=Vector3.Dot(from-centre,face)/speed;
            if(distance<0 || distance>far) return false;
            var delta=from+way*distance-centre;
            delta-=along*Clamp(Vector3.Dot(delta,along)/Max(.0001f,along.sqrMagnitude),-1,1);
            if(delta.sqrMagnitude>wide*wide) return false;
            far=distance;
            return true;
        }

        void Fly(float dt)
        {
            for(int i=0;i<beads.Count;i++)
            {
                var b=beads[i];
                var g=Pull(b.p);
                b.v+=g*dt;
                var step=b.v*dt;
                b.age+=dt;
                if(StreamHit(b.p,step.normalized,step.magnitude+.004f,out var hit,out var at,out var normal))
                {
                    beads.RemoveAt(i--);
                    Splash(hit,step.normalized,b.gap?.4f/Rate:1/Rate,b.tint,at,normal);
                    continue;
                }
                b.p+=step;
                beads[i]=b;
                if(g==Vector3.zero && b.age>.16f)
                {
                    beads.RemoveAt(i--);
                    Curdle(b);
                }
                else if(b.age>2.5f) beads.RemoveAt(i--);
            }
            Jet();
        }

        // Several gulps make one lump, so that a second of spray is some fifteen.
        void Splash(in RaycastHit hit,Vector3 way,float seconds,FoamTint tint,Vector3 at=default,Vector3 normal=default)
        {
            carry+=seconds;
            if(carry<Gulp) return;
            if(hit.collider) Land(hit.collider,Skin(hit,way),way,game.Outside?(hit.normal-way).normalized:hit.normal,carry,tint);
            else Land(null,at,way,normal,carry,tint);
            carry=0;
        }

        // What stops a boot outside is simpler than the plates that are seen.
        Vector3 Skin(RaycastHit hit,Vector3 way)
        {
            var at=hit.point;
            if(!game.Outside || !game.damage.LocalHull || GroundBed.Terrain(hit.collider) ||
                Drawn.Aboard(hit.collider) || FoamClump.Shells.Contains(hit.collider.GetEntityId())) return at;
            return game.damage.skin.Surface(at-way*1.2f,way,out var seen) && (seen-at).sqrMagnitude<1.2f*1.2f ? seen : at;
        }

        void Land(Collider what,Vector3 at,Vector3 way,Vector3 normal,float seconds,FoamTint tint,bool quiet=false)
        {
            int ship=what?Owner(what,at):Deck;
            bool inside=!game.Outside;
            var damage=game.damage;
            if(ship!=Deck || damage==null)
            {
                Leave(ship,new Drop { Tint=tint, At=at, Normal=normal, Seconds=seconds, Outer=true, Cold=Vacuum },what,quiet);
                return;
            }
            var drop=new Drop { Tint=tint, At=at, Normal=normal, Seconds=seconds, Outer=!inside, Cold=!inside && Vacuum };
            var mouth=damage.Draw(at,way,inside,out int cell);
            // A leaking gasket draws foam behind the door post.
            if(mouth!=null && mouth.Hole.Hatch)
            {
                // Sucked in, and piled up a little beside the place it goes to.
                var spot=(inside?mouth.Inner:mouth.Hole.Point)+mouth.Shift+mouth.Cells[cell];
                var out_=inside?mouth.Into:-mouth.Hole.Normal;
                var aside=Vector3.ProjectOnPlane(Ball(),out_)*(.05f+.05f*mouth.Hole.Size);
                drop.At=spot+aside+out_*(.012f+.03f*mouth.Fill[cell]/mouth.Need);
                drop.Normal=out_;
            }
            else if(!what && mouth!=null && !Drawn.Touches(at,.03f,out _))
            {
                // A jet through empty space wets the near lip. Find the drawn
                // edge across the narrow dimension, even at a pane/frame joint.
                var across=Vector3.Cross(normal,mouth.Along).normalized;
                for(int i=1;i<=12;i++)
                {
                    var start=at+normal*.14f+across*((i+1)/2*(i%2==1?.04f:-.04f));
                    if(!Drawn.Cast(start,-normal,.28f,out var rim) || !Drawn.Aboard(rim.collider)) continue;
                    what=rim.collider;
                    drop.At=rim.point;
                    drop.Normal=rim.normal;
                    break;
                }
            }
            Leave(ship,drop,what,quiet,mouth,cell);
        }
        bool Vacuum => game.AmbientPressure<25;

        // What falls off a door falls on every machine by itself.
        void Leave(int ship,in Drop drop,Collider what=null,bool quiet=false,HullDamage.Mouth mouth=null,int section=-1)
        {
            if(!quiet) Wire?.Tell(ship,drop);
            Take(ship,drop,what,mouth,section);
        }

        // The same on every machine. Ships in deck metres, the planet in ours.
        internal void Take(int ship,in Drop d,Collider what=null,HullDamage.Mouth mouth=null,int section=-1)
        {
            var hold=default(FoamHold);
            bool held=true;
            if(what) hold=Under(what,d.At,ship);
            else if(d.Outer && ship==FoamClump.Planet && Drawn.HomeCell(d.At,d.Normal,out var cell)) hold=cell;
            else if(!d.Outer) held=Find(d.At,d.Normal,ship,d.Outer,out hold);
            // Exterior drops from the crew carry only a point and a normal to identify the moving surface.
            else if((ship==Deck || ship==FoamClump.Planet) && Drawn.Cast(d.At+d.Normal*.06f,-d.Normal,.14f,out var hit) &&
                Drawn.Of(hit.collider,out var face) && (face.Cargo || MovingOutside(face.Body))) hold=face;
            bool mover=hold.Body && movers.Contains(hold.Body);
            // Pilots measure ground from different origins. Seed drips in millimetres on the case.
            var seed=d.At;
            if(ship==FoamClump.Planet && hold.Cargo) seed=Vector3Int.RoundToInt(hold.Body.InverseTransformPoint(d.At)*1000);
            float r=Pow(d.Seconds*3900*.2387f,1/3f)*.01f*(.72f+.62f*FoamClump.Hash(seed));
            FoamClump into=null;
            float near=FoamClump.Span;
            foreach(var c in clumps)
            {
                if(c.Ship!=ship || c.Outer!=d.Outer || c.Tint!=d.Tint || c.Age>60 || c.Blobs.Count>=FoamClump.Most || c.Loose || (c.Riding ? c.Carrier.Body!=hold.Body : mover)) continue;
                // Round a corner another one begins.
                if(Vector3.Dot((ship==FoamClump.Planet?c.Turn:c.Lean)*c.Up,d.Normal)<.55f) continue;
                float far=(c.At-d.At).magnitude;
                if(far>=near) continue;
                near=far;
                into=c;
            }
            if(into==null)
            {
                into=new FoamClump { Ship=ship, Tint=d.Tint, At=d.At, Cold=d.Cold, Outer=d.Outer, Up=d.Normal };
                if(ship==FoamClump.Planet)
                {
                    var berth=Berth;
                    into.Dug=GroundLedger.Current?.shown??0;
                    into.Spot=Place.Of(berth).Tread(berth.Rotation*d.At);
                    if(CrewCoordinates.Relative(berth,into.Spot,out into.At,out var turn)) into.Turn=turn;
                    into.Up=Quaternion.Inverse(into.Turn)*d.Normal;
                }
                if(mover) { Hang(into,hold,d.At,ship==FoamClump.Planet?into.Turn:Quaternion.identity); }
                Keep(into);
            }
            int count=into.Blobs.Count;
            var back=Quaternion.Inverse(ship==FoamClump.Planet?into.Turn:into.Lean);
            var p=back*(d.At-into.At);
            var n=back*d.Normal;
            // The plates outside curve where the hull that stops the foam does not.
            float stand=(d.Outer && !d.Cold?.55f:.28f)*r;
            if(!into.Thicken(p,r)) into.Add(p+n*stand,r,0,stand);
            // Every now and then it is too heavy and runs down.
            var down=(back*(ship==FoamClump.Planet ? Vector3.down : Pull(d.At))).normalized;
            if(!d.Cold && down!=Vector3.zero && Abs(Vector3.Dot(n,down))<.7f && FoamClump.Hash(seed*3)<.24f && into.Blobs.Count<FoamClump.Most-5)
            {
                var run=Vector3.ProjectOnPlane(down,n).normalized;
                float length=.05f+.12f*FoamClump.Hash(seed*5);
                int drops=3+(int)(length*20);
                for(int i=1;i<=drops;i++)
                    into.Add(p+run*(r*.7f+length*i/drops)+n*.006f,i==drops?.019f:.0112f-.0006f*i,.35f*i,.006f);
            }
            if(!into.Riding && held) into.Stick(count,hold);
            else if(into.Riding) for(int i=count;i<into.Blobs.Count;i++) into.Stick(i,(byte)0);
            if(ship==Deck && !game.damage.CanSeal)
            {
                mouth??=game.damage.Draw(d.At,Vector3.zero,!d.Outer,out section);
                game.damage.Fill(mouth,section,d.Seconds);
            }
            if(ship==FoamClump.Planet && d.Outer && (what || !hold.Body))
                game.Home?.Seal(d.At,d.Normal,d.Seconds,what);
        }

        CrewFrame Berth => game.Crew?.Active==true ? game.Crew.Berth : game.Berth;

        // Replay can visit one deck without walking the whole fleet. Keep the
        // original order across decks for drawing, physics and journeys.
        readonly Dictionary<int,List<FoamClump>> decks=new();
        internal IReadOnlyList<FoamClump> OnDeck(int ship) => decks.GetValueOrDefault(ship);

        // Crew poses the exterior copy after Age. Follow its actual door this frame,
        // keeping both faces of the repair in their shut-door coordinates.
        internal void CarryDoorSeals(int peer,ShipRig rig,ShipType type)
        {
            int ship=peer==game.Crew.LocalPeer ? FoamClump.Mine : peer;
            if(!decks.TryGetValue(ship,out var yard)) return;
            Transform leaf=null;
            foreach(var c in yard)
            {
                if(!c.Seal.Any || c.Seal.Hole.Hatch || !type.Walls.OnLeaf(c.Seal.Hole.Point)) continue;
                leaf??=rig.Body(rig.Plan.Door(type.Air.Leaf(ShipAir.Control.Hatch)).body);
                c.FollowLeaf(leaf);
            }
        }

        List<FoamClump> DeckList(int ship)
        {
            if(!decks.TryGetValue(ship,out var list)) decks.Add(ship,list=new());
            return list;
        }

        static long nextOrder;
        static void Append(List<FoamClump> yard,FoamClump c)
        {
            c.Order=++nextOrder;
            yard.Add(c);
        }

        void AddPart(FoamClump c)
        {
            Append(DeckList(c.Ship),c);
            clumps.Add(c);
        }

        void Keep(FoamClump c) => Keep(DeckList(c.Ship),c,clumps);

        // One allowance for loose spray per hull, plus one for the ground.
        // A weld lasts until the hull owner removes it.
        internal static void Keep(List<FoamClump> yard,FoamClump c,List<FoamClump> all=null)
        {
            if(!c.Seal.Any && yard.Count>=Clumps)
            {
                int first=-1, count=0;
                for(int i=0;i<yard.Count;i++)
                {
                    var old=yard[i];
                    if(old.Ship!=c.Ship || old.Seal.Any) continue;
                    if(first<0) first=i;
                    if(++count<Clumps) continue;
                    all?.Remove(yard[first]);
                    yard[first].Dispose();
                    yard.RemoveAt(first);
                    break;
                }
            }
            Append(yard,c);
            all?.Add(c);
        }
        void Remove(int i)
        {
            var deck=decks[clumps[i].Ship];
            deck.Remove(clumps[i]);
            if(deck.Count==0) decks.Remove(clumps[i].Ship);
            clumps[i].Dispose();
            clumps.RemoveAt(i);
        }

        // ---------------------------------------------------------- holes and welds

        static bool Same(in FoamSeal a,in FoamSeal b) => a.Any && b.Any && (a.Hole.Point-b.Hole.Point).sqrMagnitude<1e-4f;

        // The hole is shut. The lumps on both sides now belong to it.
        internal void Set(in FoamSeal seal,bool plate=false)
        {
            Wire?.Flush();
            var tint=selected;
            // From now on it lies in the pose of the shut door, and Age moves it with the leaf.
            var shift=game.damage.Carried(seal.Hole);
            foreach(bool outer in new[]{ false,true })
            {
                var at=outer?seal.Hole.Point:seal.Inner;
                if(plate)
                {
                    var weld=new FoamClump { At=at, Outer=outer, Tint=tint, Seal=seal, Age=FoamClump.Dry, Stitched=true };
                    Keep(weld);
                    Wire?.Tell(weld);
                    continue;
                }
                FoamClump best=null;
                float near=.45f;
                foreach(var c in clumps)
                {
                    float far=(c.At-shift-at).magnitude;
                    if(c.Ship!=FoamClump.Mine || c.Outer!=outer || c.Seal.Any || c.Age>120 || far>=near) continue;
                    near=far;
                    best=c;
                }
                if(best!=null) best.At-=shift;
                else Keep(best=new FoamClump { Tint=tint, At=at, Outer=outer, Cold=outer && Vacuum, Seal=seal });
                tint=best.Tint;
                best.Seal=seal;
                Wire?.Tell(best);
            }
            if(plate) return;
            squelch.transform.position=seal.Inner;
            squelch.pitch=.8f+.25f*(float)random.NextDouble();
            squelch.volume=.5f*game.Settings.cues;
            squelch.Play();
        }

        // Fresh foam that a blow tears off a hole.
        internal bool Rip(Vector3 at,float reach,out FoamSeal seal)
        {
            seal=default;
            foreach(var c in clumps)
                if(c.Ship==FoamClump.Mine && c.Seal.Any && c.Foamy && Min((c.Seal.Hole.Point-at).magnitude,(c.Seal.Inner-at).magnitude)<reach) { seal=c.Seal; break; }
            if(!seal.Any) return false;
            foreach(var c in clumps) if(Same(c.Seal,seal)) for(int i=0;i<12;i++) Shed(c,2.5f);
            Forget(seal.Hole.Point);
            return true;
        }

        // A new hole takes the old weld with it.
        internal void Forget(Vector3 at)
        {
            if(Clear(FoamClump.Mine,at)) Wire?.Gone(at);
        }
        internal bool Clear(int ship,Vector3 at)
        {
            bool any=false;
            for(int i=clumps.Count-1;i>=0;i--)
                if(clumps[i].Ship==ship && clumps[i].Seal.Any && (clumps[i].Seal.Hole.Point-at).sqrMagnitude<.0225f) { Remove(i); any=true; }
            return any;
        }

        // A depot takes the foam off and hammers the plates out.
        internal void ForgetVisitors()
        {
            clumps.RemoveAll(c=>
            {
                if(c.Ship<0) return false; // Keep our hull and the ground.
                decks.Remove(c.Ship);
                c.Dispose();
                return true;
            });
        }

        internal void Scrub(int ship=FoamClump.Mine)
        {
            bool any=false;
            for(int i=clumps.Count-1;i>=0;i--) if(clumps[i].Ship==ship) { Remove(i); any=true; }
            if(any && ship==FoamClump.Mine) Wire?.Scrubbed();
        }

        // A record from the owner of a hull replaces what this machine made of it.
        internal void Replace(FoamClump c) => Replace(DeckList(c.Ship),c,clumps);

        internal static void Replace(List<FoamClump> yard,FoamClump c,List<FoamClump> all=null)
        {
            for(int i=yard.Count-1;i>=0;i--)
            {
                var old=yard[i];
                if(old.Ship!=c.Ship || old.Outer!=c.Outer || old.Tint!=c.Tint) continue;
                if(old.Seal.Any && (!c.Seal.Any || !Same(old.Seal,c.Seal))) continue;
                if(c.Ship==FoamClump.Planet
                    ? old.Spot.World!=c.Spot.World || Place.Distance(old.Spot,c.Spot)>=.05
                    : (old.At-c.At).sqrMagnitude>=.0225f) continue;
                all?.Remove(old);
                old.Dispose();
                yard.RemoveAt(i);
            }
            Keep(yard,c,all);
        }

        void Age(float dt)
        {
            var eye=game.eyes.transform;
            var berth=Berth;
            bool stitch=false;
            crumb-=dt;
            // Ten minutes on a mild day, half of that in the heat and twice as long in the cold.
            float pace=game.InOrbit?1:Mathf.Clamp(1+(game.Elements.Open-12)/60,.5f,2);
            turnOf++;
            Steady();
            for(int i=clumps.Count-1;i>=0;i--)
            {
                var c=clumps[i];
                c.Age+=dt*pace;
                if(c.Seal.Any && c.Seal.Hole.Hatch && c.Ship==FoamClump.Mine && Deck==FoamClump.Mine && waitFrames==0 && game.HatchAperture>.02f) Break(c);
                if(c.Age>=FoamClump.Dry && c.Foamy)
                {
                    if(!c.Seal.Any) { Remove(i); continue; }
                    c.Shed();
                }
                if(!c.Foamy && !c.Seal.Any) { Remove(i); continue; }
                var at=Vector3.zero;
                var turn=Quaternion.identity;
                bool seen;
                if(c.Ship==FoamClump.Planet)
                {
                    seen=!game.InOrbit && CrewCoordinates.Relative(berth,c.Spot,out at,out turn);
                    if(!seen) { c.Show(false,at,turn,false); continue; }
                    turn*=c.Lean;
                    c.At=at;
                    c.Turn=turn;
                }
                else
                {
                    seen=Frame(c.Ship,out at,out turn);
                    at+=turn*(c.Seal.Any && c.Ship==Deck ? c.At+game.damage.Carried(c.Seal.Hole) : c.At);
                    turn*=c.Lean;
                }
                if(seen) Bond(c,ref at,ref turn,dt);
                seen&=(at-eye.position).sqrMagnitude<130*130;
                bool close=seen && (at-eye.position).sqrMagnitude<30*30;
                if(close) Meet(c,i,at,turn);
                c.Show(seen,at,turn,!c.Outer && (c.Ship!=FoamClump.Planet || game.Home?.Indoors==true));
                if(!seen) continue;
                if(close && c.Firm) c.Harden(Clear(c,at,turn));
                if(c.Foamy && c.Age>.6f*FoamClump.Dry && crumb<0 && (at-eye.position).sqrMagnitude<20*20) { Shed(c,.12f); crumb=.5f; }
                if(c.Ship==FoamClump.Mine && c.Seal.Any && !c.Stitched && !c.Seal.Hole.Hatch && c.Age>.82f*FoamClump.Dry)
                    // The mesh is laid out afresh. Nobody has to see that.
                    stitch|=c.Age>FoamClump.Dry-3 || (at-eye.position).sqrMagnitude>12*12 || Vector3.Dot(eye.forward,at-eye.position)<0;
            }
            if(!stitch) return;
            foreach(var c in clumps) if(c.Ship==FoamClump.Mine && c.Seal.Any && c.Age>.82f*FoamClump.Dry) c.Stitched=true;
            game.damage.Restitch();
        }

        // --------------------------------------------------------------- the stream

        void Jet()
        {
            if(!stream)
            {
                if(beads.Count==0) return;
                stream=new GameObject("Foam stream") { hideFlags=HideFlags.DontSave };
                jet=new Mesh { name="Foam stream" };
                jet.MarkDynamic();
                stream.AddComponent<MeshFilter>().sharedMesh=jet;
                var r=stream.AddComponent<MeshRenderer>();
                r.sharedMaterial=Material;
                r.lightProbeUsage=LightProbeUsage.Off;
                // Lit like the can it leaves, or it is grey in a dark cabin.
                var block=new MaterialPropertyBlock();
                block.SetFloat("_Room",.6f);
                block.SetFloat("_Wet",0);
                r.SetPropertyBlock(block);
            }
            bool any=beads.Count>1;
            if(stream.activeSelf!=any) stream.SetActive(any);
            if(!any) return;
            const int sides=8;
            points.Clear(); normals.Clear(); dyes.Clear(); faces.Clear();
            bool joined=false;
            // It hangs on the nozzle for as long as the valve is open.
            var last=beads[^1];
            bool open=Force>0 && last.age<.04f && last.number==sent-1 && game.Tools.Spout;
            if(open) beads.Add(new Bead { tint=last.tint, p=game.Tools.Spout.position, v=last.v, wide=1, number=sent });
            for(int i=0;i<beads.Count;i++)
            {
                var b=beads[i];
                bool next=i+1<beads.Count && beads[i+1].number==b.number+1 && !b.gap && (beads[i+1].p-b.p).sqrMagnitude<.36f;
                if(!joined && !next) continue;
                var way=b.v.normalized;
                var x=Vector3.Cross(way,Abs(way.y)>.9f?Vector3.right:Vector3.up).normalized;
                var y=Vector3.Cross(way,x);
                // It leaves the nozzle thin and thickens on the way.
                float w=Lerp(.0075f,.0165f,Clamp01(b.age*7))*b.wide*(joined && next?1:.35f);
                var dye=Dye(b.tint);
                int first=points.Count;
                for(int k=0;k<sides;k++)
                {
                    float a=2*PI*k/sides, bump=1+.32f*Sin(3*a+i*2.3f+b.wide*40);
                    var d=x*Cos(a)+y*Sin(a);
                    points.Add(b.p+d*(w*bump));
                    normals.Add(d);
                    dyes.Add(dye);
                }
                if(joined) for(int k=0;k<sides;k++)
                {
                    int a=first-sides+k, c=first-sides+(k+1)%sides, e=first+k, f=first+(k+1)%sides;
                    faces.Add(a); faces.Add(e); faces.Add(f);
                    faces.Add(a); faces.Add(f); faces.Add(c);
                }
                joined=next;
            }
            if(open) beads.RemoveAt(beads.Count-1);
            jet.Clear();
            jet.SetVertices(points);
            jet.SetNormals(normals);
            jet.SetUVs(1,dyes);
            jet.SetTriangles(faces,0);
        }
        readonly List<Vector3> points=new(), normals=new();
        readonly List<Vector4> dyes=new();
        readonly List<int> faces=new();

        // Without weight the stream breaks up and balls together.
        void Curdle(in Bead b)
        {
            if(blobs.Count>0)
            {
                var last=blobs[^1];
                if(last.tint==b.tint && last.age<.5f && last.r<.047f && (last.p-b.p).sqrMagnitude<.16f*.16f)
                {
                    float was=last.r*last.r*last.r, more=.0125f*.0125f*.0125f*b.wide;
                    last.v=Vector3.Lerp(last.v,b.v,more/(was+more));
                    last.p=Vector3.Lerp(last.p,b.p,more/(was+more));
                    last.r=Pow(was+more,1/3f);
                    last.seconds+=b.gap?.4f/Rate:1/Rate;
                    blobs[^1]=last;
                    return;
                }
            }
            if(blobs.Count>60) blobs.RemoveAt(0);
            blobs.Add(new Blob { seconds=b.gap?.4f/Rate:1/Rate, tint=b.tint, p=b.p, v=b.v, r=.0125f, seed=(float)random.NextDouble()*9 });
        }

        void Drift(float dt)
        {
            if(blobs.Count==0) return;
            if(!ball) ball=Round();
            look??=new MaterialPropertyBlock();
            for(int i=blobs.Count-1;i>=0;i--)
            {
                var b=blobs[i];
                b.age+=dt;
                if(b.falls) b.v+=Pull(b.p)*dt;
                float swollen=b.r*Lerp(1,1.7f,Clamp01(b.age/2)), step=b.v.magnitude*dt;
                if(step>0 && !b.falls && StreamHit(b.p,b.v.normalized,step+swollen*.6f,out var contact,out var at,out var normal))
                {
                    blobs.RemoveAt(i);
                    Splash(contact,b.v.normalized,b.seconds,b.tint,at,normal);
                    continue;
                }
                if(step>0 && b.falls && Cast(b.p,b.v/(step/dt),step+swollen*.6f,out var hit))
                {
                    blobs.RemoveAt(i);
                    Land(hit.collider,Skin(hit,b.v.normalized),b.v.normalized,hit.normal,Pow(b.r*100,3)*4.19f/3900,b.tint,b.falls);
                    continue;
                }
                b.p+=b.v*dt;
                if(b.age>40) { blobs.RemoveAt(i); continue; }
                blobs[i]=b;
                look.SetFloat("_Wobble",1);
                look.SetFloat("_Seed",b.seed);
                look.SetFloat("_Room",0);
                look.SetFloat("_Wet",1);
                look.SetFloat("_Cold",Vacuum?Clamp01(b.age/6):0);
                look.SetFloat("_Age",0);
                look.SetFloat("_Metal",0);
                Colour(look,b.tint);
                Paint(ball,Matrix4x4.TRS(b.p,Quaternion.AngleAxis(b.age*40,new Vector3(Sin(b.seed),1,Cos(b.seed))),Vector3.one*(swollen/.04f)));
            }
        }

        void Paint(Mesh mesh,Matrix4x4 pose) => Graphics.RenderMesh(new RenderParams(Material) { matProps=look, receiveShadows=true,
            shadowCastingMode=ShadowCastingMode.On, lightProbeUsage=LightProbeUsage.Off },mesh,0,pose);

        // A loose lump, four centimetres in radius.
        static Mesh Round()
        {
            var clump=new FoamClump { At=new Vector3(3,1,2) };
            clump.Add(Vector3.zero,.036f);
            clump.Add(new Vector3(.018f,.01f,.006f),.024f);
            clump.Add(new Vector3(-.014f,-.012f,.012f),.026f);
            clump.Rest();
            return clump.Detach();
        }

        // ----------------------------------------------------------------- flakes

        void Shed(FoamClump c,float speed)
        {
            if(c.Crumb(random,out var at)) Chips(at,1,c.Tint,speed);
        }
        void Chips(Vector3 at,int count,FoamTint tint,float speed=.9f)
        {
            if(flakes.Count>90) return;
            float floor=12;
            var g=Pull(at);
            if(g!=Vector3.zero && Cast(at,g.normalized,12,out var hit)) floor=hit.distance;
            for(int i=0;i<count;i++) flakes.Add(new Flake { tint=tint, p=at, v=Ball()*speed+(speed>1?Vector3.zero:g.normalized*.05f), axis=Ball().normalized, spin=400*((float)random.NextDouble()-.5f),
                size=.55f+.9f*(float)random.NextDouble(), floor=floor });
        }

        void Fall(float dt)
        {
            if(flakes.Count==0) return;
            if(!chip) chip=Chip();
            look??=new MaterialPropertyBlock();
            look.SetFloat("_Wobble",0);
            look.SetFloat("_Room",1);
            look.SetFloat("_Wet",0);
            look.SetFloat("_Cold",0);
            look.SetFloat("_Age",.62f);
            look.SetFloat("_Metal",0);
            for(int i=flakes.Count-1;i>=0;i--)
            {
                var f=flakes[i];
                f.age+=dt;
                if(f.age>5) { flakes.RemoveAt(i); continue; }
                if(f.floor>.006f)
                {
                    // Light, broad and slow in the air.
                    f.v+=(Pull(f.p)*.7f-f.v*1.6f)*dt;
                    var step=f.v*dt;
                    f.p+=step;
                    var g=Pull(f.p);
                    if(g!=Vector3.zero) f.floor-=Vector3.Dot(step,g.normalized);
                    f.turn+=f.spin*dt;
                }
                flakes[i]=f;
                look.SetFloat("_Seed",f.size*5);
                Colour(look,f.tint);
                Paint(chip,Matrix4x4.TRS(f.p,Quaternion.AngleAxis(f.turn,f.axis),Vector3.one*(f.size*Clamp01((5-f.age)*.8f))));
            }
        }

        static Mesh Chip()
        {
            List<Vector3> v=new(), n=new();
            List<int> t=new();
            const int rim=7;
            foreach(float side in new[]{ 1f,-1f })
            {
                int first=v.Count;
                v.Add(new Vector3(.001f,side*.003f+.003f,0)); n.Add(Vector3.up*side);
                for(int i=0;i<rim;i++)
                {
                    float a=2*PI*i/rim, r=.012f+.006f*Sin(i*2.7f);
                    v.Add(new Vector3(Cos(a)*r,side*.001f+.002f*Sin(i*1.9f),Sin(a)*r));
                    n.Add((Vector3.up*side+.5f*new Vector3(Cos(a),0,Sin(a))).normalized);
                    int j=(i+1)%rim;
                    if(side>0) { t.Add(first); t.Add(first+1+j); t.Add(first+1+i); }
                    else { t.Add(first); t.Add(first+1+i); t.Add(first+1+j); }
                }
            }
            var mesh=new Mesh { name="Foam flake" };
            mesh.SetVertices(v);
            mesh.SetNormals(n);
            mesh.SetTriangles(t,0);
            return mesh;
        }

        // ------------------------------------------------------------------ sound

        void Voice(bool on)
        {
            rising=MoveTowards(rising,on?1:0,Time.deltaTime*8);
            float hear=game.Outside && Vacuum ? .35f : 1;
            spray.volume=.10f*rising*hear*game.Settings.cues*(game.sounds ? game.sounds.Others : 1);
            spray.pitch=.92f+.22f*PerlinNoise(Time.time*7,3);
            if(rising>0 && !spray.isPlaying) spray.Play();
            else if(rising<=0 && spray.isPlaying) spray.Stop();
            if(game.Tools.Spout) spray.transform.position=game.Tools.Spout.position;
        }

        // ------------------------------------------------------------------- saves

        // 1 had no marks in the foam and no store of it.
        // 4 widens only the count. Keep writing 3 when all records fit in a byte.
        const byte WideCount=4;
        internal string Capture()
        {
            using var bytes=new MemoryStream();
            using var w=new BinaryWriter(bytes);
            var kept=clumps.FindAll(c=>(c.Ship is FoamClump.Mine or FoamClump.Planet) && (c.Foamy || c.Seal.Any));
            int count=kept.Count;
            if(count<=byte.MaxValue)
            {
                w.Write((byte)3);
                w.Write((byte)count);
            }
            else
            {
                w.Write(WideCount);
                w.Write(count);
            }
            bool coloured=false;
            for(int i=0;i<count;i++)
            {
                kept[i].Write(w);
                coloured|=kept[i].Tint!=FoamTint.Cream;
            }
            w.Write(Filler.Reserve);
            w.Write(Filler.Gun);
            if(coloured) for(int i=0;i<count;i++) w.Write((byte)kept[i].Tint);
            w.Flush();
            return Convert.ToBase64String(bytes.ToArray());
        }

        internal void Restore(string saved)
        {
            while(clumps.Count>0) Remove(clumps.Count-1);
            Filler.Reserve=FoamFiller.Full;
            Filler.Gun=0; // Older ships always get a full gun, independently of the pack.
            // Doors and vehicles take their places first.
            waitFrames=6;
            strands.Clear();
            if(string.IsNullOrEmpty(saved)) return;
            try
            {
                using var r=new BinaryReader(new MemoryStream(Convert.FromBase64String(saved)));
                int format=r.ReadByte();
                if(format is <1 or >WideCount) return;
                int count=format>=WideCount ? r.ReadInt32() : r.ReadByte();
                if(count<0) return;
                for(int n=count;n>0;n--)
                {
                    if(FoamClump.Read(r,format>1) is not FoamClump c) return;
                    // The hull was laid out with the hole already closed.
                    c.Stitched=true;
                    AddPart(c);
                }
                if(format>1 && r.ReadSingle() is >=0 and <=FoamFiller.Full and float left) Filler.Reserve=left;
                if(format>=3 && r.ReadDouble() is >=-1 and <=Items.Can and double gun) Filler.Gun=gun;
                if(format>=2 && r.BaseStream.Length-r.BaseStream.Position==clumps.Count)
                    foreach(var c in clumps)
                    {
                        var tint=(FoamTint)r.ReadByte();
                        if(tint<=FoamTint.Green) c.Tint=tint;
                    }
            }
            catch(Exception e) when(e is FormatException or IOException)
            {
                Debug.LogWarning("The foam of this journey could not be read.");
            }
        }

        public void Dispose()
        {
            Application.onBeforeRender-=Late;
            while(clumps.Count>0) Remove(clumps.Count-1);
            if(spray) { Object.Destroy(spray.clip); Object.Destroy(spray.gameObject); }
            if(squelch) { Object.Destroy(squelch.clip); Object.Destroy(squelch.gameObject); }
            if(web) Object.Destroy(web);
            if(strings) Object.Destroy(strings);
            if(cough) { Object.Destroy(cough.clip); Object.Destroy(cough.gameObject); }
            if(crunch) Object.Destroy(crunch.gameObject);
            if(step) Object.Destroy(step);
            if(crack) Object.Destroy(crack);
            Filler.Dispose();
            Drawn.Dispose();
            Shader.SetGlobalInteger(CountId,0);
            if(stream) Object.Destroy(stream);
            foreach(var mesh in new[]{ jet,ball,chip }) if(mesh) Object.Destroy(mesh);
        }
    }
}
