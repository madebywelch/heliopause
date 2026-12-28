using UnityEngine;

namespace Heliopause
{
    // A step is the heel, the drag of the toe a moment later and the suit
    // moving above both. Independent voices leave the previous boot's decay
    // intact during a run, a jump or a change of footing at the ramp lip. All
    // of it reaches the ear through the boots, so it stays close and dry.
    sealed class Footfalls
    {
        sealed class Bank
        {
            readonly AudioClip[] clips = new AudioClip[6];
            readonly int count;
            int remaining;
            public readonly float gain;
            public readonly int lead;

            static bool Ready(AudioClip clip) =>
                clip && (clip.loadState == AudioDataLoadState.Loaded || clip.LoadAudioData());

            public Bank(string name, float gain, AudioClip fallback = null, float trim = 0)
            {
                this.gain = gain;
                for (int i = 1; i <= clips.Length; i++)
                {
                    var clip = Resources.Load<AudioClip>($"Footsteps/{name}{i}");
                    if (Ready(clip)) clips[count++] = clip;
                }
                // Only the original Deck and Shingle recordings have long
                // pre-roll. Keep their quiet lead-in ahead of the transient.
                if (count == 0 && Ready(fallback))
                {
                    clips[count++] = fallback;
                    lead = Mathf.Clamp((int)(fallback.frequency * trim), 0, fallback.samples - 1);
                }
                remaining = count;
            }

            public AudioClip Draw(System.Random random)
            {
                if (count == 0) return null;
                // The last draw of each shuffle ends in slot zero. Exclude
                // that slot on the next first draw, including after a detour.
                int start = remaining == 0 && count > 1 ? 1 : 0;
                if (remaining == 0) remaining = count;
                int index = random.Next(start, remaining);
                var clip = clips[index];
                clips[index] = clips[--remaining];
                clips[remaining] = clip;
                return clip;
            }
        }

        readonly Expedition game;
        readonly Transform ship, steps, toe, sill, berth, pillow;
        readonly Bank cabin, ramp, gravel, grass, soil, mud, rock, snow, shallow;
        readonly Bank loose, blades, hard, powder, wet, suit;
        // Loud cloth over a clean deck reads as grit under the boot.
        internal const float DeckRustle = .35f;
        readonly System.Random random = new();
        // At the fastest sideways run a boot lands every 200 ms, and each heel
        // has 600 ms to ring before its voice returns.
        readonly AudioSource[] heels = new AudioSource[3], scuffs = new AudioSource[2];
        readonly AudioSource fabric;
        int next, drag;
        // The last boot came down on clean plate inside the ship.
        internal bool OnDeck { get; private set; }

        public Footfalls(Expedition game)
        {
            this.game = game;
            ship = game.weather.transform;
            steps = ship.Find("Steps");
            toe = ship.Find("Toe board");
            sill = (game.Model ? game.Model.transform : ship).Find("Threshold");
            var cabinRoot = game.Model ? ship.Find(KestrelWalk.StructureName) : ship;
            berth = cabinRoot.Find("Berth");
            pillow = cabinRoot.Find("Berth pillow");
            cabin = new Bank("Cabin", .88f, game.boot, .024f);
            ramp = new Bank("Ramp", .98f, game.boot, .024f);
            grass = new Bank("Grass", 1.18f, game.gravel, .042f);
            gravel = new Bank("Gravel", 1.10f, game.gravel, .042f);
            soil = new Bank("Soil", 1.12f, game.gravel, .042f);
            mud = new Bank("Mud", 1.06f, game.gravel, .042f);
            rock = new Bank("Rock", 1.12f, game.gravel, .042f);
            snow = new Bank("Snow", 1.05f, game.gravel, .042f);
            shallow = new Bank("Shallow", 1.10f, game.gravel, .042f);
            loose = new Bank("ScuffLoose", .46f);
            blades = new Bank("ScuffGrass", .44f);
            hard = new Bank("ScuffHard", .30f);
            powder = new Bank("ScuffSnow", .38f);
            wet = new Bank("ScuffWet", .42f);
            suit = new Bank("Suit", .26f);
            AudioSource Voice()
            {
                var voice = game.gameObject.AddComponent<AudioSource>();
                voice.playOnAwake = false;
                return voice;
            }
            for (int i = 0; i < heels.Length; i++) heels[i] = Voice();
            for (int i = 0; i < scuffs.Length; i++) scuffs[i] = Voice();
            fabric = Voice();
        }

