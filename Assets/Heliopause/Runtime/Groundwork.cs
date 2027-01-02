using System;
using System.Collections.Generic;
using System.Threading.Tasks;
using UnityEngine;
using static Heliopause.OceanWorld;

namespace Heliopause
{
    sealed partial class IslandStream
    {
        // Triangle numbers survive a fall. Keep the original seat for replay,
        // and the settled centre for aiming at the piece on the screen.
        internal struct OreBlock
        {
            // Use the normal ore face allowance for one lump. Small stones
            // come in whole, a larger block breaks into two.
            internal const float Lump=.14f;
            internal int first, east, north;
            internal Vector3 centre;
            internal float size, grade;
            internal Matter ore;
            internal bool rooted;
            internal bool Collected(int planet) => GroundLedger.For(planet)?.collected.Contains((east,north))==true;
            internal bool Gone => ore<Matter.Quartz || Collected(World);
        }

        // Small stones need no landing clearance, but a dig still moves them.
        static bool LooseOre(List<OreBlock> blocks, double x, double z, float radius)
        {
            foreach (var rock in blocks)
            {
                if (rock.rooted || rock.ore < Matter.Quartz) continue;
                double dx = x - rock.centre.x, dz = z - rock.centre.z, r = radius + rock.size;
                if (dx * dx + dz * dz <= r * r) return true;
            }
            return false;
        }

        internal bool Block(RaycastHit hit,out OreBlock block)
        {
            block=default;
            foreach(var tile in cells)
            {
                if(tile.rock!=hit.collider) continue;
                for(int i=tile.blocks.Count-1;i>=0;i--)
                {
                    var rock=tile.blocks[i];
                    if(rock.first>hit.triangleIndex) continue;
                    block=rock;
                    return true;
                }
                break;
            }
            return false;
        }

        // Guide the first walk to a surface the digger can see. As in NearBlock,
        // try the crown when the centre is below the bank.
        internal bool VisibleIron(Vector3 eye,Vector3 bed,float reach,out Vector3 point,GroundTool tool=null) =>
            VisibleOre(eye,bed,reach,Matter.Iron,tool,out point);

        internal bool VisibleOre(Vector3 eye,Vector3 bed,float reach,Matter wanted,GroundTool tool,out Vector3 point)
        {
            point=default;
            bool found=false;
            float nearest=reach;
            float around=wanted==Matter.Iron?reach:3;
            RaycastHit close=default;
            foreach(var tile in cells)
            {
                if(!tile.ready || tile.blocks.Count==0 || !tile.rock || !tile.rock.gameObject.activeInHierarchy ||
                    tile.rock.bounds.SqrDistance(eye)>nearest*nearest) continue;
                var frame=tile.rock.transform;
                foreach(var rock in tile.blocks)
                {
                    if(rock.ore!=wanted || rock.Gone) continue;
                    var centre=frame.TransformPoint(rock.centre);
                    if((centre-bed).sqrMagnitude>around*around || (centre-eye).sqrMagnitude>reach*reach) continue;
                    for(int i=0;i<2;i++)
                    {
                        var ray=centre-eye+frame.up*(i*.35f*Mathf.Min(.6f,rock.size));
                        if(!Physics.Raycast(eye,ray,out var hit,nearest,Physics.DefaultRaycastLayers,QueryTriggerInteraction.Ignore) ||
                            !GroundBed.Stone(hit.collider) || (Matter)Mathf.RoundToInt(GroundBed.OreTag(hit).y)!=wanted || !Block(hit,out var face) ||
                            face.ore!=wanted || face.Gone || (hit.point-bed).sqrMagnitude>around*around) continue;
                        if(tool!=null && hit.distance<=GroundTool.Range && !tool.CanReturn(hit)) continue;
                        // The claw retracts as the player turns into a wall.
                        // Prefer room for the extended claw and its load, but
                        // keep a close face if it is the only one in reach.
                        if(tool!=null && hit.distance<1.3f)
                        {
                            if(hit.distance>close.distance) close=hit;
                            continue;
                        }
                        nearest=hit.distance;
                        point=hit.point;
                        found=true;
                        break;
                    }
                }
            }
            if(close.collider && (!found || nearest>GroundTool.Range))
            {
                point=close.point;
                return true;
            }
            return found;
        }

        // Swift's hull and ramp can clear every stone at the surveyed outcrop.
        // Prefer a direct sight line. If Swift is in the way, mark an exposed
        // crown to walk around to, never the buried centre of a block.
        internal bool IronApproach(Vector3 eye,Vector3 bed,float reach,GroundTool tool,out Vector3 point)
        {
            if(VisibleIron(eye,bed,reach,out point,tool)) return true;
            float nearest=reach*reach;
            bool found=false;
            foreach(var tile in cells)
            {
                if(!tile.ready || tile.blocks.Count==0 || !tile.rock || !tile.rock.gameObject.activeInHierarchy ||
                    tile.rock.bounds.SqrDistance(eye)>nearest) continue;
                var frame=tile.rock.transform;
                foreach(var rock in tile.blocks)
                {
                    if(rock.ore!=Matter.Iron || rock.Gone) continue;
                    var centre=frame.TransformPoint(rock.centre);
                    float distance=(centre-eye).sqrMagnitude;
                    if(distance>=nearest || (centre-bed).sqrMagnitude>reach*reach) continue;
                    var up=frame.up;
                    if(!Physics.Raycast(centre+up*6,-up,out var hit,6,Physics.DefaultRaycastLayers,QueryTriggerInteraction.Ignore) ||
                        hit.collider!=tile.rock || !GroundStream.Iron(hit) || !Block(hit,out var face) ||
                        face.first!=rock.first) continue;
                    nearest=distance;
                    point=hit.point;
                    found=true;
                }
            }
            return found;
        }

        internal bool NearBlock(Vector3 eye,Vector3 forward,out RaycastHit best,
            Matter wanted=Matter.Air,float radius=.24f,Vector3 contact=default)
        {
            best=default;
            float closest=radius*radius;
            foreach(var tile in cells)
            {
                if(!tile.ready || tile.blocks.Count==0 || !tile.rock || !tile.rock.gameObject.activeInHierarchy ||
                    tile.rock.bounds.SqrDistance(eye)>GroundTool.Range*GroundTool.Range) continue;
                var frame=tile.rock.transform;
                var origin=frame.InverseTransformPoint(eye);
                var direction=frame.InverseTransformDirection(forward);
                foreach(var rock in tile.blocks)
                {
                    if(rock.ore<Matter.Quartz || wanted!=Matter.Air && rock.ore!=wanted) continue;
                    var offset=rock.centre-origin;
                    float along=Vector3.Dot(offset,direction);
                    if(along<=0 || along>GroundTool.Range) continue;
                    float miss=(offset-direction*along).sqrMagnitude;
                    if(miss>=closest || !GroundTool.InSight(offset,direction,false) || rock.Gone) continue;
                    // A sunk centre can be below the bank. Try its crown too.
                    for(int i=0;i<2;i++)
                    {
                        var ray=frame.TransformDirection(offset+Vector3.up*(i*.35f*Mathf.Min(.6f,rock.size)));
                        if(wanted!=Matter.Air && !GroundTool.InSight(ray,forward,false)) continue;
                        if(!Physics.Raycast(eye,ray,out var hit,GroundTool.Range,Physics.DefaultRaycastLayers,QueryTriggerInteraction.Ignore) ||
                            hit.collider!=tile.rock || !Block(hit,out var face) || face.first!=rock.first) continue;
                        if(wanted!=Matter.Air && (hit.point-contact).sqrMagnitude>radius*radius) continue;
                        closest=miss;
                        best=hit;
                        break;
                    }
                }
            }
            return best.collider!=null;
        }

        internal void Picked(double east,double north)
        {
            int x=(int)Math.Floor(east/Side), z=(int)Math.Floor(north/Side);
            void Refresh(Cell cell)
            {
                if(cell!=null && cell.Holds(x,z)) cell.shiftRock=true;
            }
            Refresh(cells[Slot(z)*Width+Slot(x)]);
            Refresh(parked[FootSlot(x,z)]);
        }

