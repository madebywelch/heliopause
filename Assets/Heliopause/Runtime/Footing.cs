using UnityEngine;
using UnityEngine.InputSystem;

namespace Heliopause
{
    // The controller moves in the ship's frame. Animate only the distance it
    // actually travelled, so pushing on a closed hatch cannot produce footsteps.
    public sealed class Footing
    {
        readonly Expedition game;
        readonly CharacterController motor;
        readonly Transform body, suit, torso, helmet;
        readonly Vector3 rest, helmetBind;
        readonly Quaternion helmetRotation;
        readonly Limb left, right;
        readonly AudioSource boots;
        readonly float stepOffset;
        readonly Vector3 standingCenter;
        const float CrouchDrop = .56f, RampReach = 1.65f;
        Vector3 direction, landing;
        float stance;
        float phase = .5f, gait, airborne, compression, airTime;

        public float StandingHeight { get; }
        public bool Crouched => stance > .5f;
        public bool Climbing { get; private set; }
        public bool Grounded { get; private set; }
        public float VerticalSpeed { get; private set; }
        public int Contacts { get; private set; }
        public int Jumps { get; private set; }

        public Footing(Expedition game, CharacterController motor)
        {
            this.game = game;
            this.motor = motor;
            stepOffset = motor.stepOffset;
            StandingHeight = motor.height;
            standingCenter = motor.center;
            body = game.transform;
            suit = game.suit;
            if (suit)
            {
                // CharacterController stops a skin width short of the floor.
                // Offset the rig so both soles rest on the support plane.
                rest = suit.localPosition + Vector3.up * (motor.center.y - motor.height * .5f - motor.skinWidth);
                torso = new GameObject("Spine").transform;
                torso.SetPositionAndRotation(suit.TransformPoint(Vector3.up * .875f), body.rotation);
                torso.SetParent(suit, true);
                suit.Find("Chest").SetParent(torso, true);
                // Keep the helmet directly addressable for the exterior view.
                // Its hidden shower contacts must still follow the spine.
                helmet = suit.Find("SuitHelmet");
                if (helmet)
                {
                    helmetBind = torso.InverseTransformPoint(helmet.position);
                    helmetRotation = Quaternion.Inverse(torso.rotation) * helmet.rotation;
                }
                left = new Limb(suit, torso, -1);
                right = new Limb(suit, torso, 1);
            }

            // Pitch and stopping a contact must never affect the engine starter.
            boots = body.gameObject.AddComponent<AudioSource>();
            boots.playOnAwake = false;
            if (game.boot) game.boot.LoadAudioData();
            if (game.gravel) game.gravel.LoadAudioData();
        }

        public void Reset()
        {
            Grounded = Climbing = false;
            Resize(0);
            VerticalSpeed = gait = airborne = compression = airTime = 0;
            direction = Vector3.zero;
            phase = .5f;
            boots.Stop();
            motor.stepOffset = stepOffset;
            if (suit) Pose(0, 0);
        }

        public void Recline()
        {
            Reset();
            if (!suit) return;
            suit.localPosition = rest;
            left.RestArms(body);
            right.RestArms(body);
        }

        // Test the full rounded top of the capsule, including the skin margin.
        float Headroom(float height)
        {
            Vector3 top = body.TransformPoint(motor.center) + Vector3.up * (motor.height * .5f - motor.radius);
            float margin = motor.skinWidth + .025f;
            if (Physics.SphereCast(top, motor.radius, Vector3.up, out var hit, height + margin,
                Physics.DefaultRaycastLayers, QueryTriggerInteraction.Ignore))
                return Mathf.Max(0, hit.distance - margin);
            return height;
        }

        void Resize(float amount)
        {
            if (stance == amount) return;
            stance = amount;
            float drop = CrouchDrop * Mathf.SmoothStep(0, 1, stance);
            // Move the capsule centre by half the change to keep the feet fixed.
            motor.height = StandingHeight - drop;
            motor.center = standingCenter - Vector3.up * (.5f * drop);
        }