        Bank Surface(RaycastHit hit)
        {
            var support = hit.collider;
            if (!support) return null;
            var deck = support.transform;
            if (deck == berth || deck == pillow) return null;
            if (deck == steps || deck == toe || deck == sill || game.ObservedRamp is CargoRamp gate && deck.IsChildOf(gate.Root)) return ramp;
            // On a hull with a plan the treads hang on its moving bodies.
            if (game.ObservedHull.Plan != null && (support.name == "Steps" || support.name.StartsWith("Ramp ", System.StringComparison.Ordinal))) return ramp;
            if (deck.IsChildOf(ship)) return cabin;
            // Homes have the ship's deck plate. A shelter floor is soft.
            if (support.name == "Home shell") return game.Home.Fabric(hit) ? soil : cabin;
            // Freight decks, cases and the trike are plate. A log is not.
            if (!GroundBed.Terrain(support)) return support.TryGetComponent<FloraTrunk>(out _) ? soil : ramp;
            return GroundBed.Read(game, hit).Surface switch
            {
                GroundBed.Kind.Shallow => shallow,
                GroundBed.Kind.Snow => snow,
                GroundBed.Kind.Grass => grass,
                GroundBed.Kind.Rock or GroundBed.Kind.Scree => rock,
                GroundBed.Kind.Mud => mud,
                GroundBed.Kind.Gravel => gravel,
                _ => soil
            };
        }

        Bank Drag(Bank heel) => heel == grass ? blades : heel == snow ? powder : heel == mud || heel == shallow ? wet :
            heel == soil || heel == gravel ? loose :
            // A clean sole rolls off plate without dragging grit across it.
            heel == rock ? hard : null;

        public AudioClip Play(RaycastHit hit, bool left, float impact, float water = 0)
        {
            if (game.Halted || AudioListener.pause || game.Lost || game.Settings.steps <= 0 || game.Settings.volume <= 0)
                return null;
            var bank = Surface(hit);
            if (bank == null) return null;
            // Knees and hips push slower, heavier water than ankles do. With
            // the dome under, only the sole reaches the ear, through the suit.
            float deep = Mathf.InverseLerp(.15f,1.1f,water), sunk = Mathf.InverseLerp(1.45f,1.65f,water);
            if (water > .03f) bank = sunk > .5f ? mud : shallow;
            OnDeck = bank == cabin;
            var clip = bank.Draw(random);
            if (!clip) return null;
            // The impact already follows the pace. A lighter world unloads the
            // boot, which takes the bottom out of the heel before the edge.
            float weight = Mathf.Clamp(Mathf.Sqrt(Orbit.GravityAt(game.Altitude) / 1.8f), .7f, 1.15f);
            float pace = Mathf.InverseLerp(.31f, .47f, impact), cues = game.Settings.steps;
            var voice = heels[next];
            next = (next + 1) % heels.Length;
            float side = left ? -.12f : .12f;
            voice.pitch = (left ? .99f : 1.01f) + .034f * ((float)random.NextDouble() - .5f) + .10f * (1 - weight)
                - .30f * deep - .14f * sunk;
            voice.panStereo = side;
            // Thousands of steps in an evening. They sit under the wind, not over it.
            float quiet = bank == cabin || bank == ramp ? 1 : .42f;
            voice.volume = bank.gain * impact * weight * cues * quiet * (1 - .72f * sunk);
            voice.clip = clip;
            voice.timeSamples = bank.lead;
            voice.Play();
            // A walker rolls off the toe. A runner drags it sooner and harder.
            var toe = scuffs[drag];
            drag = (drag + 1) % scuffs.Length;
            var grit = sunk > 0 ? null : Drag(bank);
            if (grit != null) Follow(toe, grit, side, (.55f + .75f * pace) * cues * quiet, Mathf.Lerp(.13f, .07f, pace));
            // The rustle is as close to the ear outdoors as on deck, and no more welcome.
            Follow(fabric, suit, -side, (.6f + .6f * pace) * DeckRustle * cues, .02f);
            return clip;
        }

        void Follow(AudioSource voice, Bank bank, float pan, float gain, float delay)
        {
            voice.clip = bank.Draw(random);
            if (!voice.clip) return;
            voice.pitch = .94f + .12f * (float)random.NextDouble();
            voice.panStereo = pan;
            // No two steps drag alike.
            voice.volume = bank.gain * gain * (.65f + .6f * (float)random.NextDouble());
            voice.PlayDelayed(delay);
        }

        public void Reset()
        {
            foreach (var voice in heels) voice.Stop();
            foreach (var voice in scuffs) voice.Stop();
            fabric.Stop();
        }
    }
}
