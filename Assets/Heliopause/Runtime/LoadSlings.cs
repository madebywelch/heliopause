using System.Collections.Generic;
using UnityEngine;
using static Heliopause.FreightCase;
using static UnityEngine.Mathf;

namespace Heliopause
{
    // Freight below the belly. Nobody carries a case in under a hull that stands knee high, so
    // the ship takes it from beside her: a frame of two rails for each sling comes down out of the
    // bay and runs out, its yoke takes the case by the grip, brings it in and lifts it to the roof
    // of the bay, and the sling is drawn under it. Letting it down is the same way back.
    // Shipment.Haul says how much of that way is done, on every machine and in a save.
    // Where things hang comes from ShipPlan.Slings, so any hull can have them.
    sealed partial class LoadSlings : System.IDisposable
    {
        // Seconds for the way of one case, and the shares of it: the yoke has the grip, the case
        // is off the ground, it is under its place, it has latched.
        const float Way=3.4f, Grips=.28f, Lifted=.40f, Under=.80f, Latched=.97f;
        // What one sling holds before it breaks, in newtons, and the way in which a landing stops it.
        const float Strength=30000, Give=.3f;
        // Kilograms that all slings together are made for.
        internal const float Rated=1200;
        // Where cases stand beside her: from the flank, and from one to the next.
        const float Beside=.45f, Next=.34f;
        const int Lane=4;
        const float Feet=ShipCargo.Feet;
        // The rails lie so far from the middle of a sling, and are so long.
        const float Gauge=.262f, Rail=1.70f, Inner=.85f, Park=.72f;
        // From the middle of the yoke to the middle of the case on it.
        const float Hang=.195f;

        sealed class View
        {
            internal Transform Root;
            internal float Condition=-1, Share;
            internal FreightKind Kind;
            internal bool Seen;
            // Out of a pair of hands, to where it is put.
            internal Vector3 Slip;
        }

        sealed class Row
        {
            internal Transform Base, Yoke, Hook;
            internal readonly Transform[] Line=new Transform[2], Runner=new Transform[2];
            internal readonly Transform[] Mid=new Transform[2], Tip=new Transform[2];
            internal Mesh Sling;
            internal float X, Drop, Tight, Reach, Idle=9, Speed, Clack;
            internal Vector2 Lean, Swing;
            internal readonly List<Vector2> Under=new();
            internal float Drawn=-1;
            internal int Hung=-1;
        }

        readonly Transform root;
        readonly ShipPlan.Slings bay;
        readonly Row[] rows;
        readonly Mesh[] along=new Mesh[2];
        readonly Transform[] ends=new Transform[2];
        float drawn=-1, tied;
        readonly Dictionary<string,View> views=new();
        readonly List<string> gone=new();
        readonly List<Shipment> hung=new();
        readonly AudioSource motor;
        Stamp frame, rail, tip, yoke, hook, runner, line;
        Material web;
        Expedition game;
        // Of the hull whose deck this machine stands on. The others are only looked at.
        readonly bool own;

        internal ShipPlan.Slings Bay => bay;
        // 1 while she takes in what stands beside her, -1 while she lets everything down.
        internal int Working { get; private set; }
        internal bool Moving { get; private set; }

        // One drive serves the rows. Leave the ship's essential reserve untouched.
        const float MotorKW=6;
        bool powered, driving;
        double strokeKWh;
        internal bool Powered => game && game.Power.ServiceBudget>0 && game.Power.ServiceBudget>=strokeKWh;

        internal LoadSlings(Transform parent,ShipPlan.Slings bay,bool own)
        {
            this.bay=bay;
            this.own=own;
            root=new GameObject("Slings").transform;
            root.SetParent(parent,false);
            Cast();
            rows=new Row[bay.Rows];
            for(int i=0;i<rows.Length;i++)
            {
                var row=rows[i]=new Row { X=bay.Side*Park };
                row.Base=new GameObject("Sling frame").transform;
                row.Base.SetParent(root,false);
                for(int s=0;s<2;s++)
                {
                    float z=s==0 ? Gauge : -Gauge;
                    frame.Instance(row.Base).localPosition=new(0,0,z);
                    (row.Mid[s]=rail.Instance(row.Base)).localPosition=new(0,0,z);
                    (row.Tip[s]=tip.Instance(row.Base)).localPosition=new(0,0,z);
                }
                row.Yoke=yoke.Instance(row.Base);
                for(int s=0;s<2;s++)
                {
                    row.Runner[s]=runner.Instance(row.Base);
                    row.Line[s]=line.Instance(row.Base);
                }
                row.Sling=Ribbon("Sling "+i);
                row.Hook=hook.Instance(root);
            }
            for(int i=0;i<2;i++) (along[i],ends[i])=(Ribbon("Long sling "+i),hook.Instance(root));
            if(!own) return;
            motor=new GameObject("Sling winch").AddComponent<AudioSource>();
            motor.transform.SetParent(root,false);
            motor.transform.localPosition=bay.tray.center+Vector3.right*(bay.Side*bay.tray.size.x*.5f);
            (motor.playOnAwake,motor.loop,motor.spatialBlend,motor.dopplerLevel)=(false,true,1,0);
            (motor.rolloffMode,motor.minDistance,motor.maxDistance,motor.volume)=(AudioRolloffMode.Linear,1.2f,14,0);
        }