        bool ClimbBerth(Vector3 travel)
        {
            if (travel.x < .4f || !Physics.Raycast(body.position + Vector3.up * .49f, travel,
                out var hit, .95f, Physics.DefaultRaycastLayers, QueryTriggerInteraction.Ignore) ||
                hit.collider.name != "Berth") return false;
            // Board at the foot of the mattress, clear of the lamp and pillow.
            var bounds = hit.collider.bounds;
            landing = new Vector3(bounds.min.x + motor.radius + .045f, bounds.max.y,
                Mathf.Clamp(hit.point.z, -.802f, -.492f));
            if ((landing - body.position).sqrMagnitude > 1.55f * 1.55f) return false;
            var lower = landing + Vector3.up * (motor.radius + .035f);
            var upper = landing + Vector3.up * (StandingHeight - CrouchDrop - motor.radius + .2f);
            return !Physics.CheckCapsule(lower, upper, motor.radius + .008f,
                Physics.DefaultRaycastLayers, QueryTriggerInteraction.Ignore);
        }

        bool ClimbRamp(Vector3 travel)
        {
            if (!game.steps.Fallback || !game.steps.Ready || travel.x > -.4f) return false;
            var tip = game.steps.RampTip;
            var delta = body.position - tip;
            // On a ledge the end can hang beyond ordinary jump height. Grab
            // the lip from dry ground and pull onto the centre of the tread.
            if (delta.x < -.05f || delta.x > 1.05f || Mathf.Abs(delta.z) > .5f ||
                delta.y > -.08f || delta.y < -RampReach) return false;
            if (!Physics.Raycast(tip + new Vector3(-.38f, .65f, 0), Vector3.down,
                out var hit, .92f, Physics.DefaultRaycastLayers, QueryTriggerInteraction.Ignore) ||
                hit.collider.name != "Toe board") return false;
            landing = hit.point;
            return true;
        }

