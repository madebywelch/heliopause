using Unity.Collections;
using UnityEngine;
using static Heliopause.TurnstoneModel;

namespace Heliopause
{
    // One reversible movement for packing, drilling and making up the string.
    // Pausing halfway through a joint leaves the pipe in the same hand.
    internal sealed class WellMotion : System.IDisposable
    {
        float clock,front;
        internal WellCopy Remote;
        int stock=-1;
        Held stringLoad,port,starboard,head=Held.Head;
        bool active;

        internal string Ground { get; private set; }
        // The bit is in rock or in ore below the head of the rock.
        internal bool Stone { get; private set; }
        Place bore;
        float surface,rockTop,top,placer,sand;
        // How hard the ground works the drill, and how much of that shows by now.
        float hard,shake;
        Transform mast;
        NativeArray<Lode> lodes;
        Matter last;
        Material chips;
        Mesh clod;
        Matrix4x4[] flight;
        readonly WellSpoil spoil=new();

        void ClearBore()
        {
            if(lodes.IsCreated) lodes.Dispose();
            Ground=null;
            Stone=false;
            last=Matter.Air;
        }

        public void Dispose()
        {
            ClearBore();
            spoil.Dispose();
            Object.Destroy(chips);
            Object.Destroy(clod);
            Remote?.Dispose();
        }

        // The feet stay fixed through every pipe change. Survey the column once.
        void Survey(Place axis)
        {
            bore=axis;
            int world=bore.World;
            double x=bore.East,z=bore.North;
            var near=new System.Collections.Generic.List<Lode>();
            Strata.Near(world,x,z,2,near);
            lodes=new NativeArray<Lode>(near.ToArray(),Allocator.Persistent);
            if(world==OceanWorld.World && GroundLedger.TryField(x,z,out var field))
            {
                var column=field.At(x,z);
                surface=column.height;
                rockTop=column.head;
            }
            else
            {
                var layers=Strata.Layers(world,x,z);
                surface=layers.x;
                rockTop=surface-layers.y;
            }
            top=GroundLedger.Top(world,x,z,surface);
            placer=Strata.Placer(world,x,z,surface);
            sand=Strata.Sand(world,x,z,surface);
            if(chips) return;
            chips=new Material(Resources.Load<Shader>("PackedSoil")) { enableInstancing=true };
            clod=GroundStream.Clod();
            flight=new Matrix4x4[56];
        }

        // What the bit meets that far down.
        Matter Meet(float depth,out bool stone)
        {
            double x=bore.East,z=bore.North;
            float y=top-depth;
            bool filled=bore.World==OceanWorld.World && GroundLedger.TryField(x,z,out var field) &&
                field.Evaluate(x,y,z,field.At(x,z)).spoil;
            stone=y<=rockTop && !filled;
            return Lode.At(x,y,z,surface,rockTop,filled,placer,lodes,out _,sand);
        }

        Color Tint(Matter matter) => matter>=Matter.Quartz ? OreEye.Tint(matter).linear :
            CrashPlume.Tint(bore.World,bore.East,bore.North,matter==Matter.Rock?1:0);

        // The ground round the hole, after Show. A well that was drilled before this
        // session, or out of sight, has the same heap as one that was watched.
        internal void Outside(Expedition game,in WellState well,in CrewFrame frame,float dt)
        {
            if(well.Attached && well.Depth>0 && !frame.Orbit && frame.World==well.Bed.World && CrewCoordinates.Valid(frame))
            {
                var axis=Drilling.Axis(frame);
                bool alone=!lodes.IsCreated;
                if(well.Depth>spoil.Depth || !spoil.At(axis))
                {
                    if(alone) Survey(axis);
                    spoil.Begin(axis,frame.Rotation*(WellSpoil.Mouth-new Vector3(0,0,2.35f)),CrashPlume.Tint(bore.World,bore.East,bore.North,0));
                    while(spoil.Depth<well.Depth)
                    {
                        float next=Mathf.Min(well.Depth,spoil.Depth+.25f);
                        spoil.Add(next,Tint(Meet(next,out _)));
                    }
                    if(alone && well.Phase!=Pump.Sinking) ClearBore();
                }
            }
            spoil.Show(game,clod,well.Phase==Pump.Sinking && Ground!=null && well.FeedTime>=WellState.Joint,hard,dt);
        }