        // Rails along X, the yoke along Z. Millimetres.
        void Cast()
        {
            var across=Quaternion.Euler(0,90,0);
            var up=Quaternion.Euler(-90,0,0);
            var c=new FreightCasting();
            c.Body(Alloy,default,34,34,Rail*1000,5,2,across);
            // It rides on four pins, which stand in the hull while the frame is up.
            for(int s=-1;s<=1;s+=2) c.Body(Steel,new(s*640,105,0),18,18,190,9,2,up);
            frame=new Stamp("Sling frame rail",c);
            c.Body(Steel,default,24,25,Rail*1000,4,1.5f,across);
            rail=new Stamp("Sling slide",c);
            c.Body(Alloy,default,15,17,Rail*1000,3,1.5f,across);
            c.Body(Lock,new(Rail*500-14,0,0),20,20,24,4,2,across);
            tip=new Stamp("Sling slide end",c);
            c.Body(Alloy,default,52,24,2*Gauge*1000-70,6,2.5f);
            c.Body(Boot,new(0,4,0),86,26,150,9,3);
            for(int s=-1;s<=1;s+=2)
            {
                // Two fingers on each side of the grip.
                for(int k=-1;k<=1;k+=2) c.Body(Steel,new(k*24,-26,s*38),10,46,22,4,1.5f);
            }
            yoke=new Stamp("Sling yoke",c);
            // It runs on the rail and lets the yoke down on a line at each end.
            c.Body(Lock,default,74,36,38,7,2.5f);
            runner=new Stamp("Sling runner",c);
            c.Body(Steel,new(0,-500,0),7,7,1000,3.5f,.5f,up);
            line=new Stamp("Sling line",c);
            c.Body(Steel,default,58,16,30,5,2);
            c.Body(Lock,new(0,0,0),40,20,14,5,2);
            hook=new Stamp("Sling hook",c);
            web=HullFinish.Create("Sling webbing",HullFinish.Kind.Cloth,HullFinish.Place.Case,HullFinish.Rgb(0xd8661f),HullFinish.Rgb(0xd8661f),0,.85f,0);
        }

        Mesh Ribbon(string name)
        {
            var mesh=new Mesh { name=name };
            mesh.MarkDynamic();
            var strap=new GameObject(name);
            strap.transform.SetParent(root,false);
            strap.AddComponent<MeshFilter>().sharedMesh=mesh;
            strap.AddComponent<MeshRenderer>().sharedMaterial=web;
            return mesh;
        }

        // --- The way of a case ---

        static float Ease(float from,float to,float s) => SmoothStep(0,1,InverseLerp(from,to,s));

        // How far the frame is down while a case is on it.
        static float Down(float share) => 1-Ease(Under,Latched,share);
        float Yoke(float down) => Lerp(bay.Roof-.02f,bay.Rim-.045f,down);

        // The middle of a case in ship axes when so much of its way is done.
        internal static Pose Along(ShipPlan.Slings bay,Shipment job,float share)
        {
            var place=bay.Place(job.Bed);
            float roof=bay.Roof-.02f, low=bay.Rim-.045f, high=Lerp(low,roof,Ease(Under,Latched,share))-Hang;
            // Whichever end of it lies ahead stays ahead.
            var stowed=Quaternion.Euler(0,Mathf.Abs(DeltaAngle(job.Turn.eulerAngles.y,90))<=90 ? 90 : -90,0);
            float line=Ease(Grips,.62f,share);
            return new Pose(new Vector3(Lerp(job.Rest.x,place.x,Ease(Lifted,Under,share)),Lerp(job.Rest.y,high,Ease(Grips,Lifted,share)),Lerp(job.Rest.z,place.z,line)),
                Quaternion.Slerp(job.Turn,stowed,line));
        }

        // Whether the ship carries it already.
        internal static bool Borne(Shipment job) => job.Stage==FreightStage.Slung && job.Haul>Grips;

        // --- What everybody sees ---

        internal void Show(Expedition game,CourierManifest ledger,float dt,bool decides)
        {
            this.game=game;
            hung.Clear();
            foreach(var view in views.Values) view.Seen=false;
            for(int i=0;i<(ledger?.Capacity??0);i++)
                if(ledger[i] is { Stage:FreightStage.Slung } job && job.Bed<bay.Count) hung.Add(job);
            strokeKWh=MotorKW*(double)dt/3600;
            powered=Powered;
            Moving=driving=false;
            if(!powered) dt=0;
            for(int r=0;r<rows.Length;r++) Work(rows[r],r,dt,decides);
            float before=tied;
            Tie(dt);
            driving|=tied!=before;
            gone.Clear();
            foreach(var pair in views) if(!pair.Value.Seen) gone.Add(pair.Key);
            foreach(var id in gone)
            {
                if(views[id].Root) Object.Destroy(views[id].Root.gameObject);
                views.Remove(id);
            }
            if(!decides || dt<=0) Hum(dt);
        }

        View Seen(Shipment job)
        {
            if(!views.TryGetValue(job.Id,out var view))
            {
                views.Add(job.Id,view=new View { Root=FreightCase.Build(root), Share=job.Haul });
                view.Root.name="Slung "+job.Name;
                if(from is Vector3 hands && job.Haul<.05f) view.Slip=hands-job.Rest;
                from=null;
            }
            view.Seen=true;
            if(view.Condition!=job.Condition || view.Kind!=job.Kind)
            {
                view.Condition=job.Condition;
                view.Kind=job.Kind;
                FreightCase.Condition(view.Root,job);
            }
            return view;
        }

        // The case of this row that is on its way, and only one at a time. What waits stays on the ground.
        internal bool Busy(int row) => Active(row)!=null;

        Shipment Active(int row)
        {
            Shipment next=null;
            foreach(var job in hung)
            {
                if(job.Bed/ShipPlan.Slings.Abreast!=row || job.Haul>=1 && !job.Leaving) continue;
                bool under=job.Haul is >0 and <1;
                if(next==null || under || !(next.Haul is >0 and <1) && (job.Leaving ? job.Bed>next.Bed : job.Bed<next.Bed)) next=job;
            }
            return next;
        }