        public void Walk(Keyboard k, float dt, bool control)
        {
            if (!motor.enabled || dt <= 0) return;
            bool outside = game.Outside;
            bool fast = k.leftShiftKey.isPressed || k.rightShiftKey.isPressed;
            float speed = outside ? (fast ? 4.6f : 2.65f) : (fast ? 3.12f : 1.76f);
            var input = control ? new Vector3((k.dKey.isPressed ? 1 : 0) - (k.aKey.isPressed ? 1 : 0), 0,
                (k.wKey.isPressed ? 1 : 0) - (k.sKey.isPressed ? 1 : 0)).normalized : Vector3.zero;
            Vector3 travelDirection = body.TransformDirection(input);
            if (!Grounded && airTime == 0 && VerticalSpeed == 0)
                Grounded = (motor.Move(Vector3.down * .04f) & CollisionFlags.Below) != 0;
            bool supported = Grounded && motor.isGrounded;
            bool jump = supported && control && k.spaceKey.wasPressedThisFrame;
            if (jump && Headroom(.18f) >= .18f)
                Climbing = outside ? ClimbRamp(travelDirection) : ClimbBerth(travelDirection);
            bool low = Climbing || control && (k.leftCtrlKey.isPressed || k.rightCtrlKey.isPressed);
            float needed = StandingHeight - motor.height;
            if (!low && needed > 0 && Headroom(needed) < needed) low = true;
            Resize(Mathf.MoveTowards(stance, low ? 1 : 0, dt / (Climbing ? .14f : .19f)));
            speed = Mathf.Lerp(speed, outside ? 1.45f : 1.02f, stance);
            Vector3 step = travelDirection * (speed * dt);
            if (Climbing)
            {
                Vector3 toward = landing - body.position;
                toward.y = 0;
                if (outside)
                {
                    // Pull up beside a suspended tread before moving over it.
                    // Otherwise the crouched capsule can slip underneath.
                    var lip = game.steps.RampTip;
                    if (body.position.y < lip.y - .12f)
                        toward.x = lip.x + motor.radius + .055f - body.position.x;
                }
                step = Vector3.ClampMagnitude(toward, 3.65f * dt);
            }
            if (outside && !Climbing && step.sqrMagnitude > 0 && !CanStepOntoShore(step)) step = Vector3.zero;

            // The inhabited deck remains a stable walking frame even in orbit.
            float gravity = outside ? Orbit.GravityAt(game.Altitude) : 9.81f;
            if (jump)
            {
                float rise;
                if (Climbing)
                {
                    float edge = outside ? Mathf.Max(landing.y, game.steps.RampTip.y + .08f) : landing.y;
                    rise = edge - body.position.y + .15f;
                }
                else rise = Headroom(outside ? .56f : .21f);
                if (rise > .045f)
                {
                    VerticalSpeed = Mathf.Sqrt(2 * gravity * rise);
                    supported = false;
                    Jumps++;
                }
            }
            float offset = supported ? stepOffset : 0;
            if (motor.stepOffset != offset) motor.stepOffset = offset;
            float dy = supported ? -Mathf.Max(.025f, step.magnitude * .7f) : (VerticalSpeed - .5f * gravity * dt) * dt;
            var before = body.position;
            var flags = motor.Move(step + Vector3.up * dy);
            // CharacterController climbs steps automatically but can launch
            // off the descending sill in low gravity. Follow walkable drops
            // only within its step height, leaving genuine falls ballistic.
            if (supported && (flags & CollisionFlags.Below) == 0 && step.sqrMagnitude > 0 &&
                Physics.Raycast(body.position + Vector3.up * .04f, Vector3.down, out var surface, stepOffset + .04f,
                    Physics.DefaultRaycastLayers, QueryTriggerInteraction.Ignore) && surface.normal.y > .71f)
                flags |= motor.Move(Vector3.down * stepOffset);
            VerticalSpeed = supported ? 0 : Mathf.Max(-42, VerticalSpeed - gravity * dt);
            if ((flags & CollisionFlags.Above) != 0)
            {
                VerticalSpeed = Mathf.Min(VerticalSpeed, 0);
                Climbing = false;
            }
            Grounded = (flags & CollisionFlags.Below) != 0 && VerticalSpeed <= 0;
            var travel = body.InverseTransformDirection(body.position - before);
            travel.y = 0;
            float distance = Mathf.Min(travel.magnitude, step.magnitude);
            float actual = distance / dt;
            compression *= Mathf.Exp(-14 * dt);
            if (!Grounded)
            {
                airTime += dt;
                if (boots.isPlaying) boots.Stop();
            }
            else
            {
                Climbing = false;
                if (airTime > .12f && VerticalSpeed < -.6f)
                {
                    compression = Mathf.Clamp01(-VerticalSpeed / 2);
                    phase = phase < 1 ? 1 : 0;
                    Contact(.43f + .17f * compression);
                }
                else if (actual > .05f)
                {
                    // An integer crossing is heel strike on alternating feet.
                    float next = phase + distance / (.58f + .165f * actual);
                    bool strike = (int)next != (int)phase;
                    phase = Mathf.Repeat(next, 2);
                    if (strike) Contact(Mathf.Lerp(.31f, .47f, actual / 4.6f));
                }
                VerticalSpeed = airTime = 0;
            }
            float drive = Grounded ? Mathf.Clamp01(actual / 1.6f) : 0;
            gait = Mathf.Lerp(gait, drive, 1 - Mathf.Exp(-(drive > gait ? 16 : 10) * dt));
            airborne = Grounded ? 0 : Mathf.Lerp(airborne, 1, 1 - Mathf.Exp(-15 * dt));
            // Extend the legs on approach so heel strike and landing sound
            // coincide even when stepping off a ledge onto a lower surface.
            if (VerticalSpeed < 0 && Physics.Raycast(body.position + Vector3.up * .1f, Vector3.down,
                out var ground, .31f, Physics.DefaultRaycastLayers, QueryTriggerInteraction.Ignore))
                airborne = Mathf.Min(airborne, Mathf.SmoothStep(0, 1, (ground.distance - .11f) / .20f));
            if (actual > .05f) direction = Vector3.Lerp(direction, travel.normalized, 1 - Mathf.Exp(-17 * dt));
            float wave = Mathf.Cos(phase * Mathf.PI);
            float sway = .011f * Mathf.Sin(phase * Mathf.PI) * gait;
            if (suit) Pose(wave, sway);
            if (control) game.eyes.transform.localPosition = new Vector3(sway * .42f,
                1.62f - (StandingHeight - motor.height) + .006f * (1 - 2 * wave * wave) * gait
                - .023f * compression, .11f + stance * .065f);
        }

