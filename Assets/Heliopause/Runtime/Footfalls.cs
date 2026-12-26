using UnityEngine;
using UnityEngine.Rendering;

namespace Heliopause
{
    // Independent voices leave the previous boot's decay intact during
    // a run, a jump or a change of footing at the ramp lip.
    sealed class Footfalls
    {
        sealed class Bank
        {
            readonly AudioClip[] clips = new AudioClip[4];
            readonly int count;
            int remaining;
            public readonly float gain;
            public readonly int lead;

            static bool Ready(AudioClip clip) =>
                clip && (clip.loadState == AudioDataLoadState.Loaded || clip.LoadAudioData());

            public Bank(string name, float gain, AudioClip fallback, float trim)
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
        readonly Bank cabin, ramp, gravel, grass;
        readonly System.Random random = new();
        // At the fastest sideways run a boot lands every 200 ms. The longest
        // sample rings for under a second, including pitch variation.
        readonly AudioSource[] voices = new AudioSource[5];
        int next;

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
            for (int i = 0; i < voices.Length; i++)
            {
                voices[i] = game.gameObject.AddComponent<AudioSource>();
                voices[i].playOnAwake = false;
            }
        }

        Bank Surface(RaycastHit hit)
        {
            var support = hit.collider;
            if (!support) return null;
            var deck = support.transform;
            if (deck == berth || deck == pillow) return null;
            if (deck == steps || deck == toe || deck == sill || game.ObservedRamp is CargoRamp gate && deck.IsChildOf(gate.Root)) return ramp;
            if (deck.IsChildOf(ship)) return cabin;
            // Both the survey shelf and streamed islands bake Habitat.Cover
            // into TEXCOORD1. Use the painted triangle's interpolated grass
            // fraction and the same threshold as Habitat.Suitable(3). Exposed
            // rock colliders have no such channel.
            if (support is MeshCollider ground && ground.sharedMesh &&
                ground.sharedMesh.HasVertexAttribute(VertexAttribute.TexCoord1) && hit.textureCoord2.x > .19f)
                return grass;
            return gravel;
        }

        public AudioClip Play(RaycastHit hit, bool left, float impact)
        {
            if (game.Paused || AudioListener.pause || game.Lost || game.Settings.cues <= 0 || game.Settings.volume <= 0)
                return null;
            var bank = Surface(hit);
            if (bank == null) return null;
            var clip = bank.Draw(random);
            if (!clip) return null;
            var voice = voices[next];
            next = (next + 1) % voices.Length;
            voice.pitch = (left ? .99f : 1.01f) + .034f * ((float)random.NextDouble() - .5f);
            voice.panStereo = left ? -.12f : .12f;
            voice.volume = bank.gain * impact * game.Settings.cues;
            voice.clip = clip;
            voice.timeSamples = bank.lead;
            voice.Play();
            return clip;
        }

        public void Reset()
        {
            foreach (var voice in voices) voice.Stop();
        }
    }
}