        void Work(Row row,int number,float dt,bool decides)
        {
            var busy=Active(number);
            float z=bay.Row(number), was=row.X;
            float drop=row.Drop, reach=row.Reach, tension=row.Tight;
            int full=0;
            if(busy!=null) row.Idle=0; else row.Idle+=dt;
            foreach(var job in hung)
            {
                if(job.Bed/ShipPlan.Slings.Abreast!=number) continue;
                var view=Seen(job);
                if(decides || !powered) view.Share=job.Haul;
                else
                {
                    // The captain's machine tells it now and then. In between it goes on here.
                    if(job==busy) { driving=true; view.Share+=(job.Leaving ? -dt : dt)/Way; }
                    if(view.Share<job.Haul-.12f) view.Share=MoveTowards(view.Share,job.Haul,3*dt/Way);
                    view.Share=Clamp01(Min(view.Share,job.Haul+.2f));
                }
                if(job!=busy) { if(view.Share>=Latched) full|=1<<job.Bed%ShipPlan.Slings.Abreast; Put(view,Along(bay,job,view.Share),dt); }
            }
            if(busy!=null)
            {
                Moving=powered;
                var view=views[busy.Id];
                float s=view.Share;
                var at=Along(bay,busy,s);
                if(s>=1) row.X=MoveTowards(row.X,at.position.x,4*dt);
                else if(s>Grips) row.X=MoveTowards(row.X,at.position.x,dt>0 ? Max(9*dt,.02f) : 0);
                else row.X=Lerp(row.X,at.position.x,1-Exp(-7*dt));
                row.Drop=s>Lifted ? Down(s) : MoveTowards(row.Drop,1,3.2f*dt);
                Sway(row,was,s,dt);
                if(s>Lifted && s<1)
                {
                    // It hangs from the yoke and leans with it.
                    var lean=Quaternion.Euler(row.Lean.y*Rad2Deg,0,-row.Lean.x*Rad2Deg);
                    var pivot=at.position+Vector3.up*Hang;
                    at=new Pose(pivot+lean*(Vector3.down*Hang),lean*at.rotation);
                }
                Put(view,at,dt);
                // The lines go down to the grip before it is taken up.
                row.Reach=s>=Lifted ? 0 : Max(0,Yoke(row.Drop)-Hang-at.position.y)*InverseLerp(Grips-.09f,Grips-.01f,s);
                float done=s<Grips ? 0 : s<Latched ? 1 : 2;
                if(done!=row.Clack)
                {
                    if(own && game.sounds && Near) game.Clamp(done>row.Clack);
                    row.Clack=done;
                }
                if(s>=Latched && s<1) full|=1<<busy.Bed%ShipPlan.Slings.Abreast;
            }
            else
            {
                (row.Reach,row.Clack,row.Lean,row.Swing)=(MoveTowards(row.Reach,0,2*dt),2,default,default);
                if(row.Idle>.5f)
                {
                    row.X=MoveTowards(row.X,bay.Side*Park,2.6f*dt);
                    if(Abs(row.X)<=Inner) row.Drop=MoveTowards(row.Drop,0,2.4f*dt);
                }
            }
            float tight=busy==null && full!=0 && row.Idle>.15f ? 1 : 0;
            row.Tight=MoveTowards(row.Tight,tight,dt/.42f);
            driving|=row.X!=was || row.Drop!=drop || row.Reach!=reach || row.Tight!=tension;
            Lay(row,number,full,z);
        }

        bool Near => Nearby(game.eyes.transform.position);
        internal bool Nearby(Vector3 position) => (root.TransformPoint(bay.tray.center)-position).sqrMagnitude<400;

        void Put(View view,Pose at,float dt)
        {
            if(view.Slip!=Vector3.zero)
            {
                // Out of the hands and down, in a third of a second.
                view.Slip=Vector3.MoveTowards(view.Slip*Exp(-7*dt),Vector3.zero,.35f*dt);
                at.position+=view.Slip;
            }
            view.Root.SetLocalPositionAndRotation(at.position,at.rotation);
        }

        Vector3 pace;
        Vector3 shove;
        // What the hull does to everything that hangs from it, once a frame.
        internal void Feel(Expedition game,float dt)
        {
            if(!(dt>0)) return;
            var speed=game.Local.Velocity;
            shove=game.Aloft && !game.InOrbit ? Vector3.ClampMagnitude(Quaternion.Inverse(game.Rotation)*((pace-speed)/dt-speed*(.012f*speed.magnitude)),14) : Vector3.zero;
            pace=speed;
        }

        void Sway(Row row,float was,float s,float dt)
        {
            if(!(dt>0)) return;
            float speed=(row.X-was)/dt, pull=Clamp((row.Speed-speed)/dt,-9,9);
            row.Speed=speed;
            bool loose=s>Lifted && s<Under+.05f;
            if(!loose) { row.Lean*=Exp(-12*dt); row.Swing=default; return; }
            for(float left=Min(dt,.1f);left>0;left-=.01f)
            {
                float h=Min(left,.01f);
                row.Swing+=(-28*row.Lean-3.2f*row.Swing+new Vector2(pull+shove.x,shove.z)*2.6f)*h;
                row.Lean=Vector2.ClampMagnitude(row.Lean+row.Swing*h,own && game.Aloft ? .7f : .16f);
            }
        }