        // Generate the tile for a distant guest or a server with no resident grid.
        internal static GroundJudge.Yield Collect(int world,GroundChange wish)
        {
            int x=(int)Math.Floor(wish.X/Side), z=(int)Math.Floor(wish.Z/Side);
            var tile=GroundJudge.Islands?.Find(x,z);
            if(tile==null)
            {
                placement??=new Groundwork(null);
                placement.Generate(world,x,z);
            }
            foreach(var rock in tile?.blocks??placement.blocks)
            {
                if(rock.east!=wish.East || rock.north!=wish.North || rock.ore!=wish.Filter || rock.Collected(world) ||
                    Mathf.Abs(rock.centre.y-wish.Y)>.1f) continue;
                return new GroundJudge.Yield { best=rock.ore, grade=rock.grade, ore=OreBlock.Lump*(rock.size>.41f?2:1) };
            }
            return default;
        }

        // The tile as it would be generated now, or null while a change waits to be built.
        Cell Settled(int x, int z)
        {
            var cell = cells[Slot(z) * Width + Slot(x)];
            if (!cell.Matches(x, z)) cell = parked[FootSlot(x, z)];
            return cell != null && cell.Matches(x, z) && cell.work == null && !cell.changed && !cell.shiftRock && !cell.undercut ? cell : null;
        }

        // Reuse the buffers, never the result. A dig or a new reservation can
        // change the answer between two placements on the same tile.
        static Groundwork placement;
        internal static bool GeneratedOverlap(int world, double east, double north, float radius)
        {
            double margin = radius + Overhang;
            int right = checked((int)Math.Floor((east + margin) / Side));
            int top = checked((int)Math.Floor((north + margin) / Side));
            for (int z = checked((int)Math.Ceiling((north - margin) / Side) - 1); z <= top; z++)
            for (int x = checked((int)Math.Ceiling((east - margin) / Side) - 1); x <= right; x++)
            {
                // Cutting a whole tile took 45 ms on the first step out of Swift. One that
                // stands was cut by the same steps from the same ground.
                var rocks = world == World && GroundJudge.Islands?.Settled(x, z) is { } tile ? tile.footprint :
                    (placement ??= new Groundwork(null)).Generate(world, x, z);
                if (Touches(rocks, east - x * (double)Side, north - z * (double)Side, radius)) return true;
            }
            return false;
        }

        // Continuing a flight rebuilds both the contact mesh and the settlement
        // of each rock over saved cuts. Keep both on the flight's land.
        static bool LegacyRocks(int world) => world == 0 && ReliefMap.Revision < 4;

        // Zero means take the lowest of the five supports instead of the centre.
        static float ColumnDrop(int world, bool ore, bool rooted)
        {
            if (rooted) return 0;
            if (LegacyRocks(world)) return ore ? .05f : 0;
            return .005f;
        }

        // Unity world point at the settled seat, footprint radius (m), impact speed (m/s).
        internal static event Action<Vector3, float, float> BasaltLanded;

        // Only the picture trails the new solid floor. Remember the remaining
        // travel when another bite reaches the same stone during its fall.
        sealed class RockFall
        {
            public readonly float depth, lift, since, speed, radius, floor;
            public bool airborne, finished;

            public RockFall(float depth, RockFall prior, bool fresh, float radius, float floor)
            {
                this.depth = depth;
                this.radius = radius;
                this.floor = floor;
                since = Time.time;
                float t = prior == null ? 0 : since - prior.since;
                float left = prior?.Remaining(t) ?? 0;
                speed = left > 0 ? prior.speed + 9.8f * t : 0;
                lift = fresh ? 0 : Mathf.Max(0, depth - (prior?.depth ?? 0) + Mathf.Max(0, left));
                finished = lift <= 0 || radius <= 0;
            }

            // ContactSurface.RockLift uses the same clock and acceleration.
            public float Remaining(float t) => lift - t * (speed + 4.9f * t);
        }

        // LateUpdate sees only the current mesh. A replacement drops the old
        // destination, and a mesh first shown at rest never makes an impact.
        void Landings(Cell cell)
        {
            cell.falling = false;
            foreach (var pair in cell.falls)
            {
                var motion = pair.Value;
                if (motion.finished) continue;
                if (motion.Remaining(Time.time - motion.since) > 0)
                {
                    motion.airborne = true;
                    cell.falling = true;
                    continue;
                }
                motion.finished = true;
                if (!motion.airborne) continue;
                var key = pair.Key;
                float speed = Mathf.Sqrt(motion.speed * motion.speed + 19.6f * motion.lift);
                BasaltLanded?.Invoke(cell.rock.transform.TransformPoint(key.x, motion.floor, key.y),
                    motion.radius, speed);
            }
        }

        // One tile on its way from the seed to the scene. All that takes time runs
        // on another thread, in buffers of its own and on copies of whatever the
        // flight can change meanwhile. The main thread hands the finished arrays to
        // Unity, one short step in an update, and nothing of a tile shows before
        // all of it stands. A tile that is needed at once waits for the same steps.
        sealed partial class Groundwork
        {
            enum Step { Idle, Cutting, Rock, Faces, Baking }
            internal static readonly Unity.Profiling.ProfilerMarker Cost = new("Heliopause.Groundwork");

            readonly IslandStream stream;
            readonly Vector3[] points = new Vector3[Stride * Stride], normals = new Vector3[Stride * Stride];
            readonly Color32[] colors = new Color32[Stride * Stride];
            // A tile with holes also has clods.
            readonly ImpactPatch patch = new(), spoil = new();
            readonly Reefs reefs;
            internal readonly ShoreBuilder.Geometry fractures, veneer;
            // Where each piece of rock begins, and how far it reaches from its root.
            readonly List<(int rock, int face, int foot, float x, float z, float reach)> seats = new();
            // Which of them are the blocks of a vein. The miner has taken those that lost their ground.
            (int from, int to) vein;
            internal List<OreBlock> blocks=new();
            internal void OreSeat(Vector3 centre,float reach,Matter ore,float grade,float size=0)
            {
                Seat(centre.x,centre.z,reach);
                int Coord(int tile,float local) => tile*Side*100+Mathf.Clamp((int)Math.Round(local*100.0),0,Side*100-1);
                blocks.Add(new OreBlock { first=fractures.Corners/3, east=Coord(x0,centre.x), north=Coord(z0,centre.z),
                    centre=centre, rooted=reach>0, size=size>0?size:reach, ore=ore, grade=grade });
            }
            const float Mined = .6f;
            readonly List<GroundStroke> strokes = new();
            readonly ImpactPatch.Memory past = new();
            readonly Action cut, bake, reshape, press;
            internal List<Vector3> footprint = new();
            LandingSite.Claims claims;
            readonly HearthRange[] hearths = new HearthRange[4];
            Vector3 clearing; // Middle and radius of a level place without rock
            float[] heights, cuts;
            Cell cell;
            Task task;
            Step step;
            internal int Planet => cell.world;
            internal int x0, z0;
            // Only the ground of a tile that stands, and whether any of it moved.
            bool ground, moved, invalidRock;
            bool fresh, land, sunk, desert, ore, rocky, strewn;
            // Squares that the volume of a dug place draws, and whether anybody has dug
            // under this tile. The volume itself is asked on the main thread only.
            bool[] pierced;
            int holes;
            bool undermined;
            Dictionary<Vector2, RockFall> falls;
            readonly bool[] squares = new bool[Quads * Quads];
            readonly float[] tide = new float[Stride * Stride];
            float lowest, highest;
            EntityId bed, stones;
            MeshColliderCookingOptions cooking;

            internal Groundwork(IslandStream stream)
            {
                this.stream = stream;
                fractures = new ShoreBuilder.Geometry(Ground, streamed: true);
                veneer = new ShoreBuilder.Geometry(streamed: true);
                reefs = new Reefs(this);
                cut = Cut;
                bake = Bake;
                reshape = Reshape;
                press = () => Cook(bed, cooking);
            }