        void Cut(Transform root,in CrewFrame frame,in WellState well)
        {
            if(!lodes.IsCreated) Survey(Drilling.Axis(frame));
            var matter=Meet(well.Depth,out bool stone);
            Stone=stone;
            hard=Stone ? 1 : .2f;
            if(last!=matter)
            {
                last=matter;
                Ground=matter switch
                {
                    Matter.Soil=>GroundMatter.Sandy(bore.World,bore.East,bore.North)?"SAND":"SOIL",
                    Matter.Rock=>"ROCK", Matter.Spoil=>"SPOIL",
                    _=>Ore.Of(matter).Name.ToUpperInvariant()
                };
                chips.SetVector("_Tint",CrashPlume.Lit(Tint(matter)));
            }
            if(well.FeedTime<WellState.Joint) return;

            // A short spinning spray through the open jaws at the top of the stack.
            var matrix=root.localToWorldMatrix;
            for(int i=0;i<flight.Length;i++)
            {
                float t=Mathf.Repeat(clock*(1.6f+.1f*(i%5))+i*.618f,1);
                float angle=i*2.4f+clock*6;
                float r=.056f+t*(.12f+.035f*(i%7));
                var p=new Vector3(r*Mathf.Cos(angle),1.53f+(1.15f+.17f*(i%6))*t*(1-t),2.35f+r*Mathf.Sin(angle));
                float size=(.014f+.004f*(i%5))*Mathf.Clamp01((1-t)*6);
                flight[i]=matrix*Matrix4x4.TRS(p,Quaternion.Euler(i*31,t*530,i*73),new Vector3(size,size*.6f,size));
            }
            Graphics.RenderMeshInstanced(new RenderParams(chips) { shadowCastingMode=UnityEngine.Rendering.ShadowCastingMode.Off },
                clod,0,flight);
        }

        // Hard ground makes the bit chatter and bounce (Shuter and Teasdale, USGS TWRI
        // 2-F1, 1989). Tower, drive and string lean as one piece, so every joint stays
        // in line. They turn about the guides of the upper tower, where nothing has
        // room to give. At 3 mrad the head still clears the open jaws.
        void Shake(ChannelRig rig,float share,float edge,float dt,bool cutting)
        {
            const float Guides=3.08f, Lean=.003f, Hop=.003f;
            shake=Mathf.MoveTowards(shake,cutting?hard:0,dt/.4f);
            if(!mast)
            {
                var drive=rig.At("Drive");
                mast=drive.parent;
                if(mast.name!="Mast")
                {
                    var frame=mast;
                    mast=new GameObject("Mast").transform;
                    mast.SetParent(frame,false);
                    foreach(string body in new[]{"Tower","Drive","String"}) rig.At(body).SetParent(mast,false);
                }
            }
            float force=shake*edge;
            if(force==0) { rig.Place(mast,Vector3.zero,Quaternion.identity); return; }
            // Five turns a stroke, as the string makes. Three cones lift the bit three times a turn.
            float turn=share*10*Mathf.PI;
            var lean=new Vector2(Mathf.Cos(turn),Mathf.Sin(turn))*.4f+
                shake*1.2f*new Vector2(Mathf.PerlinNoise(clock*14,3.7f)-.5f,Mathf.PerlinNoise(8.3f,clock*14)-.5f);
            lean=Vector2.ClampMagnitude(lean,1)*(force*Lean*Mathf.Rad2Deg);
            var by=Quaternion.Euler(lean.y,0,-lean.x);
            var pivot=new Vector3(0,Guides,2.35f);
            rig.Place(mast,pivot-by*pivot+Vector3.up*(force*Hop*Mathf.Abs(Mathf.Sin(1.5f*turn))),by);
        }

        static float Share(float time,float start,float length) => Mathf.Clamp01((time-start)/length);
        static float Ease(float time,float start,float length) => Mathf.SmoothStep(0,1,Share(time,start,length));