        // The frame, its slides and the sling of one row.
        void Lay(Row row,int number,int full,float z)
        {
            Slides(row,z);
            row.Yoke.localPosition=new(bay.Side*row.X,-row.Reach,0);
            bool lines=row.Reach>.01f;
            for(int s=0;s<2;s++)
            {
                float side=row.Mid[s].localPosition.z, inner=side-.04f*Sign(side);
                row.Runner[s].localPosition=new(bay.Side*row.X,0,side);
                if(row.Line[s].gameObject.activeSelf!=lines) row.Line[s].gameObject.SetActive(lines);
                if(lines) { row.Line[s].localPosition=new(bay.Side*row.X,0,inner); row.Line[s].localScale=new(1,row.Reach,1); }
            }
            if(row.Drawn==row.Tight && row.Hung==full) return;
            (row.Drawn,row.Hung)=(row.Tight,full);
            row.Under.Clear();
            for(int i=0;i<ShipPlan.Slings.Abreast;i++)
                if((full&1<<i)!=0)
                {
                    var p=bay.Place(number*ShipPlan.Slings.Abreast+i);
                    float low=p.y-Feet-.004f-.05f*Sin(PI*row.Tight);
                    row.Under.Add(new(p.x-Size.z*.5f,low));
                    row.Under.Add(new(p.x+Size.z*.5f,low));
                }
            Across(row,number,z);
        }

        void Slides(Row row,float z)
        {
            float y=Yoke(row.Drop), end=Max(Inner,bay.Side*row.X+.12f), mid=Inner+(end-Inner)*.5f;
            row.Base.localPosition=new(0,y,z);
            row.Base.localRotation=bay.Side<0 ? Quaternion.Euler(0,180,0) : Quaternion.identity;
            for(int s=0;s<2;s++)
            {
                float side=row.Mid[s].localPosition.z;
                row.Mid[s].localPosition=new(mid-Rail*.5f,0,side);
                row.Tip[s].localPosition=new(end-Rail*.5f,0,side);
            }
        }

        void Across(Row row,int number,float z)
        {
            // From the far eye under all of them to the near one.
            Vector3 far=bay.eyes[2*number], near=bay.eyes[2*number+1];
            if(far.x*bay.Side>0) (far,near)=(near,far);
            Draw(row.Sling,row.Hook,new(far.x,far.y),new(near.x,near.y),row.Under,row.Tight,p=>new Vector3(p.x,p.y,z),Vector3.forward);
        }

        // Two more along her, which keep everything from sliding. They come last.
        void Tie(float dt)
        {
            float low=0, idle=9;
            under.Clear();
            for(int r=0;r<rows.Length;r++)
            {
                idle=Min(idle,rows[r].Idle);
                if(rows[r].Hung<=0) continue;
                low=bay.Place(r*ShipPlan.Slings.Abreast).y-Feet-.009f;
                under.Add(new(bay.Row(r)-Size.x*.5f,low));
                under.Add(new(bay.Row(r)+Size.x*.5f,low));
            }
            tied=MoveTowards(tied,under.Count>0 && idle>.7f ? 1 : 0,dt/.5f);
            float key=tied+4*under.Count;
            if(key==drawn) return;
            drawn=key;
            for(int i=0;i<2;i++)
            {
                Vector3 a=bay.eyes[2*rows.Length+i], b=bay.eyes[2*rows.Length+2+i];
                points.Clear();
                points.AddRange(under);
                Draw(along[i],ends[i],new(a.z,a.y),new(b.z,b.y),points,tied,p=>new Vector3(a.x,p.y,p.x),Vector3.right);
            }
        }
        readonly List<Vector2> under=new(), points=new();

        readonly List<Vector2> path=new();
        readonly List<Vector3> corners=new(), normals=new();
        readonly List<int> faces=new();

        // A band drawn tight from eye to eye below everything, as far as it has come.
        void Draw(Mesh mesh,Transform hook,Vector2 from,Vector2 to,List<Vector2> under,float drawn,System.Func<Vector2,Vector3> place,Vector3 broad)
        {
            const float Half=.024f, Stub=.075f;
            path.Clear();
            under.Add(from);
            under.Add(to);
            under.Sort((a,b)=>a.x.CompareTo(b.x));
            foreach(var p in under)
            {
                while(path.Count>1)
                {
                    Vector2 a=path[^2], b=path[^1];
                    if((b.x-a.x)*(p.y-a.y)-(b.y-a.y)*(p.x-a.x)>0) break;
                    path.RemoveAt(path.Count-1);
                }
                path.Add(p);
            }
            if(from.x>to.x) path.Reverse();
            float length=0;
            for(int i=1;i<path.Count;i++) length+=(path[i]-path[i-1]).magnitude;
            float left=length*SmoothStep(0,1,drawn);
            if(left<Stub) { path.Clear(); path.Add(from); path.Add(from+Vector2.down*Stub); left=Stub; }
            corners.Clear();
            normals.Clear();
            faces.Clear();
            Vector2 end=from;
            var way=Vector2.right;
            for(int i=1;i<path.Count && left>1e-4f;i++)
            {
                Vector2 a=path[i-1], b=path[i];
                float run=(b-a).magnitude;
                if(run<1e-4f) continue;
                way=(b-a)/run;
                if(run>left) b=a+way*left;
                left-=run;
                end=b;
                var up=(place(a+new Vector2(-way.y,way.x))-place(a)).normalized;
                for(int side=0;side<2;side++)
                {
                    int first=corners.Count;
                    var lift=up*(side==0 ? .0015f : -.0015f);
                    corners.Add(place(a)-broad*Half+lift); corners.Add(place(a)+broad*Half+lift);
                    corners.Add(place(b)-broad*Half+lift); corners.Add(place(b)+broad*Half+lift);
                    for(int k=0;k<4;k++) normals.Add(side==0 ? up : -up);
                    bool turn=Vector3.Dot(Vector3.Cross(corners[first+1]-corners[first],corners[first+2]-corners[first]),normals[first])>0;
                    if(turn) { faces.Add(first); faces.Add(first+1); faces.Add(first+2); faces.Add(first+2); faces.Add(first+1); faces.Add(first+3); }
                    else { faces.Add(first); faces.Add(first+2); faces.Add(first+1); faces.Add(first+2); faces.Add(first+3); faces.Add(first+1); }
                }
            }
            mesh.Clear();
            mesh.SetVertices(corners);
            mesh.SetNormals(normals);
            mesh.SetTriangles(faces,0);
            mesh.RecalculateBounds();
            Vector3 lie=place(end+way)-place(end);
            hook.SetLocalPositionAndRotation(place(end),Quaternion.LookRotation(broad,Vector3.Cross(broad,lie.normalized)));
        }

