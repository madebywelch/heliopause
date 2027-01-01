using System.Collections.Generic;
using Unity.Mathematics;
using UnityEngine;
using static Heliopause.OceanWorld;

namespace Heliopause
{
    sealed partial class GroundTool
    {
        internal struct OreState
        {
            internal bool Aimed, Active, Spent;
            internal Vector3 Point, Normal, From; // From and Point are the ends of the last handoff.
            internal IReadOnlyList<Vector3> Way; // Mouth to Point, excluding both ends.
            internal Matter Ore;
            internal float Progress;
            // Receipt survives release and a change of target.
            internal int Serial;
            internal Vector3 PiecePoint;
            internal float PieceRadius;
            internal Matter PieceOre;
        }

        OreState mining;
        internal OreState Mining => mining;
        readonly List<Lode> faces=new();
        double3 anchor, centre, survey, previous, corner;
        int surveyed=-1;
        const float ChipRadius=.41f, Beat=.4f;
        float retry;
        bool advance;
        readonly List<Vector3> bends=new(1);
        readonly Collider[] obstacles=new Collider[4];
        CharacterController pilot;
        int sweep;
        bool locked;

        bool surfaceBlock, oreTooClose;

        // Measure from the moving floor at the mark, even while the player
        // is aiming at the rim. Keep this survey separate from the tool's aim.
        readonly List<Lode> markedBeds=new();
        (int world,ulong terrain,double east,double north)? markedSite;
        internal float? GraphiteDepth(double east,double north)
        {
            var site=(World,GroundKey(World),east,north);
            if(markedSite!=site)
            {
                Strata.Near(World,east,north,0,markedBeds);
                markedSite=site;
            }
            var field=GroundLedger.FaceField(World,east,north);
            var column=field.At(east,north);
            float top=field.Top(east,north);
            for(int i=0;i<=60;i++)
            {
                float y=top-i*.1f;
                if(y>column.head) continue;
                foreach(var body in markedBeds)
                {
                    if(body.ore!=Matter.Graphite ||
                        !body.Holds(new float3((float)(east-body.x),y-body.y,(float)(north-body.z)),column.height-y)) continue;
                    var sample=field.Evaluate(east,y,north,column);
                    if(!sample.spoil && sample.distance<=.035f) return i*.1f;
                    break;
                }
            }
            return null;
        }

        Matter Face(RaycastHit hit,out double3 probe,out bool block)
        {
            block=false;
            if(hit.collider.name=="Fractured basalt" && game.weather.Islands.Block(hit,out var rock))
            {
                probe=default;
                if(rock.Gone) return Matter.Air;
                if(rock.rooted && Seam(hit,out probe)==rock.ore) return rock.ore;
                // A fallen stone carries its own ore away from the seam.
                block=true;
                probe=new double3(rock.east*.01,rock.centre.y,rock.north*.01);
                return rock.ore;
            }
            return Seam(hit,out probe);
        }

        Matter Seam(RaycastHit hit,out double3 probe)
        {
            probe=default;
            var point=Planet(hit.point);
            if(surveyed!=World || math.distance(point,survey)>4)
            {
                survey=point;
                surveyed=World;
                Strata.Near(World,point.x,point.z,7,faces);
            }
            if(faces.Count==0) return Matter.Air;
            bool cap=hit.collider.name=="Fractured basalt";
            var block=cap?(Matter)Mathf.RoundToInt(hit.textureCoord.y):Matter.Air;
            if(cap && block<Matter.Quartz) return Matter.Air;
            var inward=(float3)(game.Rotation*-hit.normal);
            probe=point+inward*.055f;
            var field=GroundLedger.FaceField(World,probe.x,probe.z);
            var column=field.At(probe.x,probe.z);
            if(block>=Matter.Quartz) probe.y=math.min(probe.y,column.head-.055f);
            var sample=field.Evaluate(probe.x,(float)probe.y,probe.z,column);
            if(sample.spoil || sample.distance>.035f) return Matter.Air;
            foreach(var body in faces)
            {
                if(block>=Matter.Quartz && body.ore!=block) continue;
                if(body.form!=Form.Blanket && probe.y>column.head) continue;
                if(!body.Holds(new float3((float)(probe.x-body.x),(float)probe.y-body.y,(float)(probe.z-body.z)),column.height-(float)probe.y)) continue;
                return body.ore;
            }
            return Matter.Air;
        }