            internal List<Vector3> Generate(int world, int x, int z)
            {
                cell ??= new Cell { reserve = true };
                (cell.world, cell.x, cell.z) = (world, x, z);
                Open(cell);
                fresh = true;
                SurveyHeights();
                Cut();
                if (undermined) Drop();
                return Footprints();
            }

            internal bool Busy => step != Step.Idle;
            internal bool Grounding => Busy && ground;

            // Raise a whole tile, or only the rocks of one that stands.
            internal void Begin(Cell tile, bool whole)
            {
                Open(tile);
                fresh = whole;
                tile.work = this;
                tile.shiftRock = false;
                if (whole)
                {
                    tile.changed = tile.calm = tile.trail = tile.scatter = tile.undercut = false;
                    SurveyHeights();
                    tile.before = null;
                    tile.since = float.NegativeInfinity;
                    past.Clear();
                }
                step = Step.Cutting;
                task = Task.Run(cut);
            }

            // The ground under a hull that still slides. It lies in its rut at the same
            // height until the new collider is cooked, and touches the old one until
            // then. The rocks follow by themselves.
            internal void Trail(Cell tile)
            {
                Open(tile);
                fresh = false;
                ground = true;
                tile.work = this;
                tile.changed = false;
                step = Step.Cutting;
                task = Task.Run(reshape);
            }

            void Open(Cell tile)
            {
                cell = tile;
                ground = false;
                invalidRock = false;
                if (stream != null) past.Open(tile);
                (x0, z0) = (tile.x, tile.z);
                (heights, cuts, land, sunk, desert) = (tile.heights, tile.cuts, tile.land, tile.sunk, tile.desert);
                double east = x0 * (double)Side, north = z0 * (double)Side;
                claims = LandingSite.Near(Planet, east + Side * .5, north + Side * .5, Side * .75f);
                HearthRange.Protect(Planet, east, north, hearths);
                ImpactField.Gather(Planet, east, north, strokes);
                Survey(tile, east, north);
            }

            // What the volume has taken over, and where it reaches below the tile.
            void Survey(Cell tile, double east, double north)
            {
                holes = 0;
                pierced = null;
                undermined = false;
                if (stream != null && (stream.dug.Any || tile.holes > 0))
                {
                    for (int j = 0; j < Quads; j++)
                    for (int i = 0; i < Quads; i++)
                        if (squares[j * Quads + i] = stream.dug.Published(x0 * Quads + i, z0 * Quads + j)) holes++;
                    if (holes > 0) pierced = squares;
                }
                // A stone may stand over the edge by half a metre.
                undermined = GroundLedger.For(tile.world)?.pickedTiles.Contains((x0,z0)) == true || GroundLedger.Opened(tile.world, east + Side * .5, north + Side * .5, Side * .5f + Spacing);
            }

            // Squares that the volume draws are left out of the terrain mesh. Such
            // a tile needs its own index list even where no crash has marked it.
            void Pierce()
            {
                if (holes > 0) cuts ??= new float[(Side + 1) * (Side + 1)];
            }

            // One step, unless another thread is still at work.
            internal bool Advance()
            {
                if (!Busy || step != Step.Faces && !task.IsCompleted) return false;
                Take();
                return true;
            }

            internal void Finish()
            {
                while (Busy) Take();
            }

            void Take()
            {
                using var _ = Cost.Auto();
                if (step == Step.Faces)
                {
                    // Nobody has to wait for the cook with this.
                    step = Step.Baking;
                    if (cell.Holds(x0, z0)) Weather();
                    return;
                }
                var last = step;
                step = Step.Idle; // Whatever fails is tried again from the start.
                try
                {
                    task.GetAwaiter().GetResult();
                    // Unless the ring has moved on, or a ship has claimed this ground.
                    if (cell.Holds(x0, z0)) step = Next(last);
                }
                finally
                {
                    if (step == Step.Idle)
                    {
                        // Failed. The next update does it at once, or says why not.
                        if (ground && !task.IsCompletedSuccessfully) (cell.changed, cell.trail) = (true, false);
                        cell.work = null;
                        if (!cell.ready) cell.Retire();
                    }
                }
            }

            Step Next(Step last)
            {
                if (ground)
                {
                    if (last == Step.Cutting && moved)
                    {
                        Lay();
                        task = Task.Run(press);
                        return Step.Baking;
                    }
                    Renew();
                    return Step.Idle;
                }
                if (last == Step.Cutting && undermined) Drop();
                // A failed replacement must leave the old collider and its
                // triangle-to-ore mapping together. A fresh tile has neither.
                if (invalidRock && !fresh) return Step.Idle;
                if (last == Step.Cutting && fresh && land)
                {
                    Lay();
                    return Step.Rock;
                }
                if (last is Step.Cutting or Step.Rock && land)
                {
                    Stand();
                    // Cooking for contact takes longer than all the rest.
                    task = Task.Run(bake);
                    return veneer.Count > 0 ? Step.Faces : Step.Baking;
                }
                Publish();
                return Step.Idle;
            }

            void Cut()
            {
                if (fresh) Level();
                falls?.Clear();
                footprint.Clear();
                fractures.Clear();
                veneer.Clear();
                reefs.copper.Clear();
                display.Clear();
                copper = skinCopper = null;
                replacesRock = false;
                seats.Clear();
                blocks.Clear();
                clearing = default;
                if (!land) return;
                if (fresh)
                {
                    patch.Sample(x0, z0, strokes, ref cuts);
                    if (stream != null)
                    {
                        Pierce();
                        Slope(true);
                    }
                    desert = Planet == Ochre && Province(Planet, (x0 + .5) * Side, (z0 + .5) * Side) == Landform.Dunes;
                }
                ore = reefs.Find(desert);
                if (fresh && stream != null) Turn();
                if (ore && reefs.Hill()) clearing = Clearing();
                var pocket = ShoreRocks();
                Outcrops(pocket);
                vein.from = seats.Count;
                if (ore) reefs.Raise();
                vein.to = seats.Count;
                if (desert) return;
                Settle();
                // A stone over a tunnel has yet to fall.
                if (undermined || stream == null) return;
                PackRocks();
            }

            // A stone keeps its shape and drops with the ground beneath it.
            // One that a tunnel or a shaft has left hanging goes to the floor.
            void Drop()
            {
                if (!land) return;
                double east = x0 * (double)Side, north = z0 * (double)Side;
                if (desert)
                {
                    cell.rubble.Sink(footprint, (x, z) => GroundLedger.Disturbed(Planet, east + x, north + z));
                    return;
                }
                for (int k = 0; k < seats.Count; k++)
                {
                    var (_, _, _, x, z, reach) = seats[k];
                    // Settle has already carried it along with a crater.
                    float seat = Surface(x, z), fall = 0, wide = Mathf.Max(.5f, .7f * reach);
                    bool orePiece = k >= vein.from && k < vein.to;
                    float threshold = ColumnDrop(Planet, orePiece, orePiece && blocks[k-vein.from].rooted);
                    if (threshold > 0)
                    {
                        if (orePiece && blocks[k-vein.from].Collected(Planet)) Move(k, 0, true);
                        else
                        {
                            fall = GroundLedger.Top(Planet, east+x, north+z, seat) - seat;
                            if (fall < -threshold) Land(k, seat + fall, fall, orePiece, false);
                        }
                        continue;
                    }
                    for (int i = 0; i < 5; i++)
                    {
                        double e = east + x + (i == 1 ? wide : i == 2 ? -wide : 0), n = north + z + (i == 3 ? wide : i == 4 ? -wide : 0);
                        if (GroundLedger.Disturbed(Planet, e, n)) fall = Mathf.Min(fall, GroundLedger.Top(Planet, e, n, seat) - seat);
                    }
                    // The visible cap can stand above an unbroken layer of
                    // soil. The first piece at its root breaks it free even
                    // when the surrounding ground has not subsided.
                    if (orePiece && (blocks[k-vein.from].Collected(Planet) ||
                        reach > 0 && GroundLedger.BrokenRoot(Planet, east+x, north+z, seat, reach)))
                    {
                        Move(k, 0, true);
                        continue;
                    }
                    if (fall > -.05f) continue;
                    Land(k, seat + fall, fall, orePiece, orePiece && fall < -Mined);
                }
                if (stream == null) return;
                PackRocks();
            }