        void Hum(float dt)
        {
            if(!motor) return;
            bool runs=powered && driving && dt>0;
            float gain=runs && game.sounds ? .07f*game.Settings.cabin*game.sounds.Others : 0;
            motor.volume=powered ? MoveTowards(motor.volume,gain,.25f*dt) : 0;
            motor.pitch=1.35f;
            if(motor.volume>0)
            {
                if(!motor.clip) motor.clip=MakerSound.Motor;
                if(!motor.isPlaying) motor.Play();
            }
            else if(motor.isPlaying) motor.Pause();
        }

        // --- The machine that the ship belongs to ---

        float pause;
        bool aloft, told;
        int look;

        internal void Decide(Expedition game,float jolt,float dt)
        {
            if(!(dt>0)) return;
            bool flies=game.Aloft;
            float speed=game.Local.Velocity.magnitude;
            if(flies && !aloft) CastOff();
            aloft=flies;
            for(int r=0;r<rows.Length;r++)
            {
                if(Active(r) is not Shipment job) continue;
                if(flies && job.Haul<=Grips) { Lower(job); continue; }
                // Nothing is let down in the air. The winch takes it in again when she flies calmly.
                if(flies) job.Leaving=false;
                float pace=!flies ? 1 : speed<8 ? .6f : 0;
                // The brake holds the load without power. Wind and impacts still act on it.
                if(flies && !game.InOrbit && speed>70 && job.Haul<Under)
                {
                    Fall(job);
                    game.CargoReport("SLING CARGO LOST / "+job.Contents);
                    continue;
                }
                if(!powered || pace==0) continue;
                if(job.Leaving ? job.Haul>=1 && (rows[r].Tight>.05f || Abs(rows[r].X-bay.Place(job.Bed).x)>.02f) : job.Haul>Grips && rows[r].Tight>.05f) continue;
                if(!flies && Crowded(job)) continue;
                driving=true;
                float was=job.Haul;
                job.Haul=Clamp01(job.Haul+(job.Leaving ? -1 : 1)*pace*dt/Way);
                if(job.Leaving && job.Haul<=Grips) { Lower(job); game.Manifest.Persist(game); continue; }
                if(job.Haul>=1) { job.Revision++; game.Manifest.Persist(game); }
                else
                {
                    const int samples=9;
                    if((int)(was*samples)!=(int)(job.Haul*samples)) job.Revision++;
                }
            }
            if(powered && driving) game.Power.Motor(MotorKW,dt);
            Hum(dt);
            if(hung.Count>0 && jolt>3) Burst(jolt);
            if(hung.Count>0 && !game.InOrbit && game.Local.Clearance<4) Drag(speed);
            if(powered && Working!=0 && Powered && (pause-=dt)<=0) Continue();
        }

        // On the ground beside her, as an ordinary case.
        void Lower(Shipment job)
        {
            game.Manifest.Drop(job,game.Ashore(job.Stand));
            (job.Haul,job.Leaving)=(0,false);
        }

        void CastOff()
        {
            Working=0;
            float kg=0;
            bool half=false;
            foreach(var job in hung) { if(Borne(job)) kg+=job.Kilograms; half|=job.Haul>Grips && job.Haul<1; }
            if(half) game.CargoReport("CARGO HANGING OUTSIDE / FLY SLOWLY");
            else if(kg>Rated && !told) { told=true; game.CargoReport($"SLING OVERLOAD / {kg:N0} OF {Rated:N0} KG"); }
        }

        // Somebody stands in the way of the case, so it waits.
        bool Crowded(Shipment job)
        {
            if(job.Haul is <Grips or >Under || !Occupied(Along(bay,job,job.Haul).position)) return false;
            if(Time.time-asked>4) game.Tell("The box waits until you step aside");
            asked=Time.time;
            return true;
        }
        float asked=float.NegativeInfinity;

        bool Occupied(Vector3 at,float x=.5f,float z=.5f)
        {
            bool Close(Vector3 feet) => Abs(feet.z-at.z)<z && Abs(feet.x-at.x)<x && feet.y<at.y+.5f;
            if(game.Outside && Close(game.transform.position)) return true;
            if(game.Crew?.Active==true)
                foreach(var p in game.Crew.Pilots) if(p.Peer!=game.Crew.LocalPeer && p.Aboard==game.FreightPeer && p.Frame.Outside && Close(p.Frame.Feet)) return true;
            return false;
        }

        // The next one of all that stand beside her, or of all that hang below.
        void Continue()
        {
            pause=.45f;
            if(!game.FreightLanded) { Working=0; return; }
            if(Working>0)
            {
                Shipment next=null;
                float near=float.PositiveInfinity;
                int row=-1;
                Pose spot=default;
                foreach(var (job,at) in Waiting())
                {
                    float off=at.position.x*bay.Side;
                    if(off>=near) continue;
                    int r=Free(at.position.z,true);
                    if(r<0) continue;
                    (next,near,row,spot)=(job,off,r,at);
                }
                if(next!=null)
                {
                    if(!Hook(next,game.FreightPeer,row,spot)) Working=0;
                }
                else if(!Moving) Working=0;
                return;
            }
            bool left=false, tried=false;
            string blocked=null;
            for(int r=0;r<rows.Length;r++)
            {
                if(Outer(r) is not Shipment job) continue;
                left=true;
                if(Active(r)!=null) continue;
                tried=true;
                if(Release(job,game.FreightPeer,out blocked)) return;
            }
            if(!left) Working=0;
            else if(tried && !Moving) { Working=0; game.Tell(blocked ?? "No room beside her"); }
        }