        void Contact(float volume)
        {
            Contacts++;
            bool leftFoot = phase < 1;
            bool support = Physics.Raycast(body.position + Vector3.up * .2f, Vector3.down,
                out var hit, .65f, Physics.DefaultRaycastLayers, QueryTriggerInteraction.Ignore);
            if (support && hit.collider.name is "Berth" or "Berth pillow") return;
            bool stone = game.Outside && support && !hit.transform.IsChildOf(game.weather.transform);
            var clip = stone ? game.gravel : game.boot;
            if (!clip) return;
            boots.clip = clip;
            // Deck.wav and Shingle.wav have different amounts of leading silence.
            boots.timeSamples = (int)(clip.frequency * (stone ? .06f : .04f));
            boots.pitch = (leftFoot ? .965f : 1.015f) + .025f * Mathf.Sin(Contacts * 2.37f);
            boots.panStereo = leftFoot ? -.12f : .12f;
            boots.volume = volume * (stone ? 1 : .74f) * game.Settings.cues * (1 - .48f * stance);
            boots.Play();
        }

        bool CanStepOntoShore(Vector3 step)
        {
            var to = body.position + step + step.normalized * .12f;
            float depth = Grounded ? 1.12f : 1.8f;
            if (game.steps.Fallback && game.steps.Ready && step.x > 0)
            {
                var delta = to - game.steps.RampTip;
                if (Mathf.Abs(delta.z) < .56f && delta.x > -.12f && delta.x < 1.5f)
                    depth = Mathf.Max(depth, .52f + delta.y + RampReach);
            }
            if (!Physics.Raycast(to + Vector3.up * .52f, Vector3.down, out var hit, depth,
                Physics.DefaultRaycastLayers, QueryTriggerInteraction.Ignore)) return false;
            if (hit.transform.IsChildOf(game.weather.transform)) return true;
            var surface = game.Rotation * hit.point;
            float line = OceanWorld.Waterline(game.Latitude * OceanWorld.Radius + surface.x,
                game.SurfaceAngle * OceanWorld.Radius + surface.z);
            return surface.y + game.Local.Position.y >= line - OpenOcean.Draft - .2f;
        }

        void Pose(float wave, float sway)
        {
            float crouch = Mathf.SmoothStep(0, 1, stance);
            float reach = .235f * direction.z * gait * wave * (1 - .4f * crouch);
            float sink = .008f * gait + reach * reach / 1.30f + .043f * compression + .405f * crouch;
            torso.rotation = body.rotation * Quaternion.Euler(27 * crouch, 0, 0);
            // The suit sleeves extend past the walking capsule. Shift away
            // from a bulkhead without changing the controller or camera path.
            Vector3 chest = body.position + Vector3.up * (1.12f - sink);
            float width = .37f + .02f * gait + .035f * airborne;
            float Room(Vector3 axis) => Physics.SphereCast(chest, .16f, axis, out var hit, width - .16f,
                Physics.DefaultRaycastLayers, QueryTriggerInteraction.Ignore) ? width - .16f - hit.distance : 0;
            float shift = Mathf.Clamp(Room(-body.right) - Room(body.right), -.1f, .1f);
            Vector3 origin = rest + Vector3.right * shift;
            suit.localPosition = origin + new Vector3(sway, -sink, -.095f * crouch);
            if (helmet) helmet.SetPositionAndRotation(torso.TransformPoint(helmetBind), torso.rotation * helmetRotation);
            float side = .042f * direction.x * gait * wave;
            left.Pose(body, origin, phase, reach, side, gait, airborne, Grounded, crouch);
            right.Pose(body, origin, Mathf.Repeat(phase + 1, 2), -reach, -side, gait, airborne, Grounded, crouch);
        }

        sealed class Limb
        {
            readonly Transform arm, elbow, thigh, knee, ankle;
            readonly Vector3 upper, lower;
            readonly float side;