        // A scan can read the vein through soil beside a rib. Its centre can
        // be metres off the sight line even when its lip is inside one bite.
        // Only take a visible face of the mineral the lens would name here.
        bool TargetEdge(Transform eye,ref RaycastHit hit)
        {
            if(faces.Count==0 || hit.collider.name=="Fractured basalt") return false;
            var point=Planet(hit.point);
            var mineral=Strata.Identify(World,point.x,point.z,(float)point.y,faces,out _);
            if(mineral<Matter.Quartz) return false;
            for(int i=0;i<16;i++)
            {
                float angle=i*Mathf.PI/4;
                var side=eye.up*Mathf.Cos(angle)+eye.right*Mathf.Sin(angle);
                var ray=eye.forward*hit.distance+side*(i<8?ChipRadius*.5f:ChipRadius);
                if(!InSight(ray.normalized,eye.forward,false) ||
                    !Physics.Raycast(eye.position,ray,out var lip,Range,Physics.DefaultRaycastLayers,QueryTriggerInteraction.Ignore) ||
                    Vector3.Cross(lip.point-eye.position,eye.forward).sqrMagnitude>ChipRadius*ChipRadius ||
                    !GroundBed.Terrain(lip.collider) || Face(lip,out var probe,out var block)!=mineral ||
                    !Route(eye,lip,out var bend)) continue;
                hit=lip;
                centre=probe;
                surfaceBlock=block;
                Target(hit,mineral,bend);
                return true;
            }
            return false;
        }

        internal const float AcquireDegrees=15, ReleaseDegrees=24;
        internal static bool InSight(Vector3 offset,Vector3 forward,bool holding)
        {
            float length=offset.magnitude;
            return length>0 && length<=Range && Vector3.Dot(offset,forward)>=
                length*Mathf.Cos((holding?ReleaseDegrees:AcquireDegrees)*Mathf.Deg2Rad);
        }

        // Match the clearance of the banded pieces in OrePull. Ignore only
        // the wearer's controller, including when the mouth is close to it.
        bool ClearSpan(Vector3 a,Vector3 b,float radius=.09f)
        {
            int n=Physics.OverlapCapsuleNonAlloc(a,b,radius,obstacles,Physics.DefaultRaycastLayers,QueryTriggerInteraction.Ignore);
            if(n==0) return true;
            if(!pilot) pilot=game.GetComponent<CharacterController>();
            for(int i=0;i<n;i++) if(obstacles[i]!=pilot) return false;
            return true;
        }

        bool Route(Transform eye,RaycastHit hit,out Vector3? via,bool stay=false)
        {
            var nozzle=game.Tools.Nozzle;
            var mouth=nozzle?nozzle.position:eye.position+eye.forward*.6f-eye.up*.25f;
            if(ClearRoute(eye,mouth,hit,out via,stay)) return true;
            // A failed candidate must not interrupt the search for a reachable face.
            // Allow for the same piece clearance as ClearSpan at the claw.
            oreTooClose|=hit.distance<=Vector3.Distance(eye.position,mouth)+.09f;
            return false;
        }

        bool ClearRoute(Transform eye,Vector3 mouth,RaycastHit hit,out Vector3? via,bool stay)
        {
            via=null;
            var end=hit.point+hit.normal*.125f;
            if(!ClearSpan(end,hit.point+hit.normal*.04f,.035f)) return false;
            if(stay && bends.Count>0)
            {
                var cached=Scene(corner);
                if(Vector3.Distance(mouth,cached)+Vector3.Distance(cached,end)<=Vector3.Distance(mouth,end)+.85f &&
                    ClearSpan(mouth,cached) && ClearSpan(cached,end))
                {
                    via=cached;
                    return true;
                }
            }
            if(ClearSpan(mouth,end)) return true;
            // A ledge below the sight line, then either shoulder of a block.
            var middle=(mouth+end)*.5f;
            float direct=Vector3.Distance(mouth,end);
            for(int i=0;i<5;i++)
            {
                var bend=i switch
                {
                    0 => Vector3.Lerp(eye.position,end,.22f),
                    1 => middle+eye.up*.48f,
                    2 => middle+eye.right*.48f,
                    3 => middle-eye.right*.48f,
                    _ => middle-eye.up*.48f
                };
                if(Vector3.Distance(mouth,bend)+Vector3.Distance(bend,end)>direct+.85f ||
                    !ClearSpan(mouth,bend) || !ClearSpan(bend,end)) continue;
                via=bend;
                return true;
            }
            return false;
        }