            // Both the five-support and centre-column rules move the solid
            // mesh immediately. Only plain basalt trails it on screen.
            void Land(int k, float floor, float fall, bool orePiece, bool gone)
            {
                Move(k, fall, gone);
                if (orePiece || stream == null) return;
                var seat = seats[k];
                var key = new Vector2(seat.x, seat.z);
                RockFall prior = default;
                if (!fresh) cell.falls?.TryGetValue(key, out prior);
                // Keep the same one-shot state across an unchanged rebuild,
                // even if the old mesh lands while the new one is cooking.
                float radius = footprint[seat.foot].y;
                var motion = prior != null && prior.depth == -fall && prior.floor == floor && prior.radius == radius
                    ? prior : new RockFall(-fall, prior, fresh, radius, floor);
                falls ??= new();
                falls[key] = motion;
                if (!motion.finished)
                    fractures.Falling(seat.rock, k+1 < seats.Count ? seats[k+1].rock : fractures.Count,
                        motion.since, motion.lift, motion.speed);
            }

            // A recessed iron joint must show daylight where the contact
            // mesh would fill it. On these tiles the close mesh stands alone.
            // Keep bare rock and loose pieces that have no skin of their own.
            bool replacesRock;
            readonly ShoreBuilder.Geometry display = new(streamed: true);
            CopperFaces copper, skinCopper;

            static bool Chipped(OreBlock block) => !block.rooted && Reefs.Chips(block.ore);

            // Copy the static part first. Leave chipped stones for the variable
            // index range at the end, including on tiles with recessed iron.
            void StaticFaces(ShoreBuilder.Geometry target, bool skin)
            {
                int skinEnd = veneer.Count, start = 0, first = 0;
                for (int i = 0; i < blocks.Count; i++)
                {
                    var seat = seats[vein.from + i];
                    bool last = i + 1 == blocks.Count;
                    int face = last ? skinEnd : seats[vein.from + i + 1].face;
                    if ((!skin || seat.face == face) && !Chipped(blocks[i])) continue;
                    target.CopyFaces(fractures, start, seat.rock, first, blocks[i].first * 3);
                    start = last ? fractures.Count : seats[vein.from + i + 1].rock;
                    first = last ? fractures.Corners : blocks[i + 1].first * 3;
                }
                target.CopyFaces(fractures, start, fractures.Count, first, fractures.Corners);
            }

            CopperFaces AppendCopper(ShoreBuilder.Geometry target)
            {
                var batch = new CopperFaces(target.Corners);
                foreach (var (i, seed, turn) in reefs.copper)
                {
                    var piece = blocks[i];
                    if (!Chipped(piece)) continue;
                    int near = target.Corners;
                    if (piece.ore == Matter.Iron)
                    {
                        Reefs.IronSlab(target, seed, piece, turn, true);
                        int split = target.Corners;
                        Reefs.IronSlab(target, seed, piece, turn, false);
                        batch.Add(piece, near, split, target.Corners);
                        continue;
                    }
                    uint replay = seed;
                    Reefs.Loose(target, ref replay, piece, turn, 1);
                    int far = target.Corners;
                    replay = seed;
                    Reefs.Loose(target, ref replay, piece, turn, 1, legacy: LegacyRocks(Planet), plain: true);
                    batch.Add(piece, near, far, target.Corners);
                }
                batch.Store(target);
                return batch;
            }

            void PackRocks()
            {
                bool loose = false;
                foreach (var block in blocks)
                {
                    if (block.rooted && block.ore is Matter.Iron or Matter.Copper) replacesRock = true;
                    if (Chipped(block)) loose = true;
                }
                if (replacesRock) StaticFaces(veneer, true);
                if (loose)
                {
                    StaticFaces(display, false);
                    copper = AppendCopper(display);
                    if (replacesRock) skinCopper = AppendCopper(veneer);
                }
                invalidRock = !fractures.Pack() || !veneer.Pack() || !display.Pack();
                replacesRock &= !invalidRock && veneer.Count > 0;
                if (!invalidRock) return;
                copper = skinCopper = null;
                fractures.Clear();
                veneer.Clear();
                blocks.Clear();
                falls?.Clear();
                footprint.Clear();
            }

            void SurveyHeights()
            {
                if (Highland(cell.world))
                    OceanWorld.Survey(Planet, heights, Padded, x0 * (double)Side - Spacing, z0 * (double)Side - Spacing, tide);
            }

            void Level()
            {
                (lowest, highest) = (float.MaxValue, float.MinValue);
                for (int j = 0; j < Padded; j++)
                for (int i = 0; i < Padded; i++)
                {
                    float y = Highland(cell.world) ? heights[j * Padded + i] : IntactHeight(Planet, x0 * (double)Side + (i - 1) * Spacing, z0 * (double)Side + (j - 1) * Spacing, 0);
                    heights[j * Padded + i] = y;
                    highest = Mathf.Max(highest, y);
                    lowest = Mathf.Min(lowest, y);
                }
                // Shallow water shows its bed, and so does any that somebody wades into.
                sunk = highest < -ClearWater;
                land = !sunk || cell.waded;
                cuts = null;
                if (cell.reserve || RiverTree(Planet)) return;
                for (int j = 0; j < Stride; j++)
                for (int i = 0; i < Stride; i++)
                    tide[j * Stride + i] = Waterline(x0 * (double)Side + i * Spacing, z0 * (double)Side + j * Spacing);
            }

            // The extra border provides matching normals across independently loaded edges.
            void Slope(bool living)
            {
                if (living && !cell.reserve) cell.cover ??= new Vector4[Stride * Stride];
                for (int j = 0; j < Stride; j++)
                for (int i = 0; i < Stride; i++)
                {
                    int k = j * Stride + i, n = (j + 1) * Padded + i + 1;
                    float y = heights[n];
                    var normal = new Vector3(heights[n - 1] - heights[n + 1], 2 * Spacing,
                        heights[n - Padded] - heights[n + Padded]).normalized;
                    points[k] = new Vector3(i * Spacing, y, j * Spacing);
                    normals[k] = normal;
                    // Evaluate both sides of a tile edge at the same planetary coordinates.
                    if (living && !cell.reserve)
                        cell.cover[k] = Habitat.Sample(x0 * (double)Side + i * Spacing,
                            z0 * (double)Side + j * Spacing, y, normal).Cover;
                    colors[k] = new Color(.57f + normal.y * .35f, .20f + .38f * Mathf.Clamp01(.6f - y), 1);
                }
            }

            // The finer lattice of a hole, and what was thrown out of it.
            void Turn()
            {
                strewn = false;
                cell.hollow = false;
                if (cuts == null) return;
                patch.Fill(cell, past, x0, z0, cuts, strokes, pierced, points, normals, colors);
                if (!cell.scatter) Strew();
            }

            void Strew() => strewn = cuts != null && !cell.reserve && spoil.Strew(cell, past, x0, z0, cuts, strokes, Surface, reefs.Piece);

            // The clods of ground that sank under a hull, in a frame of their own.
            internal void Scatter(Cell tile)
            {
                Open(tile);
                fresh = false;
                tile.scatter = false;
                reefs.Find(tile.desert);
                Strew();
                Pile();
                if (tile.strewn) tile.strewn.enabled = strewn;
            }

            // A hull can come to rest here at any time, so its ground changes in the
            // update of the blow. The rocks of a tile with ore follow a little later.
            internal void Regrade(Cell tile)
            {
                tile.work?.Finish();
                Open(tile);
                fresh = false;
                Reshape();
                tile.changed = false;
                if (moved)
                {
                    Lay();
                    Cook(bed, cooking);
                }
                Renew();
                if (!tile.shiftRock || tile.ore) return;
                Begin(tile, false);
                Finish();
            }