            public Limb(Transform suit, Transform torso, int side)
            {
                this.side = side;
                string prefix = side < 0 ? "Left" : "Right";
                Transform Joint(string name, float x, float y, float z, Transform parent)
                {
                    var mesh = suit.Find(prefix + name);
                    var pivot = new GameObject(prefix + name + " pivot").transform;
                    // The FBX root faces -Z. Give all pivots player-local axes.
                    pivot.SetPositionAndRotation(suit.TransformPoint(new Vector3(-side * x, y, -z)), suit.parent.rotation);
                    pivot.SetParent(parent, true);
                    if (mesh) mesh.SetParent(pivot, true);
                    return pivot;
                }

                arm = Joint("Arm", .224f, 1.343f, -.008f, torso);
                elbow = Joint("Forearm", .290f, 1.063f, .042f, arm);
                Joint("Glove", .272f, .893f, .256f, elbow);
                thigh = Joint("Leg", .114f, .875f, 0, suit);
                knee = Joint("Shin", .139f, .486f, .031f, thigh);
                ankle = Joint("Boot", .156f, .171f, .012f, knee);
                upper = knee.localPosition;
                lower = ankle.localPosition;
            }

            // Straighten the forearm's built-in bend and let the glove rest
            // along the edge of the blanket, clear of the breathing hoses.
            public void RestArms(Transform body)
            {
                arm.rotation = body.rotation * Quaternion.Euler(22, 0, 0);
                elbow.localRotation = Quaternion.Euler(23 + side, 0, 0);
            }

            public void Pose(Transform body, Vector3 rest, float phase, float reach, float lateral,
                float gait, float airborne, bool grounded, float crouch)
            {
                var facing = body.rotation;
                float breath = .7f * Mathf.Sin(Time.time * 1.52f) * (1 - gait);
                // Shorten only the forward reach as the hand approaches a panel.
                var palm = body.TransformPoint(new Vector3(rest.x + side * .25f, 1 - .405f * crouch, 0));
                float free = Physics.SphereCast(palm, .08f, body.forward, out var obstacle, .38f,
                    Physics.DefaultRaycastLayers, QueryTriggerInteraction.Ignore)
                    ? Mathf.InverseLerp(.18f, .38f, obstacle.distance) : 1;
                float swingAngle = 78 * reach - 6 * airborne + 9 * crouch;
                arm.rotation = facing * Quaternion.Euler(Mathf.Max(swingAngle, swingAngle * free) + breath,
                    0, side * (3 * gait + 7 * airborne));
                elbow.localRotation = Quaternion.Euler((-12 * gait - 19 * airborne - 30 * crouch) * free, 0, 0);
                float swing = Mathf.Clamp01(phase - 1);
                float lift = Mathf.Sin(Mathf.PI * swing) * gait;
                float roll = 12 * Mathf.Sin(2 * Mathf.PI * swing) * lift;
                var foot = rest + new Vector3(side * .156f + lateral, 0, .012f + reach + airborne * side * .072f);
                var normal = Vector3.up;
                if (grounded && Physics.Raycast(body.TransformPoint(foot) + Vector3.up * .25f, Vector3.down,
                    out var floor, .48f, Physics.DefaultRaycastLayers, QueryTriggerInteraction.Ignore)
                    && floor.normal.y > .72f)
                {
                    foot.y += Mathf.Clamp(.25f - floor.distance, -.12f, .13f);
                    normal = body.InverseTransformDirection(floor.normal);
                }
                foot += .171f * normal + Vector3.up * (.11f * lift + airborne * (.086f + side * .025f));
                // Solve the two rigid segments for the requested ankle position.
                // Bend the knee towards the toes and keep the planted sole level.
                var target = foot - body.InverseTransformPoint(thigh.position);
                float length = Mathf.Clamp(target.magnitude, .55f - .37f * crouch, upper.magnitude + lower.magnitude);
                Vector3 axis = target.normalized;
                float along = (upper.sqrMagnitude - lower.sqrMagnitude + length * length) / (2 * length);
                Vector3 bend = Vector3.ProjectOnPlane(Vector3.forward, axis).normalized;
                Vector3 joint = axis * along + bend * Mathf.Sqrt(Mathf.Max(0, upper.sqrMagnitude - along * along));
                thigh.rotation = facing * Quaternion.FromToRotation(upper, joint);
                knee.rotation = facing * Quaternion.FromToRotation(lower, axis * length - joint);
                ankle.rotation = facing * Quaternion.FromToRotation(Vector3.up, normal) * Quaternion.Euler(roll, 0, 0);
            }
        }
    }
}