        // First hit only. Never seek a vein on the far side of this surface.
        // Strict improvement leaves equal distances in stable ray order.
        internal struct Choice
        {
            internal Matter ore;
            internal float squared;
            internal bool Offer(Matter first,float distanceSquared)
            {
                if(first<Matter.Quartz || ore!=Matter.Air && distanceSquared>=squared) return false;
                ore=first;
                squared=distanceSquared;
                return true;
            }
        }

        bool FollowOre(Transform eye)
        {
            var old=Scene(anchor);
            var offset=old-eye.position;
            bool holding=mining.Active && !advance && InSight(offset,eye.forward,true);
            Choice choice=default;
            RaycastHit best=default;
            Vector3? bend=null;
            void Try(Vector3 ray,bool stay=false)
            {
                if(!InSight(ray.normalized,eye.forward,stay) ||
                    !Physics.Raycast(eye.position,ray,out var hit,Range,Physics.DefaultRaycastLayers,QueryTriggerInteraction.Ignore) ||
                    !GroundBed.Terrain(hit.collider)) return;
                float d=(hit.point-old).sqrMagnitude;
                if(stay && d>.14f*.14f || choice.ore!=Matter.Air && d>=choice.squared) return;
                var ore=Face(hit,out var probe,out var block);
                if(ore<Matter.Quartz || stay && ore!=mining.Ore || !Route(eye,hit,out var via,stay)) return;
                if(!choice.Offer(ore,d)) return;
                best=hit;
                centre=probe;
                surfaceBlock=block;
                bend=via;
            }

            if(holding) Try(offset,true);
            if(choice.ore==Matter.Air)
            {
                bends.Clear();
                mining.Active=false;
                mining.Progress=0;
                if(mining.Spent && Time.time<retry) return false;
                advance=false;
                Try(offset);
                Try(eye.forward);
                if(game.weather.Islands.NearBlock(eye.position,eye.forward,out var near))
                    Try(near.point-eye.position);
                // Sample the rim of the fresh cut first, then the whole cone.
                // Rotate the search on empty retries to pick up smaller slivers.
                for(int i=0;i<32;i++)
                {
                    float angle=i<8?i*Mathf.PI/4:(i-8+sweep*.25f)*2.399963f;
                    var side=eye.right*Mathf.Cos(angle)+eye.up*Mathf.Sin(angle);
                    Try(i<8?offset+side*(ChipRadius*1.2f):
                        eye.forward+side*(Mathf.Tan(AcquireDegrees*Mathf.Deg2Rad)*Mathf.Sqrt((i-7)/24f)));
                }
                if(choice.ore==Matter.Air)
                {
                    retry=Time.time+.12f;
                    sweep=(sweep+1)%16;
                    return false;
                }
                previous=anchor;
                anchor=Planet(best.point);
                sweep=0;
            }
            Target(best,choice.ore,bend);
            return true;
        }

        void Target(RaycastHit hit,Matter ore,Vector3? bend)
        {
            bends.Clear();
            if(bend.HasValue)
            {
                corner=Planet(bend.Value);
                bends.Add(bend.Value);
            }
            mining.Way=bends;
            mining.Aimed=true;
            mining.From=locked?Scene(previous):hit.point;
            mining.Point=hit.point;
            mining.Normal=hit.normal;
            mining.Ore=ore;
        }

        void Mine(float dt)
        {
            if(mining.Spent) { Close(dig); return; }
            if(!mining.Active)
            {
                if(!mining.Aimed) { Take(dt); return; }
                Close(dig);
                Close(fill);
                if(!locked) previous=anchor=Planet(mining.Point);
                locked=mining.Active=true;
            }
            Doing=Work.Take;
            aim=mining.Point;
            up=game.Rotation*mining.Normal;
            spotAt=anchor;
            mining.Progress=Mathf.Min(1,mining.Progress+dt/Beat);
            if(mining.Progress<1 || surfaceBlock && !game.Goods.Flight.RoomForBlock) return;
            dig.Start(GroundKind.Dig,GroundForm.Round,ChipRadius,surfaceBlock?GroundChange.BlockMark:0,centre,mining.Ore);
            Hand(dig);
            advance=true;
            mining.Progress=0;
        }

        void Piece(in GroundChange change,double3 contact,in GroundJudge.Yield got)
        {
            if(change.Filter<Matter.Quartz || got.ore<=0) return;
            mining.Serial++;
            mining.PiecePoint=Scene(contact);
            mining.PieceOre=got.best;
            mining.PieceRadius=Mathf.Pow(got.ore*.75f/Mathf.PI,1f/3);
        }
    }
}