            // The new shape of a tile that stands, on any thread.
            void Reshape()
            {
                moved = patch.Sample(x0, z0, strokes, ref cuts, past) | holes != cell.holes;
                Pierce();
                // A long skid can pass beside a tile within the event radius.
                // Leave its mesh and collider live when no sample moved. A cabin that
                // was cut out of it has to be filled in once the wreck has moved.
                moved |= cell.hollow || Wreck.Near(x0 * (double)Side, z0 * (double)Side, Side);
                if (!moved) return;
                // The clods of ground that sinks under a hull follow later.
                cell.scatter = cell.calm;
                reefs.Find(desert);
                Slope(false);
                Turn();
            }

            // What is felt, seen and asked for changes together.
            void Renew()
            {
                (cell.cuts, cell.holes) = (cuts, holes);
                past.Publish(cell);
                if (!moved) return;
                Chart();
                if (ground) Pile();
                Tread();
            }

            // The bed of the sea for the water and the far ground.
            void Chart()
            {
                if (cell.reserve) return;
                int slot = AtlasSlot(x0, z0);
                bool tree = RiverTree(Planet);
                cell.river = false;
                for (int j = 0; j < Stride; j++)
                for (int i = 0; i < Stride; i++)
                {
                    ref var spot = ref stream.atlas[slot + j * AtlasSize + i];
                    float standing = fresh ? tide[j * Stride + i] : spot.y;
                    cell.river |= standing > 0;
                    float floorY = heights[(j + 1) * Padded + i + 1];
                    if (cuts != null)
                    {
                        // This atlas is the bed of the sea. A dry hole is no part of it.
                        float level = (tree ? standing : 0) - OpenOcean.Draft;
                        float dry = Mathf.Min(floorY, level + .05f);
                        floorY = Mathf.Max(floorY + ImpactPatch.Delta(cuts, i * Spacing, j * Spacing), dry > level ? dry : -100);
                    }
                    spot = new Vector2(floorY, standing);
                }
                // Regrading changes only the bed. Fresh charts replace the water levels too.
                if (fresh) stream.newWater |= WaterBit(x0, z0);
                stream.atlasDirty = stream.recut = true;
            }

            void Lay()
            {
                if (!cell.mesh)
                {
                    var island = new GameObject("Ocean island") { layer = Sightlines.Landscape };
                    island.SetActive(false);
                    island.transform.SetParent(stream.root, false);
                    cell.mesh = new Mesh { name = "Island surface" };
                    island.AddComponent<MeshFilter>().sharedMesh = cell.mesh;
                    cell.renderer = island.AddComponent<MeshRenderer>();
                    cell.renderer.sharedMaterial = stream.basalt;
                    cell.collider = island.AddComponent<MeshCollider>();
                }
                // Unity can coalesce null and same-mesh assignments when a
                // pooled collider returns. Swap distinct meshes without clearing
                // the active physics shape until its replacement is ready.
                if (Swaps(cell.collider, cell.mesh))
                {
                    cell.spare ??= new Mesh { name = "Island surface" };
                    (cell.mesh, cell.spare) = (cell.spare, cell.mesh);
                }
                // Without its old layout. A tile that was dug up keeps channels which intact
                // ground never fills, and their leftovers would throw its corners about.
                cell.mesh.Clear(false);
                if (cuts != null) patch.Upload(cell.mesh, !cell.reserve);
                else
                {
                    cell.mesh.vertices = points;
                    cell.mesh.normals = normals;
                    cell.mesh.colors32 = colors;
                    if (!cell.reserve)
                    {
                        cell.mesh.SetUVs(1, cell.cover);
                        // A shader that asks for a channel that is missing gets the cover instead.
                        cell.mesh.SetUVs(2, whole);
                    }
                    cell.mesh.triangles = stream.indices;
                }
                cell.mesh.UploadMeshData(false);
                bed = cell.mesh.GetEntityId();
                cooking = cell.collider.cookingOptions;
                // Behind a sliding hull they come with the collider, a frame later.
                if (!ground) Pile();
            }

            // While the ring sleeps it is the other way round. Of two meshes handed to
            // a sleeping collider the first one stays solid, a hill from earlier in the
            // approach that nobody sees. Refill the mesh it already holds.
            bool Swaps(MeshCollider collider, Mesh mesh) => collider.sharedMesh == mesh && stream.root.gameObject.activeInHierarchy;

            void Pile()
            {
                if (!strewn) return;
                if (!cell.strewn)
                {
                    var pile = new GameObject("Clods") { layer = Sightlines.Landscape };
                    pile.transform.SetParent(cell.collider.transform, false);
                    cell.clods = new Mesh { name = "Clods" };
                    pile.AddComponent<MeshFilter>().sharedMesh = cell.clods;
                    cell.strewn = pile.AddComponent<MeshRenderer>();
                    cell.strewn.sharedMaterial = stream.basalt;
                }
                spoil.Upload(cell.clods, true, true);
                if (undermined) spoil.Sink(cell);
            }

            // Put the finished turf under everybody's feet.
            void Tread()
            {
                // Physics takes a collider where it stands when it is switched on. A
                // reused tile would leave a ghost of itself at its last place.
                cell.collider.transform.localPosition =
                    new Vector3((x0 - stream.ringX) * Side - stream.corner.x, 0, (z0 - stream.ringZ) * Side - stream.corner.y);
                cell.gravelCentre = null;
                cell.stonesReady = false;
                Set(cell.mesh, cell.collider);
                cell.renderer.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.On;
                if (cell.strewn && !cell.scatter) cell.strewn.enabled = strewn;
            }

            static void Set(Mesh mesh, MeshCollider collider)
            {
                collider.GetComponent<MeshFilter>().sharedMesh = mesh;
                collider.sharedMesh = mesh;
                collider.gameObject.SetActive(true);
            }

            static void Cook(EntityId mesh, MeshColliderCookingOptions options) => Physics.BakeMesh(mesh, false, options);

            void Bake()
            {
                if (fresh) Cook(bed, cooking);
                if (rocky) Cook(stones, cooking);
            }

            void Stand()
            {
                rocky = desert ? cell.rubble.Colliding > 0 : fractures.Count > 0;
                if (desert) cell.rubble.Upload();
                if (!rocky) return;
                if (!cell.rock)
                {
                    var rocks = new GameObject("Fractured basalt") { layer = Sightlines.Landscape };
                    rocks.SetActive(false);
                    rocks.transform.SetParent(cell.collider.transform, false);
                    cell.outcrops = new Mesh { name = "Exposed beds" };
                    rocks.AddComponent<MeshFilter>().sharedMesh = cell.outcrops;
                    rocks.AddComponent<MeshRenderer>().sharedMaterial = stream.basalt;
                    cell.rock = rocks.AddComponent<MeshCollider>();
                }
                if (Swaps(cell.rock, cell.outcrops))
                {
                    cell.spareRock ??= new Mesh { name = "Exposed beds" };
                    (cell.outcrops, cell.spareRock) = (cell.spareRock, cell.outcrops);
                }
                if (desert) cell.rubble.Fill(cell.outcrops);
                else fractures.Upload(cell.outcrops);
                cell.outcrops.UploadMeshData(false);
                stones = cell.outcrops.GetEntityId();
            }

            internal void Sink(Cell tile) => spoil.Sink(tile);

            // The solid rocks of a desert tile once some of them have gone under.
            internal void Clear(Cell tile)
            {
                cell = tile;
                desert = true;
                Stand();
                Cook(stones, cell.rock.cookingOptions);
                Set(cell.outcrops, cell.rock);
            }

            // Weathered faces for the close view.
            void Weather()
            {
                if (!cell.face)
                {
                    var face = new GameObject("Weathered faces") { layer = Sightlines.Landscape };
                    face.SetActive(false);
                    face.transform.SetParent(cell.rock.transform, false);
                    cell.veneer = new Mesh { name = "Weathered faces" };
                    cell.face = face.AddComponent<MeshFilter>();
                    var renderer = face.AddComponent<MeshRenderer>();
                    renderer.sharedMaterial = stream.basalt;
                }
                if (cell.face.sharedMesh == cell.veneer)
                {
                    cell.spareVeneer ??= new Mesh { name = "Weathered faces" };
                    (cell.veneer, cell.spareVeneer) = (cell.spareVeneer, cell.veneer);
                }
                veneer.Upload(cell.veneer);
                cell.veneer.UploadMeshData(false);
            }

