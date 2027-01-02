using UnityEngine;
using Tool = Heliopause.Inventory.Tool;

namespace Heliopause
{
    // A step is the heel, and on a run, a turn or a slope the drag of the toe a moment
    // later, well under it. Independent voices leave the previous boot's decay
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
        readonly Bank oil, bitumen, peel;
        readonly Bank loose, blades, hard, powder, wet;
        readonly System.Random random = new();
        // At the fastest sideways run a boot lands every 200 ms, and each heel
        // has 600 ms to ring before its voice returns.
        readonly AudioSource[] heels = new AudioSource[3], scuffs = new AudioSource[2];
        // Without air a step comes up through the suit alone.
        readonly AudioLowPassFilter suit;
        int next, drag;
        float facing;
        Bank lastBank;
        double lastContact;
        int repeats;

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
            // Match the meadow at the heel. The rim sits 3 dB below it,
            // the short release 8 dB down even at a walk.
            oil = new Bank("Oil", .36f);
            bitumen = new Bank("Bitumen", .36f);
            peel = new Bank("ScuffOil", .32f);
            // What brings each drag eight decibels under the heel it belongs to.
            loose = new Bank("ScuffLoose", .20f);
            blades = new Bank("ScuffGrass", .11f);
            hard = new Bank("ScuffHard", .14f);
            powder = new Bank("ScuffSnow", .24f);
            wet = new Bank("ScuffWet", .40f);
            var boots = new GameObject("Boots");
            boots.transform.SetParent(game.transform, false);
            AudioSource Voice()
            {
                var voice = boots.AddComponent<AudioSource>();
                voice.playOnAwake = false;
                voice.priority = 40;
                return voice;
            }
            for (int i = 0; i < heels.Length; i++) heels[i] = Voice();
            for (int i = 0; i < scuffs.Length; i++) scuffs[i] = Voice();
            hand = Voice();
            contact = Voice();
            suit = boots.AddComponent<AudioLowPassFilter>();
            suit.enabled = false;
        }

        // A stack lands as one object. Use the same floor as the boots and keep
        // the contact below a walking heel.
        readonly AudioSource hand, contact;
        readonly Takes metal = new("Flight/CellLatch", 2), glass = new("Outdoors/OreRing", 3);
        readonly Takes cloth = new("Suit/Fabric", 3), stone = new("Outdoors/BitRock", 3);
        readonly Takes stow = new("Suit/OrePack", 3);
        readonly AudioClip plant = Resources.Load<AudioClip>("Sedge/SedgeSet");
        int dropFrame = -1, takeFrame = -1;

        bool HandsAudible => !game.Halted && !AudioListener.pause && !game.Lost &&
            game.Settings.steps > 0 && game.Settings.volume > 0;

        internal void Drop(Tool item, RaycastHit hit)
        {
            if (!HandsAudible || dropFrame == Time.frameCount) return;
            dropFrame = Time.frameCount;
            var floor = Surface(hit);
            if (floor == null) return;
            bool plate = floor == cabin || floor == ramp;
            bool hardFloor = plate || floor == rock;
            float air = game.Outside ? Squall.DensityAt(game.Altitude) : game.damage.Pressure / 101.3f;
            float gain = game.Settings.steps * Hearing.Level(air);
            if (gain <= 0) return;
            float pan = Mathf.Clamp(game.transform.InverseTransformPoint(hit.point).x, -.65f, .65f);
            var (clip, level, pitch) = item switch
            {
                Tool.Glass or Tool.Monocular or Tool.Lamp => (glass.Next(), .23f, 1.52f),
                Tool.CabinSuit or Tool.FieldSuit or Tool.ColdSuit or Tool.Strap or Tool.Thread or
                    Tool.CoatedThread or Tool.PaneSkin => (cloth.Next(), .11f, 1.24f),
                Tool.Ore or Tool.Carbon or Tool.LeafturnerShell => (stone.Next(), .14f, .92f),
                Tool.Cuttings or Tool.Hay or Tool.Compost or Tool.Dung or Tool.Cellarbread or
                    Tool.Keepnut => (plant, .12f, 1.08f),
                _ => (metal.Next(), .18f, .96f)
            };
            hand.panStereo = contact.panStereo = pan;
            hand.pitch = pitch;
            if (clip) hand.PlayOneShot(clip, gain * level * (hardFloor ? 1 : .72f));
            contact.pitch = 1.32f;
            var landing = floor.Draw(random);
            if (landing) contact.PlayOneShot(landing, gain * floor.gain * (plate ? .13f : .085f));
        }

        internal void PickUp()
        {
            if (!HandsAudible || takeFrame == Time.frameCount) return;
            takeFrame = Time.frameCount;
            var clip = stow.Next();
            hand.panStereo = .1f;
            hand.pitch = 1.13f;
            if (clip) hand.PlayOneShot(clip, game.Settings.steps * .18f);
        }

        Bank Surface(RaycastHit hit)
        {
            if (rung) return ramp;
            var support = hit.collider;
            if (!support) return null;
            if (support.gameObject.layer==Sightlines.Sea) return snow;
            var deck = support.transform;
            if (deck == berth || deck == pillow) return null;
            if (deck == steps || deck == toe || deck == sill) return ramp;
            // On a hull with a plan the treads hang on its moving bodies.
            if (game.ObservedHull.Plan != null && (support.name == "Steps" || support.name.StartsWith("Ramp ", System.StringComparison.Ordinal))) return ramp;
            if (deck.IsChildOf(ship)) return cabin;
            // Both shelter and home floors carry the boot on a built deck.
            if (support.name == "Home shell") return cabin;
            // Freight decks, cases and the trike are plate. A log is not.
            if (!GroundBed.Terrain(support)) return support.TryGetComponent<FloraTrunk>(out _) || support.name==FloraField.CushionName ? soil : ramp;
            return Ground(hit, GroundBed.Read(game, hit).Surface);
        }

        Bank Ground(RaycastHit hit, GroundBed.Kind surface)
        {
            // Only the outer apron stays damp as the vent drains.
            // Exposed ground inside it is dry again.
            var seep = Seep;
            if (seep.w > 0 && hit.collider.name != "Fractured basalt")
            {
                var p = game.Rotation * hit.point;
                var q = new Vector2(p.x - seep.x, p.z - seep.y);
                float up = (game.Rotation * hit.normal).y;
                if (q.sqrMagnitude < SeepRadius * SeepRadius && up > .58f)
                {
                    float d = Drilling.Film(q);
                    if (d < seep.z && up > .78f) return oil;
                    if (d >= 3 && d < Drilling.Apron) return bitumen;
                }
            }
            bool open = surface is not (GroundBed.Kind.Shallow or GroundBed.Kind.Snow) && hit.collider.name != "Fractured basalt";
            // An open cut keeps the old terrain paint. Read the layer just
            // inside the new floor, as GroundBed does for a roofed cut.
            if (open)
            {
                var point = game.Rotation * hit.point;
                double east = game.Latitude * OceanWorld.Radius + point.x, north = game.SurfaceAngle * OceanWorld.Radius + point.z;
                if (GroundLedger.Disturbed(east, north) && GroundLedger.TryField(east, north, out var field))
                {
                    float height = game.Local.Position.y + point.y;
                    var layer = field.At(east, north);
                    return height < layer.head && !field.Evaluate(east, height - .05f, north, layer).spoil ? rock : soil;
                }
            }
            game.weather.TryGetComponent<FloraField>(out var flora);
            // Leaves of a mat also cover ground that is painted bare.
            if (open && surface is not (GroundBed.Kind.Rock or GroundBed.Kind.Scree or GroundBed.Kind.Mud) && flora && flora.MatAtBoot(hit.point)) return grass;
            return surface switch
            {
                GroundBed.Kind.Shallow => shallow,
                GroundBed.Kind.Snow => snow,
                // The terrain tint extends through bare gaps between tufts.
                GroundBed.Kind.Grass => flora && flora.GrassAtBoot(hit.point) ? grass : soil,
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

        int sticky;
        float Release(Bank bank, ref int remaining)
        {
            if (bank == oil)
            {
                remaining = 3;
                return 1;
            }
            if (bank == shallow || rung) remaining = 0;
            return remaining > 0 ? .22f * remaining-- : 0;
        }

        // A boot that finds a rung.
        bool rung;
        internal void Rung(bool left, float impact)
        {
            rung = true;
            Play(default, left, impact);
            rung = false;
        }

        public AudioClip Play(RaycastHit hit, bool left, float impact, float water = 0, float load = 0)
        {
            if (game.Halted || AudioListener.pause || game.Lost || game.Settings.steps <= 0 || game.Settings.volume <= 0)
                return null;
            var bank = Surface(hit);
            if (bank == null) return null;
            // Knees and hips push slower, heavier water than ankles do. With
            // the dome under, only the sole reaches the ear, through the suit.
            float deep = Mathf.InverseLerp(.15f,1.1f,water), sunk = Mathf.InverseLerp(1.45f,1.65f,water);
            if (water > .03f)
            {
                bank = sunk > .5f ? mud : shallow;
                sticky = 0;
            }
            float residue = Release(bank, ref sticky);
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
                - .30f * deep - .14f * sunk - .13f * load;
            voice.panStereo = side;
            // Thousands of steps in an evening. The open ground is soft, and still the
            // heel is what one hears of it.
            bool indoors = bank == cabin || bank == ramp;
            float loud = impact * weight * cues * (indoors ? 1 : .8f) * (1 - .72f * sunk);
            float air = game.Outside ? Squall.DensityAt(game.Altitude) : game.damage.Pressure / 101.3f;
            suit.enabled = air < .02f;
            suit.cutoffFrequency = 300;
            if (suit.enabled) loud *= .9f;
            // The first step on a new world stands alone.
            else if (GroundBed.Terrain(hit.collider) && game.sounds && game.sounds.Landfall())
            {
                lastBank = null;
                loud *= 1.6f;
            }
            // Let the heel and toe recede together by a quarter dB per repeat.
            double now = Time.unscaledTimeAsDouble;
            repeats = !rung && bank == lastBank && now - lastContact < 1 ? Mathf.Min(12, repeats + 1) : 0;
            lastBank = rung ? null : bank;
            lastContact = now;
            loud *= Mathf.Pow(10f, -.25f * repeats / 20f);
            // Bring out the contact in quiet stretches without crowding Landfall.
            if (game.sounds) loud *= 1 + .5f * game.sounds.Others;
            loud *= Outfits.Of(game.Outfit).Loud;
            // Lift only the heel. Leave the toe under the rain.
            var storm = indoors ? null : game.weather.StormSound;
            float dry = bank.gain * loud;
            loud *= storm?.HeelGain ?? 1;
            float heel = bank.gain * loud;
            if (game.Hull == ShipType.Swift && game.sounds && game.sounds.StepLift > 0 &&
                bank != ramp && sunk <= 0)
            {
                float bed = WeatherBed(bank);
                // A settled walk has about .30 gain against full rain (.29).
                // Grass has a softer attack. Leave room for the working beam
                // even when a pack hit halves its level.
                // Gravel, mud, snow and shallow water are recorded louder.
                float lift = bank == grass ? 14 : bank == gravel || bank == mud || bank == snow || bank == shallow ? 7 : 11;
                float ceiling = Mathf.Min(1, 1.6f * cues * game.sounds.GripLevel);
                float contact = Mathf.Min(ceiling, dry * lift * bed) * (storm?.ThunderGain ?? 1);
                heel = Mathf.Lerp(heel, Mathf.Max(heel, contact), game.sounds.StepLift);
            }
            voice.volume = heel;
            voice.clip = clip;
            voice.timeSamples = bank.lead;
            voice.Play();
            float yaw = game.transform.eulerAngles.y, turned = Mathf.Abs(Mathf.DeltaAngle(facing, yaw));
            facing = yaw;
            // A walker rolls off the toe. A runner drags it, sooner and harder.
            var grit = sunk > 0 || suit.enabled ? null : residue > 0 ? peel :
                pace < .55f && turned < 35 && hit.normal.y > .9f ? null : Drag(bank);
            float dragGain = 1 - (storm?.OnFoot ?? 0);
            if (grit == peel) dragGain *= residue;
            if (grit == null || dragGain <= 0) return clip;
            var toe = scuffs[drag];
            drag = (drag + 1) % scuffs.Length;
            Follow(toe, grit, side, loud * dragGain, Mathf.Lerp(.13f, .07f, pace));
            return clip;
        }

        float WeatherBed(Bank bank)
        {
            var weather = game.weather;
            var storm = weather.StormSound;
            if (storm == null) return 0;
            // Air is 6 dB quieter than Rain. A closed visor replaces the wash
            // with helmet drops, a sealed cabin hears rain through its skin.
            float bed = Mathf.Max(.5f * storm.Wind.volume, storm.Rain.volume);
            if (bank == cabin && !game.Outside)
                return Mathf.Max(bed, game.sounds.Rooms?.RainAt(game.eyes.transform.position) ?? 0);
            return Mathf.Max(bed, weather.Surroundings?.HelmetRain ?? 0);
        }

        void Follow(AudioSource voice, Bank bank, float pan, float gain, float delay)
        {
            voice.clip = bank.Draw(random);
            if (!voice.clip) return;
            voice.pitch = .94f + .12f * (float)random.NextDouble();
            voice.panStereo = pan;
            // No two steps drag alike.
            voice.volume = bank.gain * gain * (bank == peel ? 1 : .65f + .6f * (float)random.NextDouble());
            voice.PlayDelayed(delay);
        }

        readonly System.Collections.Generic.Dictionary<int, int> soles = new();

        internal void Forget(int peer) => soles.Remove(peer);

        const float Earshot = 10, SeepRadius = 6;
        Vector4 Seep => game.Drill.Seep(OceanWorld.World, game.Latitude * OceanWorld.Radius, game.SurfaceAngle * OceanWorld.Radius);

        // When the print budget is spent, only fit a sole that might still sound.
        // Allow for the ray moving the reported strike onto the local ground.
        internal bool MayHear(int peer, Vector3 sole, float reach)
        {
            if (Vector3.Distance(game.eyes.transform.position, sole) >= Earshot + reach) return false;
            if (soles.ContainsKey(peer)) return true;
            var seep = Seep;
            var p = game.Rotation * sole;
            return seep.w > 0 && new Vector2(p.x - seep.x, p.z - seep.y).magnitude < SeepRadius + reach;
        }

        // A received strike has already been fitted to a local terrain triangle.
        // Keep other pilots outside the listener's suit and off their voice pool.
        internal void Nearby(int peer, RaycastHit hit, bool running, GroundBed.Kind surface)
        {
            float range = Vector3.Distance(game.eyes.transform.position, hit.point);
            if (range >= Earshot || !game.Outside || game.Halted || AudioListener.pause || game.Lost ||
                game.Settings.steps <= 0 || game.Settings.volume <= 0)
            {
                Forget(peer);
                return;
            }
            var bank = Ground(hit, surface);
            soles.TryGetValue(peer, out int remaining);
            float residue = Release(bank, ref remaining);
            if (remaining > 0) soles[peer] = remaining;
            else Forget(peer);
            if (residue == 0 && bank != bitumen) return;
            float air = Mathf.Sqrt(Mathf.Clamp01(Squall.DensityAt(game.Altitude)));
            float gain = (running ? .23f : .16f) * game.Settings.steps * air * Mathf.InverseLerp(Earshot, 6, range);
            if (gain <= 0 || !game.sounds) return;
            gain /= Mathf.Max(1, range);
            game.sounds.Nearby.Offer(game, CrewVoices.Kind.Boot, this, hit.point, bank.Draw(random),
                gain * bank.gain, toe: residue > 0 ? peel.Draw(random) : null,
                toeGain: gain * residue * peel.gain, delay: running ? .07f : .13f);
        }

        public void Reset()
        {
            sticky = 0;
            soles.Clear();
            hand.Stop();
            contact.Stop();
            lastBank = null;
            foreach (var voice in heels) voice.Stop();
            foreach (var voice in scuffs) voice.Stop();
        }
    }
}
