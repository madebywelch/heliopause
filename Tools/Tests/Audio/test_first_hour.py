"""Offline First iron to Copper by air check. Run with python3."""
from array import array
from math import log10
from pathlib import Path
import re
import sys
import unittest
import wave

GAME = Path(__file__).resolve().parents[3] / "Assets/Heliopause"
AUDIO = GAME / "Audio"


def source(name):
    return (GAME / "Runtime" / (name + ".cs")).read_text()


def loudest_tenth(path):
    """Max 100 ms RMS, including quiet padding for a shorter contact."""
    with wave.open(str(path)) as clip:
        assert clip.getsampwidth() == 2
        samples = array("h", clip.readframes(clip.getnframes()))
        if sys.byteorder != "little":
            samples.byteswap()
        width = clip.getframerate() // 10 * clip.getnchannels()
    total = peak = sum(x*x for x in samples[:width])
    for old, new in zip(samples, samples[width:]):
        total += new*new - old*old
        peak = max(total, peak)
    return 10 * log10(peak / width / 32768**2)


class FirstHour(unittest.TestCase):
    def test_suit_audio(self):
        # Follow the same outfit and intermediate undressed state as the visible glass.
        self.assertIn("Hull==ShipType.Swift ? Outfit.Clothes", source("Expedition"))
        self.assertIn("Suited(Outfit outfit) => outfit is Outfit.Cabin or Outfit.Field or Outfit.Cold;", source("Outfit"))
        self.assertIn("Worn=bare?0:hinge.Shut", source("Visor"))
        hearing = source("Hearing")
        self.assertIn("Outfits.Suited(game.Outfit) && !PilotBody.Undressed", hearing)
        self.assertIn("game.Outside && !game.Exterior && Suited(game) ? game.Visor.Worn : 0", hearing)
        for name in ("OreAudio", "TripodVoices", "HoarbroomVoice"):
            self.assertIn("density,Hearing.Helmet(game)", source(name), name)

        sky = source("Soundscape")
        self.assertLess(sky.index("here.Helmet=Hearing.Helmet(game)"), sky.index("if((scan-=dt)<=0)"))
        self.assertIn("if(here.Helmet==0) target[(int)Layer.Helmet]=0", sky)
        self.assertIn("visor = Helmet==0 ? 0", source("StormAudio"))
        self.assertIn("if(Hearing.Suited(game) && !game.Breathless) Suit.Breathe", source("VesselAudio"))
        suit = source("SuitVoice")
        for rule in ("bool bare=!Hearing.Suited(game)", "bool worn=!bare && present",
                     "hiss=Mathf.Lerp(hiss,worn?", "bool exposure=!bare && Elements.Loses",
                     "bool low=!bare && game.AirWarning", "if(!bare) Fabric(dt)",
                     "if(!Hearing.Suited(game) || game.Visor.Worn<=0", "Exposure(bare && present,dt)"):
            self.assertIn(rule, suit)

    def test_crowd_steps(self):
        # Eight soft prints may arrive before a nearer sticky boot in the same frame.
        prints = source("Footprints")
        self.assertRegex(prints, r"land.allowance<1 &&\s+game.Feet\?\.boots.MayHear\(peer,sole,reach\)!=true")
        contact = prints.split("bool soundOnly=remote && allowance<1;", 1)[1]
        heard, drawn = contact.split("if(soundOnly) return 0;", 1)
        self.assertIn("boots.Nearby(peer,hit,running,bed.Surface)", heard)
        self.assertIn("allowance--", drawn)
        boots = source("Footfalls")
        eligible = boots.split("internal bool MayHear", 1)[1].split("internal void Nearby", 1)[0]
        for rule in ("Earshot + reach", "soles.ContainsKey(peer)", "SeepRadius + reach"):
            self.assertIn(rule, eligible)
        self.assertIn("Nearby.Offer(game, CrewVoices.Kind.Boot", boots)

    def test_contacts(self):
        # Same reference as MinuteViews.Fall inside the near distance.
        vessel = source("VesselAudio")
        home = source("HomeField")
        maker = source("MakerSound")
        cable = source("HomeYard")

        def gain(code, pattern):
            match = re.search(pattern, code)
            self.assertIsNotNone(match, pattern)
            return float(match[1])

        answer = gain(vessel, r"const float Answer=([.\d]+)f")

        def takes(stem, scale, count=3, folder="Ship", first=False):
            levels = []
            for i in range(1, count+1):
                base = AUDIO / "Resources" / folder
                name = stem if count == 1 else stem + str(i)
                if first and i == 1:
                    base, name = AUDIO, stem
                levels.append(loudest_tenth(base / (name + ".wav")) + 20*log10(.85*scale))
            if __name__ == "__main__":
                print(stem, round(.85*scale, 4), [round(x, 1) for x in levels])
            return levels

        def neighbours(name, *groups):
            levels = sum(groups, [])
            self.assertLessEqual(max(levels)-min(levels), 6, (name, levels))

        neighbours("Swift hatch", takes("HatchOpen", answer, first=True),
                   takes("HatchClose", gain(vessel, r"door.clip==hatchClose\?([.\d]+)f"), first=True))
        door = gain(home, r"gain=game.Settings.cabin\*([.\d]+)f")
        neighbours("shelter door", *(takes("Shelter"+name, door, 1) for name in ("Rail", "Drive", "Catch")))
        neighbours("cable and switches",
                   takes("TripodRelease", gain(cable, r"CableAsk.Take=>([.\d]+)f"), 1, "Outdoors"),
                   takes("TripodPlug", gain(cable, r"CableAsk.Connect=>([.\d]+)f"), 1, "Outdoors"),
                   takes("Relay", answer, first=True), takes("Release", answer, first=True))
        neighbours("handling", takes("CargoLatch", answer), takes("CargoSet", answer),
                   takes("OreLanding", gain(vessel, r"pack.Strike\(packHit,([.\d]+)f"), 1, "Suit"))
        neighbours("gear", takes("GearUp", answer, 1, "Flight"),
                   takes("GearLatch", answer*gain(vessel, r"carriage.Strike\(latches.Next\(\),([.\d]+)f")))
        neighbours("first pour, drawer and repeated bars",
                   takes("FurnaceBar", gain(maker, r"rang\?([.\d]+)f"), 1),
                   takes("FurnacePour", gain(maker, r"poured\?[^:]+:([.\d]+)f"), 1),
                   takes("FurnaceBar", gain(maker, r"rang\?[^:]+:([.\d]+)f"), 1))

    def test_workshop_headroom(self):
        # The workshop bus adds 14 dB until the first steel. Unity pans a mono
        # take 3 dB down on each side. Sample peak, no overlap, .85 and .86 sliders.
        for stem, count, file, pattern in [
            ("Outdoors/ClawEarth", 1, "GroundStream", r"own==null\?([.\d]+)f:\.13f"),
            ("Ship/CargoSet", 3, "HomeField", r"setting.Next\(\),where,([.\d]+)f,3.6f"),
            ("Ship/CargoLatch", 3, "HomeField", r"latching.Next\(\),where,([.\d]+)f,3.6f"),
            ("Ship/FurnacePour", 1, "MakerSound", r"poured\?[^:]+:([.\d]+)f"),
            ("Ship/FurnaceBar", 1, "MakerSound", r"rang\?[^:]+:([.\d]+)f"),
            ("Suit/OreLanding", 1, "VesselAudio", r"pack.Strike\(packHit,([.\d]+)f"),
            ("Outdoors/TripodRelease", 1, "HomeYard", r"CableAsk.Take=>([.\d]+)f"),
        ]:
            gain = float(re.search(pattern, source(file))[1])
            for i in range(1, count+1):
                with wave.open(str(AUDIO / "Resources" / (stem + (str(i) if count > 1 else "") + ".wav"))) as clip:
                    samples = array("h", clip.readframes(clip.getnframes()))
                if sys.byteorder != "little":
                    samples.byteswap()
                peak = 20*log10(max(map(abs, samples))/32768*gain*.85*.86) + 14 - 3
                self.assertLessEqual(peak, -1, (stem, i))

    def test_generated_contacts(self):
        # Reference 100 ms RMS at unity from MakerSound.Struck and OreFlight.Knock.
        # A full-strength single lump should sit beside the box, as should the chime.
        for file, pattern, rms in [
            ("MakerSound", r"note.volume=([.\d]+)f", -10.7),
            ("OreBox", r"voice.Strike\(knocks.*?,([.\d]+)f\*game.Settings.steps", -18.3),
        ]:
            match = re.search(pattern, source(file))
            self.assertIsNotNone(match, file)
            level = rms + 20*log10(.85*float(match[1]))
            self.assertLessEqual(abs(level + 28.3), 6, file)

    def test_ore_sliders(self):
        # Warnings must never bring a muted cut or landing back through legacy cues.
        self.assertIn("float gain=game.Settings.steps*(game.sounds?game.sounds.Others:1)", source("OreAudio"))
        vessel = source("VesselAudio")
        self.assertIn("pack.Strike(packHit,.43f*game.Settings.steps*Others)", vessel)
        self.assertIn("voice.volume=game.Settings.warnings", vessel)

    def test_routes(self):
        # A bare PlayOneShot is invisible to the minutes trace.
        for file, calls in {
            "Expedition": ["sounds.Hatch(open)"],
            "HomeYard": ["CableAsk.Take=>pullOut", "CableAsk.Connect=>plugIn", "Cue(clip,where,gain,workshop:true)"],
            "HomeField": ["Cue(setting.Next(),where,.55f,3.6f,workshop:true)", "Cue(latching.Next(),where,.38f,3.6f,workshop:true)", "source.volume=1", "source.Strike("],
            "MakerSound": ["note.Strike(relay,VesselAudio.Answer)", "work.Play()", "note.Strike(chime)"],
            "MakerPrinter": ["Finish()"],
            "Inventory": ["LampClick("],
            "VesselAudio": ["claw.volume=1", "handling.volume=1", "GripSound((on?relays:released).Next())", "Cue(carriage,gearTurn", "Handle((secured?clamp:stow).Next())"],
            "LoadSlings": ["sounds.Cargo(false)", "game.Clamp(done>row.Clack)"],
            "OreBox": ["sounds.OreLanded()", "sounds.Cargo(false)", "voice.Strike(knocks"],
        }.items():
            for call in calls:
                self.assertIn(call, source(file), file + " lost " + call)


if __name__ == "__main__":
    unittest.main()