            // Publish only after the renderer, collider and outcrops are ready.
            void Publish()
            {
                if (fresh)
                {
                    (cell.land, cell.sunk, cell.desert, cell.ore, cell.cuts, cell.holes) = (land, sunk, desert, ore, cuts, holes);
                    (cell.lowest, cell.highest) = (lowest, highest);
                    Chart();
                    if (land) Tread();
                    else cell.changed = cell.shiftRock = false;
                }
                cell.clearing = clearing;
                cell.stonesReady = false;
                (cell.falls, falls) = (falls, cell.falls);
                cell.falling = cell.falls?.Count > 0;
                (cell.blocks, blocks) = (blocks, cell.blocks);
                (cell.footprint, footprint) = (Footprints(), cell.footprint);
                cell.copper = copper;
                cell.skinCopper = skinCopper;
                if (cell.rock)
                {
                    // The GPU draws the desert's rocks. Their mesh is only there to stand on.
                    cell.replacesRock = replacesRock;
                    cell.rock.GetComponent<MeshRenderer>().enabled = !desert && !replacesRock;
                    if (rocky) Set(cell.outcrops, cell.rock);
                    else cell.rock.gameObject.SetActive(false);
                    if (copper != null)
                    {
                        cell.display ??= new Mesh { name = "Copper beds" };
                        display.Upload(cell.display);
                        cell.rock.GetComponent<MeshFilter>().sharedMesh = cell.display;
                    }
                }
                if (cell.face)
                {
                    cell.worn = veneer.Count > 0;
                    if (cell.worn)
                    {
                        cell.face.sharedMesh = cell.veneer;
                        cell.face.GetComponent<MeshRenderer>().shadowCastingMode = replacesRock
                            ? UnityEngine.Rendering.ShadowCastingMode.On : UnityEngine.Rendering.ShadowCastingMode.Off;
                    }
                    cell.face.gameObject.SetActive(cell.worn);
                }
                if (copper != null) cell.ShowCopper(CopperView());
                cell.ready = true;
            }

            // Use the exact diagonal of the just-built collider for every rock
            // root. The padded rim supports fractures that overhang a cell edge.
            internal float Ground(float x, float z)
            {
                float u = Mathf.Clamp(x / Spacing + 1, 0, Padded - 1);
                float v = Mathf.Clamp(z / Spacing + 1, 0, Padded - 1);
                int i = Mathf.Min((int)u, Padded - 2), j = Mathf.Min((int)v, Padded - 2);
                return Triangle(heights, j * Padded + i, Padded, u - i, v - j);
            }


            // Height of the ground with its holes and banks.
            internal float Surface(float x, float z) => Ground(x, z) + (cuts == null ? 0 :
                ImpactPatch.Delta(cuts, Mathf.Clamp(x, 0, Side), Mathf.Clamp(z, 0, Side)));

            float Floor(float x, float z)
            {
                float y = Ground(x, z), ignored = 0;
                foreach (var stroke in strokes) stroke.Sample(x0 * (double)Side + x, z0 * (double)Side + z, ref y, ref ignored);
                return y;
            }

            // What lay where the ground was turned over went under with it.
            bool Gone(float x, float z) => Moved(x, z, out _);
            bool Moved(float x, float z, out float shift)
            {
                float turned = shift = 0;
                bool crushed = false;
                double east = x0 * (double)Side + x, north = z0 * (double)Side + z;
                foreach (var stroke in strokes)
                {
                    stroke.Sample(east, north, ref shift, ref turned);
                    crushed |= stroke.Crushes(east, north);
                }
                return crushed || turned > .42f;
            }

            // How much there is so far, and the way back to it.
            internal readonly struct Extent
            {
                internal readonly int Rock, RockFaces, Face, FaceFaces, Seats, Feet, Blocks;
                internal Extent(Groundwork tile) => (Rock, RockFaces, Face, FaceFaces, Seats, Feet, Blocks) =
                    (tile.fractures.Count, tile.fractures.Corners, tile.veneer.Count, tile.veneer.Corners, tile.seats.Count, tile.footprint.Count, tile.blocks.Count);
            }
            internal Extent Reach => new(this);
            internal void Recall(in Extent to)
            {
                fractures.Trim(to.Rock, to.RockFaces);
                veneer.Trim(to.Face, to.FaceFaces);
                blocks.RemoveRange(to.Blocks, blocks.Count - to.Blocks);
                seats.RemoveRange(to.Seats, seats.Count - to.Seats);
                footprint.RemoveRange(to.Feet, footprint.Count - to.Feet);
            }

            internal void Seat(float x, float z, float reach) => seats.Add((fractures.Count, veneer.Count, footprint.Count, x, z, reach));

            // A seat starts before its optional footprint. Keep indices stable
            // through both settlement and mining, then discard removed pieces.
            void Move(int k, float shift, bool gone)
            {
                if (k >= vein.from && k < vein.to)
                {
                    var block = blocks[k-vein.from];
                    block.centre.y += shift;
                    if (gone) block.ore = Matter.Air;
                    blocks[k-vein.from] = block;
                }
                var seat = seats[k];
                bool last = k + 1 == seats.Count;
                fractures.Move(seat.rock, last ? fractures.Count : seats[k + 1].rock, shift, gone);
                veneer.Move(seat.face, last ? veneer.Count : seats[k + 1].face, shift, gone);
                if (gone && seat.foot < (last ? footprint.Count : seats[k + 1].foot))
                    footprint[seat.foot] = default;
            }

            List<Vector3> Footprints()
            {
                footprint.RemoveAll(rock => rock.y == 0);
                return footprint;
            }

            // Rock is cut for the ground as it was, which keeps the random sequence
            // of the tile. Each piece then rides on the displaced surface as a whole,
            // or goes under where the ground was turned over. A broad one gives way
            // if any part of it stood there, and never rides above its lowest side.
            void Settle()
            {
                if (strokes.Count == 0) return;
                for (int k = 0; k < seats.Count; k++)
                {
                    var (_, _, _, x, z, reach) = seats[k];
                    bool gone = Moved(x, z, out float shift);
                    for (int i = 0; i < 6 && reach > 0 && !gone; i++)
                    {
                        float a = i * Mathf.PI / 3;
                        gone = Moved(x + reach * Mathf.Cos(a), z + reach * Mathf.Sin(a), out float side);
                        shift = Mathf.Min(shift, side);
                    }
                    if (shift == 0 && !gone) continue;
                    Move(k, shift, gone);
                }
            }

            // Berths, ramps and depots stay open, and so does the clearing of a hill.
            internal bool Taken(float x, float z, float radius)
            {
                if (claims != null && claims.Clear(x0 * (double)Side + x, z0 * (double)Side + z, radius)) return true;
                foreach (var site in hearths)
                {
                    if (site == null) break;
                    if (site.Occupied(x0 * (double)Side + x, z0 * (double)Side + z, radius)) return true;
                }
                return InClearing(clearing, x0, z0, x, z, radius);
            }

            internal static bool InClearing(Vector3 clearing, int x0, int z0, float x, float z, float radius)
            {
                if (clearing.z == 0) return false;
                float dx = x - clearing.x, dz = z - clearing.y, turn = Mathf.Atan2(dz, dx);
                float edge = clearing.z + radius + 1.6f * Mathf.Sin(3 * turn + x0) + 1.1f * Mathf.Sin(7 * turn + z0);
                return dx * dx + dz * dz < edge * edge;
            }

            internal bool AtHome(float x, float z, float radius) =>
                claims != null && claims.AtHome(x0 * (double)Side + x, z0 * (double)Side + z, radius);