        internal void Show(ShipRig ship,TurnstoneModel model,in WellState well,float dt,CrewFrame? frame=null)
        {
            if(!well.Attached && well.Grams==0 && !active) return;
            active=well.Attached || well.Grams>0;
            var rig=ship.Works;
            float fill=well.Volume/WellState.Litres;
            rig["tank 1"]=rig["tank 2"]=fill;
            if(!well.Attached && clock==0 && stock>=0 && Ground==null) { rig.Pose(); return; }
            clock=!well.Running || Mathf.Abs(clock-well.Clock)>1 ? well.Clock :
                Mathf.MoveTowards(clock,well.Clock,dt*(well.Phase==Pump.Lifting?2:1));
            if(well.Phase==Pump.Sinking && well.Depth>0 && frame is CrewFrame pose &&
                pose.World==well.Bed.World && CrewCoordinates.Valid(pose))
                Cut(ship.Root,pose,well);
            else if(Ground!=null) ClearBore();
            // The foot screws hold before the seal comes down. Only then
            // can the chute clear, the hose seat and the drill descend.
            rig["screws"]=1-Share(clock,0,5);
            rig["slats"]=1-Share(clock,5,4);
            rig["tower"]=Share(clock,10,7);
            rig["belly doors"]=Share(clock,17,3);
            rig["well"]=1-Share(clock,21,4);
            rig["chute"]=1-Share(clock,25,3);
            rig["well hose"]=Share(clock,28,2);
            var stroke=well;
            stroke.Clock=clock;
            int rod=stroke.Rod;
            float t=stroke.FeedTime;
            bool given=t>=WellState.Joint;
            float next=Share(t,5.9f,1.35f);
            float y=5.22f-WellState.Stroke*stroke.StrokeShare;
            rig["drive"]=rod==0 ? Mathf.Lerp(2.95f,5.46f,Share(clock,20,1))-.24f*Share(t,1.85f,.15f)-WellState.Stroke*stroke.StrokeShare :
                t<1.85f ? Mathf.Lerp(1.62f,5.46f,Share(t,0,1.35f)) : y+.24f*(1-Share(t,1.85f,.15f));
            rig["string"]=given ? y : 1.62f;
            rig["string turn"]=Mathf.Repeat(stroke.StrokeShare*1800,360);
            rig["jaws"]=clock<WellState.Raise ? 0 : 1-Share(t,2,.25f)+Share(t,7,.25f);
            int hand=rod%2;
            bool taken=t>=.24f;
            Held passing=!taken || given ? Held.Nothing : rod==0 ? Held.Head : Held.Pipe;
            // 13 inner and 25 outer pipe bays per drum. The first starboard
            // bay holds the head, and the first pipe comes from port.
            float Arm(bool star,string reach,string lift,string drum)
            {
                int side=star?0:1;
                int number=rod+(hand==side?0:1);
                int index=number/2;
                int k=number==0 ? 0 : 25-index+(star?1:0);
                float advance=number==0 ? 0 : k>0 ? 360f*k/26 : 360f*(12+k)/13;
                float swap=hand==side?Share(t,3,2):0;
                int j=k-1;
                float following=j>0 ? 360f*j/26 : 360f*(12+j)/13;
                if(number==0) following=360f*25/26;
                rig[drum]=(star?-1:1)*Mathf.LerpAngle(advance,following,swap);
                float ready=Mathf.Lerp(118,55,Ease(clock,29,.5f));
                if(hand!=side)
                {
                    rig[lift]=rig[reach]=0;
                    return Mathf.Lerp(ready,145.37f,next);
                }
                rig[lift]=.1f*(Share(t,.24f,.14f)-Share(t,1.85f,.15f));
                float slot=k>0 || number==0 ? .2257f : .3707f;
                rig[reach]=slot*(Share(t,0,.24f)-Share(t,.38f,.23f))+
                    .38f*(Share(t,1.6f,.25f)-Share(t,2,.25f));
                return Mathf.Lerp(ready,145.37f,Ease(clock,29.5f,1.5f))-
                    156.23f*Ease(t,.61f,.99f)+65.86f*Ease(t,2.25f,.52f);
            }
            rig["arm starboard"]=Arm(true,"reach starboard","lift starboard","drum starboard");
            rig["arm port"]=Arm(false,"reach port","lift port","drum port");
            rig.Pose();
            // Still again before the jaws close on the joint.
            Shake(rig,stroke.StrokeShare,Share(t,2.25f,.3f)*(1-Share(t,6.7f,.3f)),dt,
                well.Phase==Pump.Sinking && Ground!=null);

            Remote?.Draw(ship);
            int remaining=stroke.Stock;
            if(stock!=remaining) {
                stock=remaining;
                if(model) model.Pipes(stock);
                Remote?.Pipes(stock);
            }
            void Put(string place,ref Held before,Held after)
            {
                if(before==after) return;
                if(model) model.Hold(place,after);
                Remote?.Hold(place,after);
                before=after;
            }
            Put("Drum starboard",ref head,rod==0 && !taken?Held.Head:Held.Nothing);
            Put("Arm hand starboard",ref starboard,hand==0?passing:Held.Nothing);
            Put("Arm hand port",ref port,hand==1?passing:Held.Nothing);
            int joined=rod+(given?1:0);
            Put("String",ref stringLoad,joined==0?Held.Nothing:joined==1?Held.Head:Held.Pipe);

            front=well.Attached?Mathf.MoveTowards(front,well.Front,dt/WellState.Prime):0;
            float velocity=well.Phase==Pump.Drawing ? well.Rate/(float)Pool.Density(well.Bed.Kind)/4.418f : 0;
            var tint=well.Bed.Kind==Pool.Brine?new Color(.16f,.64f,.63f):new Color(.29f,.11f,.034f);
            if(well.Returning) velocity=-velocity;
            if(model) model.Flow(tint,front,velocity);
            Remote?.Flow(tint,front,velocity,dt);
        }
    }
}
