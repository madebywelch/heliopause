using UnityEngine;

namespace Heliopause
{
    // Both bunks have a forward pillow. Kestrel's is on the port side,
    // with the window alongside the sleeper and the aisle to starboard.
    public sealed class Berth
    {
        readonly float viewYaw, aisle;
        readonly Vector3 pillow, reclined, edge;
        static readonly Quaternion Supine = Quaternion.Euler(-82.5f, 180, 0);
        readonly Expedition game;
        readonly CharacterController motor;
        readonly Transform eye;
        readonly bool ladder;
        Vector3 start, exit;
        Quaternion startLook;
        bool rising;
        float elapsed;
        public bool Moving { get; private set; }
        internal bool Rising => rising;
        // Where the sleeper gets up.
        internal Vector3 Way => exit;

        public Berth(Expedition game, CharacterController motor)
        {
            this.game = game;
            this.motor = motor;
            eye = game.eyes.transform;
            ladder = Fleet.Active == ShipType.Heron;
            if (Fleet.Active.Deck is ShipType.Layout deck)
            {
                viewYaw = deck.Window;
                aisle = deck.Aisle;
                pillow = deck.Pillow;
                reclined = deck.Foot;
                edge = deck.Edge;
            }
            else
            {
                viewYaw = 163;
                aisle = -1;
                pillow = new(1.086f, 1.167f, .428f);
                reclined = new(1.159f, .851f, -.949f);
                edge = new(.64f, 1.56f, -.142f);
            }
        }

        public bool CanUse(RaycastHit hit) => game.Feet.Grounded && !game.Outside && hit.distance <= 2.1f &&
            (ladder ? hit.collider.name == "Ladder" : hit.collider.name is "Berth" or "Berth pillow" && hit.point.y > .452f);

        // Check the full walking capsule. A pulled-out drawer can block the
        // original approach, in which case use the next clear point on the aisle.
        bool FindExit()
        {
            bool Free(Vector3 point)
            {
                var bottom = point + Vector3.up * (.01f + motor.radius);
                var top = point + Vector3.up * (.01f + game.Feet.StandingHeight - motor.radius);
                return !Physics.CheckCapsule(bottom, top, motor.radius + .012f,
                    Physics.DefaultRaycastLayers, QueryTriggerInteraction.Ignore);
            }
            if (Free(exit)) return true;
            if (ladder)
            {
                foreach (var next in Fleet.Active.Deck.LoungeExits)
                {
                    if (!Free(next)) continue;
                    exit = next;
                    return true;
                }
            }
            for (int i = 0; i < 4; i++)
            {
                var next = Kestrel.Active ?
                    KestrelWalk.BerthApproach + Vector3.forward * ((i - 1.5f) * .46f) :
                    new Vector3(-.13f, .036f, -.592f + i * .33f);
                if (!Free(next)) continue;
                exit = next;
                return true;
            }
            return false;
        }

        public bool LieDown()
        {
            if (Moving || !game.Feet.Grounded || game.Outside) return false;
            exit = Kestrel.Active ? KestrelWalk.BerthApproach :
                new Vector3(.115f, .036f, Mathf.Clamp(game.transform.position.z, -.592f, .438f));
            if (!FindExit()) return false;
            Begin(false);
            motor.enabled = false;
            game.Feet.Recline();
            game.transform.SetPositionAndRotation(reclined, Supine);
            return true;
        }

        // Already lying there, as someone who slept through the whole absence.
        internal void Sleep(Vector3 way)
        {
            exit = way;
            Moving = rising = false;
            motor.enabled = false;
            game.Feet.Recline();
            game.transform.SetPositionAndRotation(reclined, Supine);
            if (game.suit) game.suit.gameObject.SetActive(true);
        }

        public bool WantsUp(Hands k) => !Moving && (k.Down(Act.Use) || k.Down(Act.Mount) || k.Down(Act.Stir) || k.Down(Act.Jump));

        public void Stand()
        {
            if (Moving) return;
            if (ladder)
            {
                if (!FindExit()) return;
            }
            else exit = game.Feet.Somewhere(exit);
            Begin(true);
        }

        void Begin(bool stand)
        {
            rising = stand;
            Moving = true;
            elapsed = 0;
            start = eye.position;
            startLook = eye.rotation;
            if (game.suit) game.suit.gameObject.SetActive(false);
        }

        // Called after ordinary look input. Only the eye turns while resting.
        // Return true once the controller is safely back on the deck.
        public bool Tick(float dt, ref float yaw, ref float pitch)
        {
            if (!Moving)
            {
                float centre = Kestrel.Active ? 180 : viewYaw;
                yaw = centre + Mathf.Clamp(Mathf.DeltaAngle(centre, yaw), -99, 91);
                pitch = Mathf.Clamp(pitch, -81, 28);
                eye.SetPositionAndRotation(pillow, Quaternion.Euler(pitch, yaw, 0));
                return false;
            }

            elapsed += dt;
            float phase = Mathf.Clamp01(elapsed / (ladder ? 1.8f : rising ? .54f : .66f));
            float t = Mathf.SmoothStep(0, 1, phase);
            yaw = rising ? aisle * (game.steps.Overturned ? -90 : 90) : viewYaw;
            // Heron's porthole is 45 cm above the resting eye.
            pitch = rising ? 7 : ladder ? -21 : -3;
            var facing = rising ? game.Feet.Facing(yaw) : Quaternion.Euler(0, yaw, 0);
            var end = rising ? exit + facing * new Vector3(0, 1.62f, .11f) : pillow;
            // Sit at the open edge before rolling onto the pillow. The arch
            // stays below the linen lockers and inboard of the reading light.
            var p = ladder ? Climb(rising ? end : start, rising ? start : end, rising ? 1 - phase : phase) :
                Vector3.Lerp(Vector3.Lerp(start, edge, t), Vector3.Lerp(edge, end, t), t);
            eye.SetPositionAndRotation(p, Quaternion.Slerp(startLook, facing * Quaternion.Euler(pitch, 0, 0), t));
            if (t < 1) return false;
            Moving = false;
            if (rising)
            {
                game.transform.SetPositionAndRotation(exit, facing);
                eye.localPosition = new Vector3(0, 1.62f, .11f);
                eye.localRotation = Quaternion.Euler(pitch, 0, 0);
                motor.enabled = !game.Feet.GravityWalk;
                game.Feet.Reset();
            }
            if (game.suit) game.suit.gameObject.SetActive(true);
            return rising;
        }

        // Reach the rungs before climbing. Stay centred in the hatch through both
        // the cabin ceiling and the bunk floor, then turn onto the pillow.
        Vector3 Climb(Vector3 deck, Vector3 bed, float t)
        {
            var p = Vector3.Lerp(deck, edge, Mathf.SmoothStep(0, 1, t / .34f));
            p.y = Mathf.SmoothStep(deck.y, edge.y, Mathf.InverseLerp(.22f, .8f, t));
            return Vector3.Lerp(p, bed, Mathf.SmoothStep(0, 1, Mathf.InverseLerp(.7f, 1, t)));
        }
    }
}