            // Blocks stand all over a hill of ore. Leave the most level place of each
            // tile open, if it has one on which a ship can stand. It lies within the
            // tile, so that no other has to know of it.
            Vector3 Clearing()
            {
                const float room = 21;
                const int around = 12;
                var best = Vector3.zero;
                float least = .11f; // A slope of six degrees
                for (float z = room + 3; z <= Side - room - 3; z += 8)
                for (float x = room + 3; x <= Side - room - 3; x += 8)
                {
                    float middle = Ground(x, z);
                    if (middle < 1.5f) continue;
                    float dx = (Ground(x + 14, z) - Ground(x - 14, z)) / 28, dz = (Ground(x, z + 14) - Ground(x, z - 14)) / 28;
                    float rough = 0;
                    for (int i = 0; i < 2 * around; i++)
                    {
                        float a = i * 2 * Mathf.PI / around, r = i < around ? 9 : 18, u = r * Mathf.Cos(a), v = r * Mathf.Sin(a);
                        rough = Mathf.Max(rough, Mathf.Abs(Ground(x + u, z + v) - middle - u * dx - v * dz));
                    }
                    float score = Mathf.Sqrt(dx * dx + dz * dz) + .07f * rough;
                    if (rough > .7f || score >= least) continue;
                    least = score;
                    best = new Vector3(x, z, room);
                }
                return best;
            }

            void Outcrops(Vector2 pocket)
            {
                // Cull after generation so rocks away from the inlet keep their seed.
                bool Blocked(float x, float z, float radius) => Taken(x,z,radius) ||
                    (pocket != default && Vector2.Distance(pocket,new Vector2(x,z)) < 11 + radius);
                var random = new System.Random(unchecked((int)SiteSeed(Planet, x0, z0)));
                float Unit() => (float)random.NextDouble();
                var geology = Geology(Planet);
                var province = Province(Planet, (x0 + .5) * Side, (z0 + .5) * Side);
                // Wind and brine bury all but the most exposed fragments. The
                // walls of volcanic valleys reveal resistant vertical joints.
                bool sediment = province is Landform.SaltFlats or Landform.Dunes;
                bool columns = province is Landform.Calderas or Landform.Rifts;
                bool bedding = province == Landform.Folds;
                bool ejecta = province == Landform.ImpactBasins;
                // Waves undermine shallow slopes. Exposed ledges shed fragments
                // along the regional bedding. Leave smooth terraces clear to land.
                if (desert)
                {
                    cell.rubble ??= new DuneRocks.Rubble(footprintsOnly: stream == null);
                    cell.rubble.Clear();
                    Blocks(random);
                    return;
                }
                if (!HasAir(Planet)) { Boulders(random); return; }
                // CragField.cs sets its own rocks on this land.
                if (CragRule.Grow(Planet)) return;
                // A piece in somebody's way is cut and taken out again. The others are
                // then the same for everybody, whoever has landed here.
                int spent = 0;
                // Older land keeps every stone where its journeys found it.
                bool shaped = Highland(Planet) && ReliefMap.Revision >= 4;
                for (int i = 0; i < 120 && spent < 4500; i++)
                {
                    float x = Side * Unit(), z = Side * Unit();
                    float h = Ground(x, z);
                    if (h < -1.3f && !sunk) continue;
                    float dx = Ground(x + 1, z) - Ground(x - 1, z);
                    float dz = Ground(x, z + 1) - Ground(x, z - 1);
                    float grade = .5f * Mathf.Sqrt(dx * dx + dz * dz);
                    float shore = 1 - Mathf.Clamp01(Mathf.Abs(h) / 6);
                    if (grade > .3f || (grade < .06f && shore < .1f)) continue;
                    var p = PointOn(Planet, (x0 * Side + x) / RadiusOf(Planet), (z0 * Side + z) / RadiusOf(Planet));
                    float joint = Noise(RotateBand(p) * .023f);
                    float broken = joint + .32f * shore + .45f * grade - (sediment ? .98f : .64f);
                    if (broken < (shaped ? -Bared : 0)) continue;
                    float fan = shaped ? Exposure(x, z, h, dx, dz) : 0, bare = Mathf.Max(0, fan);
                    if (broken + (fan > 0 ? Bared : Buried) * fan < 0) continue;
                    float yaw = Mathf.Atan2(-dx, dz) + (ejecta ? 3.1f : .35f) * (Unit() - .5f);
                    float size = .8f + (joint + .21f * shore) * (.85f + 1.66f * Unit());
                    if (sediment) size *= .47f;
                    // Soil has crept over all but the top of what lies at a toe.
                    size *= 1 + .4f * Mathf.Min(0, fan);
                    float edge = Mathf.Min(Mathf.Min(x, Side - x), Mathf.Min(z, Side - z));
                    size = Mathf.Min(size, .66f * (Spacing + edge));
                    float rise = size * (1.07f - .57f * geology.z) * (.6f + Unit());
                    rise *= columns ? 1.35f : bedding || sediment ? .43f : 1;
                    if (!bedding && !sediment && joint > .76f && Unit() < (columns ? .48f : .18f))
                    {
                        var before = Reach;
                        var centre = new Vector3(x, h - rise * .24f, z);
                        // The outer ring plus its basal flare spans 1.91 radii.
                        Seat(x, z, 0);
                        footprint.Add(new Vector3(x, size * 1.23f, z));
                        fractures.Stack(random, centre, size * .63f, rise * 1.8f, yaw);
                        spent += fractures.Count - before.Rock;
                        if (Blocked(x, z, size * 1.23f)) Recall(before);
                        continue;
                    }

                    // Split the ledge into a low fan of overlapping beds, with
                    // individually grounded fragments along its exposed toe. A bare
                    // heath shoulder sheds lower, broader plates farther down the hill.
                    rise *= 1 - .45f * bare;
                    float c = Mathf.Cos(yaw), s = Mathf.Sin(yaw);
                    for (int k = 0; k < 4; k++)
                    {
                        float along = k == 0 ? 0 : size * (2.7f * Unit() - 1.35f);
                        float down = k == 0 ? 0 : size * (.42f + Unit() * .47f) * (1 + .7f * bare);
                        if (shaped) down = -down; // Older land has them on the uphill side
                        float px = x + c * along - s * down, pz = z + s * along + c * down;
                        if (px < 0 || px > Side || pz < 0 || pz > Side) continue;
                        float radius = k == 0 ? size : size * (.17f + .41f * Mathf.Pow(Unit(), 1 - .5f * bare));
                        var before = Reach;
                        float height = rise * (k == 0 ? 1 : .2f + .34f * Unit());
                        var basePoint = new Vector3(px, Ground(px, pz) - height * .21f, pz);
                        float breadth = (bedding ? .19f : ejecta ? .65f : .34f) + .33f * Unit();
                        Seat(px, pz, 0);
                        footprint.Add(new Vector3(px, radius * 1.72f, pz));
                        fractures.Rock(random, basePoint, radius, radius * breadth, height,
                            yaw + .38f * (Unit() - .5f), k == 0 ? 10 : 7);
                        spent += fractures.Count - before.Rock;
                        if (Blocked(px, pz, radius * 1.72f)) Recall(before);
                    }
                }
            }

            // How much easier rock shows on a bare heath shoulder, and how much harder
            // at a sheltered toe.
            const float Bared = .12f, Buried = .20f;

            // From -1 at the sheltered foot of a heath slope to 1 on its bare shoulder,
            // nought outside the heath. The place alone decides, never the tile, the
            // weather or who has landed here.
            float Exposure(float x, float z, float h, float dx, float dz)
            {
                double east = x0 * (double)Side + x, north = z0 * (double)Side + z;
                var habitat = Habitat.Sample(Planet, east, north, h, new Vector3(-dx, 2, -dz).normalized);
                float heath = habitat.Region.Heath * Mathf.Clamp01(1 - habitat.Zone.Frost - habitat.Zone.Heat);
                if (heath <= 0) return 0;
                const float reach = 16;
                float around = (IntactHeight(Planet, east + reach, north, 0) + IntactHeight(Planet, east - reach, north, 0) +
                    IntactHeight(Planet, east, north + reach, 0) + IntactHeight(Planet, east, north - reach, 0)) / 4;
                return heath * Mathf.Clamp((h - around) / .8f + 1.2f * (habitat.Wind - .3f), -1, 1);
            }