        // From below, each case presents its own patch of webbing. Stop at the
        // first case the glove would meet, even when looking along a full row.
        internal Shipment Latch(Ray ray)
        {
            var local=new Ray(root.InverseTransformPoint(ray.origin),root.InverseTransformDirection(ray.direction));
            if(local.origin.y>=bay.Rim) return null;
            float reach=1.1f;
            Shipment found=null;
            foreach(var job in hung)
            {
                if(job.Stage!=FreightStage.Slung || job.Leaving || job.Haul<1) continue;
                var box=new Bounds(bay.Place(job.Bed),new Vector3(Size.z,Size.y,Size.x));
                if(!box.IntersectRay(local,out float distance) || distance>=reach) continue;
                (found,reach)=(job,distance);
            }
            return found;
        }

        // The case nearest the side in this row, which is the one that can come out.
        internal Shipment Outer(int row)
        {
            Shipment found=null;
            foreach(var job in hung)
                if(job.Bed/ShipPlan.Slings.Abreast==row && job.Haul>=1 && !job.Leaving && (found==null || job.Bed>found.Bed)) found=job;
            return found;
        }

        // The next place of a row, counted in from the far side, or -1.
        int Place(int row)
        {
            int next=0;
            foreach(var job in hung) if(job.Bed/ShipPlan.Slings.Abreast==row) next=Max(next,job.Bed%ShipPlan.Slings.Abreast+1);
            return next<ShipPlan.Slings.Abreast ? row*ShipPlan.Slings.Abreast+next : -1;
        }

        // The row nearest to this place along her that has room.
        internal int Free(float z,bool idle=false)
        {
            int best=-1;
            for(int r=0;r<rows.Length;r++)
                if(Place(r)>=0 && !(idle && Active(r)!=null) && (best<0 || Abs(bay.Row(r)-z)<Abs(bay.Row(best)-z))) best=r;
            return best;
        }

        internal int Hung { get { int n=0; foreach(var job in hung) if(!job.Leaving) n++; return n; } }

        // Cases on the ground that she can reach from where she stands.
        internal IEnumerable<(Shipment job,Pose at)> Waiting()
        {
            var ledger=game.Freight;
            for(int i=0;i<(ledger?.Capacity??0);i++)
                if(ledger[i] is { Stage:FreightStage.Ground } job && job.Spot.Locate(game,out var at) &&
                    at.position.x*bay.Side>bay.Flank-.75f && at.position.x*bay.Side<bay.Flank+Beside+Next*Lane+.25f &&
                    Abs(at.position.z-bay.tray.center.z)<bay.tray.size.z*.5f+.35f && Abs(at.position.y-Feet-bay.Ground)<.6f) yield return (job,at);
        }

        // Where a case stands beside this row, the number of places away from the hull.
        string Spot(int row,int away,bool lowering,out Pose at)
        {
            at=new Pose(new Vector3(bay.Side*(bay.Flank+Beside+Next*away),bay.Ground,bay.Row(row)),Quaternion.Euler(0,90,0));
            if(!game.Ashore(at).Locate(game,out var ground) || Abs(ground.position.y-Feet-bay.Ground)>.7f)
                return "Settle on level ground";
            at=ground;
            // The pilot can stand in the first spot to operate the sling.
            // Let the winch start there. Crowded holds it until the way is clear.
            if((!lowering || away>0) && Occupied(at.position)) return "Step aside from the slings";
            foreach(var (_,other) in Waiting())
                if(Abs(other.position.x-at.position.x)<.31f && Abs(other.position.z-at.position.z)<.5f) return "No room beside her     Take a box away";
            foreach(var job in hung)
                if((job.Haul<=Lifted || job.Leaving) && Abs(job.Rest.x-at.position.x)<.31f && Abs(job.Rest.z-at.position.z)<.5f) return "Wait for the slings";
            int n=Physics.OverlapBoxNonAlloc(root.TransformPoint(at.position+Vector3.up*.06f),Size*.5f,solids,root.rotation*at.rotation,Physics.DefaultRaycastLayers,QueryTriggerInteraction.Ignore);
            for(int i=0;i<n;i++)
                if(solids[i].name!="Ocean island" && solids[i].transform!=game.transform) return "Land with clear ground beside the slings";
            return null;
        }
        readonly Collider[] solids=new Collider[16];

        // --- Hands ---

        Vector3? from;

        // Out of a pair of hands. It is set down beside the row, and she takes it from there.
        bool Hand(Shipment job,int peer,int row,out string blocked)
        {
            blocked=null;
            if(!Powered) return false;
            if(Place(row)<0) row=Free(bay.Row(row));
            if(row<0) return false;
            var at=default(Pose);
            for(int k=0;k<Lane;k++)
            {
                blocked=Spot(row,k,false,out at);
                if(blocked==null) break;
            }
            if(blocked!=null) return false;
            if(peer==game.FreightPeer) from=root.InverseTransformPoint(game.eyes.transform.position+game.eyes.transform.forward*.55f+Vector3.down*.35f);
            return Hook(job,peer,row,at);
        }

