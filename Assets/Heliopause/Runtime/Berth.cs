using UnityEngine;
using UnityEngine.InputSystem;

namespace Heliopause
{
    // Positions in the cabin frame, in metres. The pillow is forward and the
    // side window aft of the berth, so the view looks along the quilt.
    public sealed class Berth
    {
        const float ViewYaw = 163, ViewPitch = -3;
        static readonly Vector3 Pillow = new(1.086f, 1.167f, .428f);
        static readonly Vector3 Reclined = new(1.159f, .851f, -.949f);
        static readonly Quaternion Supine = Quaternion.Euler(-82.5f, 180, 0);
        readonly Expedition game;
        readonly CharacterController motor;
        readonly Transform eye;
        Vector3 start, exit;
        Quaternion startLook;
        bool rising;
        float elapsed;
        public bool Moving { get; private set; }

        public Berth(Expedition game, CharacterController motor)
        {
            this.game = game;
            this.motor = motor;
            eye = game.eyes.transform;
        }

        public bool CanUse(RaycastHit hit) => game.Feet.Grounded && !game.Outside &&
            hit.collider.name is "Berth" or "Berth pillow" && hit.point.y > .452f && hit.distance <= 2.1f;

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
            for (int i = 0; i < 4; i++)
            {
                var next = new Vector3(-.13f, .036f, -.592f + i * .33f);
                if (!Free(next)) continue;
                exit = next;
                return true;
            }
            return false;
        }

        public bool LieDown()
        {
            if (Moving || !game.Feet.Grounded || game.Outside) return false;
            exit = new Vector3(.115f, .036f, Mathf.Clamp(game.transform.position.z, -.592f, .438f));
            if (!FindExit()) return false;
            Begin(false);
            motor.enabled = false;
            game.Feet.Recline();
            game.transform.SetPositionAndRotation(Reclined, Supine);
            return true;
        }

        public bool WantsUp(Keyboard k) => !Moving && (k.eKey.wasPressedThisFrame || k.fKey.wasPressedThisFrame ||
            k.wKey.wasPressedThisFrame || k.sKey.wasPressedThisFrame || k.aKey.wasPressedThisFrame ||
            k.dKey.wasPressedThisFrame || k.spaceKey.wasPressedThisFrame);

        public void Stand()
        {
            if (!Moving && FindExit()) Begin(true);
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
                yaw = ViewYaw + Mathf.Clamp(Mathf.DeltaAngle(ViewYaw, yaw), -99, 91);
                pitch = Mathf.Clamp(pitch, -81, 28);
                eye.SetPositionAndRotation(Pillow, Quaternion.Euler(pitch, yaw, 0));
                return false;
            }

            elapsed += dt;
            float t = Mathf.SmoothStep(0, 1, elapsed / (rising ? .54f : .66f));
            yaw = rising ? -90 : ViewYaw;
            pitch = rising ? 7 : ViewPitch;
            var end = rising ? exit + new Vector3(-.11f, 1.62f, 0) : Pillow;
            // Sit at the open edge before rolling onto the pillow. The arch
            // stays below the linen lockers and inboard of the reading light.
            var edge = new Vector3(.64f, 1.56f, -.142f);
            var p = Vector3.Lerp(Vector3.Lerp(start, edge, t), Vector3.Lerp(edge, end, t), t);
            eye.SetPositionAndRotation(p, Quaternion.Slerp(startLook, Quaternion.Euler(pitch, yaw, 0), t));
            if (t < 1) return false;
            Moving = false;
            if (rising)
            {
                game.transform.SetPositionAndRotation(exit, Quaternion.Euler(0, yaw, 0));
                eye.localPosition = new Vector3(0, 1.62f, .11f);
                eye.localRotation = Quaternion.Euler(pitch, 0, 0);
                motor.enabled = true;
                game.Feet.Reset();
            }
            if (game.suit) game.suit.gameObject.SetActive(true);
            return rising;
        }
    }
}