            // Hard beds break into ledges where they come out of the wall. Below them lie
            // the blocks that have fallen, half buried, and gravel in long patches.
            void Blocks(System.Random random)
            {
                float Unit() => (float)random.NextDouble();
                double east = x0 * (double)Side, north = z0 * (double)Side;
                var rubble = cell.rubble;
                bool wall = Ledges(random);
                var wind = Trade(Planet);
                float lee = Mathf.Atan2(wind.y, wind.x);
                for (int i = 0; i < 520; i++)
                {
                    float x = Side * Unit(), z = Side * Unit(), chance = Unit();
                    float dx = (Ground(x + 2, z) - Ground(x - 2, z)) / 4, dz = (Ground(x, z + 2) - Ground(x, z - 2)) / 4;
                    float grade = Mathf.Sqrt(dx * dx + dz * dz);
                    if (grade > .75f || grade < .10f && chance > .40f) continue;
                    var (share, loose) = SandAt(Planet, east + x, north + z);
                    if (share < .5f || loose > .95f && chance > (wall ? .11f : .010f)) continue;
                    float size = .20f + 2.5f * Mathf.Pow(Unit(), 4.5f);
                    size = Mathf.Min(size, .66f * (Spacing + Mathf.Min(Mathf.Min(x, Side - x), Mathf.Min(z, Side - z))));
                    var half = new Vector3(size * (.85f + .5f * Unit()), size * (.50f + .32f * Unit()), size * (.70f + .3f * Unit()));
                    float floor = Floor(x, z), buried = .28f + .34f * Unit();
                    var kind = size > 1 ? DuneRocks.Kind.Boulder : size > .34f ? DuneRocks.Kind.Block : DuneRocks.Kind.Stone;
                    bool gone = Gone(x, z) || Taken(x, z, size * 1.4f);
                    if (size > .3f && !gone) footprint.Add(new Vector3(x, size * 1.4f, z));
                    // On a slope a block settles flat against it, its short side uphill.
                    float turn = grade > .10f ? Mathf.Atan2(-dx, dz) + .7f * (Unit() - .5f) : 6.28f * Unit();
                    rubble.Add(kind, new Vector3(x, floor + half.y * (1 - 2 * buried), z), half, turn,
                        .4f * (Unit() - .5f) - (grade > .10f ? Mathf.Atan(grade) : 0),
                        random.Next(1000), 90 * Unit(), 90 + 400 * size, size > .3f, gone);
                    if (size > .55f && loose > .5f)
                        rubble.Add(DuneRocks.Kind.Drift, new Vector3(x, floor, z),
                            new Vector3(size, half.y * (.12f + .14f * Unit()), size * .95f), lee + .2f * (Unit() - .5f), 0, 0, 0, 1000, false, gone);
                }
                for (int i = 0; i < 90; i++)
                {
                    float x = Side * Unit(), z = Side * Unit();
                    float grade = Mathf.Max(Mathf.Abs(Ground(x + 2, z) - Ground(x - 2, z)), Mathf.Abs(Ground(x, z + 2) - Ground(x, z - 2))) / 4;
                    if (grade > .30f) continue;
                    var (share, loose) = SandAt(Planet, east + x, north + z);
                    if (share < .5f || loose > .95f && Unit() > .42f) continue;
                    int stones = 5 + (int)(26 * Unit() * Unit());
                    float spread = 1.2f + 5 * Unit();
                    for (int k = 0; k < stones; k++)
                    {
                        float a = spread * (Unit() + Unit() + Unit() - 1.5f) * 2.4f, b = spread * (Unit() + Unit() - 1);
                        float px = x + wind.x * a - wind.y * b, pz = z + wind.y * a + wind.x * b;
                        if (px < 0 || pz < 0 || px > Side || pz > Side) continue;
                        float size = .022f + .15f * Mathf.Pow(Unit(), 3.2f);
                        var half = new Vector3(size * (.9f + .7f * Unit()), size * (.45f + .35f * Unit()), size);
                        rubble.Add(DuneRocks.Kind.Stone, new Vector3(px, Floor(px, pz) + half.y * (.1f + .5f * Unit()), pz), half,
                            6.28f * Unit(), .6f * (Unit() - .5f), random.Next(1000), 90 * Unit(),
                            Mathf.Min(DuneRocks.StoneReach, 10 + 650 * size), false, Gone(px, pz));
                    }
                }
            }

            const int Contour = Side / Spacing + 1;
            readonly float[] beds = new float[Contour * Contour];

            // Follow the rim of each hard bed and three courses in its face across the
            // squares of the tile. Every crossing carries one length of ledge.
            bool Ledges(System.Random random)
            {
                float Unit() => (float)random.NextDouble();
                double east = x0 * (double)Side, north = z0 * (double)Side;
                bool rock = false;
                for (int j = 0; j <= 8 && !rock; j++)
                for (int i = 0; i <= 8 && !rock; i++) rock = !float.IsNaN(BedAt(east + 16 * i, north + 16 * j));
                if (!rock) return false;
                for (int j = 0; j < Contour; j++)
                for (int i = 0; i < Contour; i++) beds[j * Contour + i] = BedAt(east + i * Spacing, north + j * Spacing);
                for (int j = 0; j < Contour - 1; j++)
                for (int i = 0; i < Contour - 1; i++)
                {
                    int n = j * Contour + i;
                    float a = beds[n], b = beds[n + 1], c = beds[n + Contour], d = beds[n + Contour + 1];
                    float least = Mathf.Min(Mathf.Min(a, b), Mathf.Min(c, d)), most = Mathf.Max(Mathf.Max(a, b), Mathf.Max(c, d));
                    if (float.IsNaN(a + b + c + d) || most <= least) continue;
                    for (int bed = Mathf.FloorToInt(least); bed <= Mathf.FloorToInt(most); bed++)
                    {
                        float end = ShelfEnd(Seed(Planet), bed);
                        if (end == 0) continue;
                        for (int course = 0; course < 3; course++)
                        {
                            float level = bed + .97f - .27f * course;
                            if (level <= least || level >= most || Unit() < .05f) continue;
                            // Where the level meets the sides of the square.
                            Vector2 from = default, to = default;
                            int met = 0;
                            void Cross(float p, float q, float px, float pz, float qx, float qz)
                            {
                                if (p < level == q < level) return;
                                float t = (level - p) / (q - p);
                                var at = new Vector2(Mathf.Lerp(px, qx, t), Mathf.Lerp(pz, qz, t));
                                if (met++ == 0) from = at; else to = at;
                            }
                            Cross(a, b, 0, 0, 1, 0);
                            Cross(b, d, 1, 0, 1, 1);
                            Cross(c, d, 0, 1, 1, 1);
                            Cross(a, c, 0, 0, 0, 1);
                            if (met < 2) continue;
                            var fall = -new Vector2(b + d - a - c, c + d - a - b).normalized;
                            float proud = 1.2f + 1.0f * Unit();
                            var middle = new Vector2(i, j) * Spacing + (from + to) * (.5f * Spacing);
                            if (SandAt(Planet, east + middle.x, north + middle.y).loose > .35f) continue;
                            float thick = 3.1f + 1.5f * Unit(), top = Floor(middle.x, middle.y) + .2f + .5f * Unit();
                            // Reach the ground where that falls away in front.
                            thick = Mathf.Clamp(top - Floor(middle.x + fall.x * (proud + 1), middle.y + fall.y * (proud + 1)) + .5f, thick, 8);
                            var root = new Vector3(middle.x + fall.x * proud, top, middle.y + fall.y * proud);
                            bool gone = Gone(middle.x, middle.y);
                            if (!gone) footprint.Add(new Vector3(middle.x, 2.5f, middle.y));
                            cell.rubble.Add(DuneRocks.Kind.Ledge, root, new Vector3((to - from).magnitude * Spacing + 2.2f, thick, 5.5f + 1.5f * Unit()),
                                Mathf.Atan2(-fall.x, fall.y) + .10f * (Unit() - .5f), 0, random.Next(1000), 2.4f * (Unit() - .5f), 1000, true, gone);
                        }
                    }
                }
                return true;
            }

            internal void Release() => task?.Wait();
        }
    }
}