        bool Hook(Shipment job,int peer,int row,Pose at)
        {
            int place=Place(row);
            return place>=0 && game.Manifest.Act(game,job.Slot,FreightAction.Sling,peer,place,default,at) && Follow(job);
        }

        bool Follow(Shipment job)
        {
            if(!hung.Contains(job)) hung.Add(job);
            return true;
        }

        bool Release(Shipment job,int peer,out string blocked)
        {
            blocked=null;
            if(!Powered) return false;
            int row=job.Bed/ShipPlan.Slings.Abreast;
            blocked=Spot(row,0,true,out var at);
            if(blocked!=null) return false;
            // As far out as the way there is free.
            for(int k=1;k<Lane;k++)
            {
                if(Spot(row,k,true,out var there)!=null) break;
                at=there;
            }
            return game.Manifest.Act(game,job.Slot,FreightAction.Unsling,peer,job.Bed,default,at);
        }

        // Everything in or everything out. The same again stops after the cases that are on their way.
        internal bool All(int way)
        {
            if(!Powered) return false;
            if(Working==way) { Working=0; return true; }
            if(!game.FreightLanded) return false;
            if(way<0 ? Hung==0 : Free(0)<0 || !Any()) return false;
            (Working,pause)=(way,0);
            return true;
        }
        internal bool Any() { foreach(var _ in Waiting()) return true; return false; }

        internal bool Ask(Shipment job,int peer,FreightAction action,int row) => Ask(job,peer,action,row,out _);

        internal bool Ask(Shipment job,int peer,FreightAction action,int row,out string blocked)
        {
            blocked=null;
            return action switch
            {
                FreightAction.Sling=>Hand(job,peer,Clamp(row,0,rows.Length-1),out blocked),
                FreightAction.Unsling=>job==Outer(job.Bed/ShipPlan.Slings.Abreast) && Release(job,peer,out blocked),
                FreightAction.SlingAll=>All(1),
                FreightAction.UnslingAll=>All(-1), _=>false
            };
        }

        bool LoadingSide(Vector3 local) => local.x*bay.Side>bay.Flank-.1f;

        internal bool OnLoadingSide(Vector3 eyes) => LoadingSide(root.InverseTransformPoint(eyes));

        // The row that the sight line meets, from the ground up to the lower flank.
        internal bool Aim(Ray ray,out int row,float near=Expedition.HandReach)
        {
            row=-1;
            var local=new Ray(root.InverseTransformPoint(ray.origin),root.InverseTransformDirection(ray.direction));
            float outer=bay.Flank+.08f, inner=.2f;
            for(int r=0;r<rows.Length;r++)
            {
                float reach=r==0 || r==rows.Length-1 ? .42f : .3f;
                var box=new Bounds(new Vector3(bay.Side*(outer+inner)*.5f,(bay.Ground+bay.Rim+.62f)*.5f,bay.Row(r)),
                    new Vector3(outer-inner,bay.Rim+.62f-bay.Ground,2*reach));
                if(!box.IntersectRay(local,out float d) || d>=near) continue;
                (near,row)=(d,r);
            }
            return row>=0 && LoadingSide(local.origin);
        }

        // --- What gives ---

        // The ground comes nearer than a case hangs, in a hard landing, in a slide or
        // because the legs are gone. At rest one look a frame is enough.
        void Drag(float speed)
        {
            int torn=0;
            string name=null;
            bool moves=speed>1.5f;
            for(int i=moves ? hung.Count : 1;i>0 && hung.Count>0;i--)
            {
                look=(look+1)%hung.Count;
                var job=hung[look];
                if(!Borne(job)) continue;
                var at=Along(bay,job,job.Haul);
                if(!game.Ashore(at).Locate(game,out var ground)) return;
                if(ground.position.y-at.position.y<(moves ? .05f : .14f)) continue;
                Wear(job,speed);
                Fall(job);
                (name,torn)=(job.Contents,torn+1);
            }
            if(torn==0) return;
            // One line for all of them, also when they go one after the other.
            ripped=Time.time-ripping<3 ? ripped+torn : torn;
            ripping=Time.time;
            game.CargoReport(ripped==1 ? "TORN OFF BELOW / "+name : ripped+" BOXES TORN OFF BELOW");
            game.Clamp(false);
        }
        int ripped;
        float ripping=float.NegativeInfinity;

        // What a sling holds against the weight of its cases and the knock that stops them.
        void Burst(float jolt)
        {
            float g=(float)Orbit.GravityAt(game.Altitude);
            for(int r=0;r<rows.Length;r++)
            {
                float kg=0;
                foreach(var job in hung) if(job.Bed/ShipPlan.Slings.Abreast==r && Borne(job)) kg+=job.Kilograms;
                if(kg*(g+jolt*jolt/(2*Give))<Strength) continue;
                int n=0;
                for(int i=hung.Count-1;i>=0;i--)
                {
                    var job=hung[i];
                    if(job.Bed/ShipPlan.Slings.Abreast!=r || !Borne(job)) continue;
                    Wear(job,jolt);
                    Fall(job);
                    n++;
                }
                game.CargoReport(n==1 ? "SLING BROKE / BOX LOST" : $"SLING BROKE / {n} BOXES LOST");
            }
        }

        static void Wear(Shipment job,float speed)
        {
            // Ore boxes use Condition for the fraction filled, set by Shipment.Hold.
            if(job.Kind==FreightKind.Ore) return;
            job.Condition=Max(0,job.Condition-Clamp01((speed*speed-36)/950));
        }

        void Fall(Shipment job)
        {
            hung.Remove(job);
            var at=Along(bay,job,job.Haul);
            (job.Haul,job.Leaving)=(0,false);
            job.Revision++;
            if(game.InOrbit || !game.Ashore(at).Locate(game,out var ground)) { game.Spill(job,at.position,Vector3.zero); return; }
            float drop=at.position.y-ground.position.y;
            Wear(job,Sqrt(Max(0,2*(float)Orbit.GravityAt(game.Altitude)*drop)));
            if(drop>1.5f) game.Fling(null,at.position);
            // She would stand on it. The side is where it goes.
            else at.position.x=bay.Side*(bay.Flank+Beside+.3f*(job.Bed%ShipPlan.Slings.Abreast));
            game.Manifest.Drop(job,game.Ashore(at));
        }

        public void Dispose()
        {
            foreach(var row in rows) if(row.Sling) Object.Destroy(row.Sling);
            foreach(var mesh in along) if(mesh) Object.Destroy(mesh);
            if(web) Object.Destroy(web);
            frame.Dispose();
            rail.Dispose();
            tip.Dispose();
            yoke.Dispose();
            hook.Dispose();
            runner.Dispose();
            line.Dispose();
            if(root) Object.Destroy(root.gameObject);
        }
    }

    public sealed partial class Expedition
    {
        internal Shipment SlingLatch()
        {
            if(RelayHands?.Caught!=null || !InOrbit || Hull!=ShipType.Swift || Crew.Visiting || Walk.State!=Spacewalk.Phase.Adrift ||
                Walk.Line.On==Lifeline.Rail.None || Walk.Returning || Walk.Hauling || Walk.Gripping ||
                !Inventory.OnFoot(this) || Pack.Open || Pack.Scoped || !CraneHands) return null;
            return Cargo.Slings?.Latch(new Ray(eyes.transform.position,eyes.transform.forward));
        }

        enum Slinging { None, Hang, Drop, TakeIn, LetDown }
        Slinging slinging;
        int slingRow;

        // The slings under the ship at hand, from the side where boxes come in, and
        // the plate beside the door, which does the same for all of them.
        bool AimSlings(Ray ray)
        {
            slinging=Slinging.None;
            if(Cargo.Slings is not LoadSlings slings || Freight==null) return false;
            var held=Freight.CarriedBy(FreightPeer);
            int count=slings.Hung, most=slings.Bay.Count;
            string sum=$"     {count} of {most}";
            if(systems.Board?.Target(ray) is string plate && plate.StartsWith("Slings",System.StringComparison.Ordinal))
            {
                slinging=plate=="Slings in" ? Slinging.TakeIn : Slinging.LetDown;
                Prompt=systems.Board.Label(plate)+sum;
            }
            else
            {
                // The ground socket sits on this flank. Let its precise target win
                // over the broad row unless the pilot is handing us a case.
                if(held==null && Home!=null && Home.AimPort(ray,out _,HomeReach)) return false;
                if(!slings.Aim(ray,out slingRow,FreightReach)) return false;
                int waiting=0;
                if(held==null) foreach(var _ in slings.Waiting()) waiting++;
                var outer=slings.Outer(slingRow);
                if(held!=null)
                {
                    bool full=slings.Free(slings.Bay.Row(slingRow))<0;
                    slinging=full ? Slinging.None : Slinging.Hang;
                    Prompt=(full ? "The slings are full" : "E   Hang it in the slings")+sum;
                }
                else if(outer!=null)
                {
                    slinging=Slinging.Drop;
                    if(waiting>0) OfferAction(Alternative.TakeIn,"Let down box",outer,slingRow);
                    Prompt="E   Let down "+outer.Contents+(waiting>0 ? $"     F   Take in {Boxes(waiting)}" : "")+sum;
                }
                else if(waiting>0 && count<most)
                {
                    slinging=Slinging.TakeIn;
                    Prompt="E   Take in "+Boxes(waiting)+sum;
                }
                else if(slings.Powered || !slings.Busy(slingRow)) return false;
            }
            if(!slings.Powered)
            {
                slinging=Slinging.None;
                Prompt=Power.Live ? "Low ship power" : "No power";
            }
            focus=Use.Freight;
            freightSlot=-1;
            return true;
        }

        static string Boxes(int n) => n==1 ? "the box beside her" : n+" boxes";

        // F does for all that stand here what E does for one.
        bool SlingAll()
        {
            if(focus!=Use.Freight || slinging!=Slinging.Drop) return false;
            slinging=Slinging.TakeIn;
            return HandleSlings();
        }

        bool HandleSlings()
        {
            if(slinging==Slinging.None || Cargo.Slings is not LoadSlings slings || !slings.Powered) return false;
            bool guest=Crew.Visiting;
            // Any line of the ledger will do to ask the captain for all of them.
            Shipment job=slinging==Slinging.Hang ? Freight.CarriedBy(FreightPeer) : slinging==Slinging.Drop ? slings.Outer(slingRow) : null;
            if(job==null) for(int i=0;i<Freight.Capacity && job==null;i++) job=Freight[i];
            var action=slinging switch { Slinging.Hang=>FreightAction.Sling, Slinging.Drop=>FreightAction.Unsling, Slinging.TakeIn=>FreightAction.SlingAll, _=>FreightAction.UnslingAll };
            string blocked=null;
            bool done=job!=null && (guest ? Crew.RequestFreight(job.Slot,action,slingRow) : FreightLanded && slings.Ask(job,FreightPeer,action,slingRow,out blocked));
            if(done) { if(sounds && action is FreightAction.Sling) sounds.Cargo(false); return true; }
            Refused();
            Notify(!FreightLanded ? "Land on firm ground first" : slinging switch
            {
                Slinging.LetDown=>"Nothing hangs in the slings", Slinging.TakeIn=>slings.Free(0)<0 ? "The slings are full" : "Set boxes opposite the door side",
                _=>blocked ?? "No room beside her"
            },2.4f);
            return true;
        }
    }
}
