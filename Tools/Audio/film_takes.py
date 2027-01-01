"""Generate the original hp-cdx8q film takes. Raw audio stays in Build."""
from concurrent.futures import ThreadPoolExecutor
from generate import ROOT, key, post, request

folder = ROOT / 'Build/film'
scores = {
    'A': ('orchestra and industrial machines, D minor, cosmic awe, enormous brass and acoustic war drums',
          'lone bowed glass harmonic over distant low strings',
          'machine pistons lock into a sixteenth note ostinato, rolling timpani crescendo',
          'thunderous low brass fanfare answered by strings, pounding taiko on every beat, relentless machine pulse',
          'soaring wordless open vowel choir doubles the brass theme, massed drums, octave horns and rapid strings'),
    'B': ('dirty analog electro, F minor, gritty saturated synths, muscular distorted dance production',
          'lonely drifting tape synth glints in deep space, hint at a hook',
          'resonant filter opens, rising voltage and accelerating snare roll',
          'huge punchy four on floor kick, snarling syncopated analog bass, catchy bright four note lead hook with a wide leap repeats every two bars',
          'hook returns doubled in octaves, screaming supersaws, thicker fuzz bass and explosive breakbeats over pumping kick')
}
effects = {
    'breath': (3, 'One intimate human breath inside a sealed space helmet, single slow tense inhale then soft release through a close suit microphone, dry isolated foley, no words or background'),
    'hit': (6, 'Single massive cinematic impact at the very start, steel slam fused with deep descending sub boom, long cavernous ringing decay to nothing, no further impacts'),
    'rise': (4, 'Four second smooth cinematic riser, turbine whine ascending from deep rumble to intense bright rushing air crescendo right to the end, no impact'),
    'engine': (5, 'Spaceship engine ignition once, contactor clunks, electric turbine spools upward into powerful throaty rocket combustion rumble, heard through hull, isolated')
}


def plan(name):
    style, intro, build, drive, finale = scores[name]
    sections = [
        ('Void', 14, 'very quiet, spacious, beatless, ' + intro),
        ('Fuse', 6, build + ', short intake of silence before drop'),
        ('Drop', 24, 'immediate full force downbeat, ' + drive),
        ('Vacuum', 10, 'abrupt stop, near silence, faint lingering reverb only, no rhythm'),
        ('Return', 16, 'instant even louder reprise, ' + finale),
        ('End', 6, 'one huge final tonic stab on first beat, only long reverb decay into silence')
    ]
    return dict(positive_global_styles=['cinematic space action trailer', style, '120 bpm 4/4', 'instrumental'],
                negative_global_styles=['speech', 'lyrics', 'rap'],
                sections=[dict(section_name=s, duration_ms=t*1000, positive_local_styles=[p],
                               negative_local_styles=[], lines=[]) for s,t,p in sections])


def render(job):
    name, i = job
    path = folder / f'{name}{i}.mp3'
    if path.exists():
        return
    if name == 'choir':
        args = request(dict(file='Resources/Music/Choir', seconds=17, prompt=(
            'Isolated massive symphonic choir, only voices, wordless sustained open ah vowel in octaves '
            'on one continuous D natural pedal note, solemn slowly swelling to fortissimo, no words, '
            'no accompaniment, no percussion')))
    elif name in scores:
        args = 'music?output_format=mp3_44100_192', dict(composition_plan=plan(name), model_id='music_v1',
                                                       respect_sections_durations=True)
    else:
        seconds, prompt = effects[name]
        args = request(dict(file=name, seconds=seconds, prompt=prompt))
    data, _ = post(*args, key())
    path.write_bytes(data)
    print(path.name, len(data), flush=True)


if __name__ == '__main__':
    folder.mkdir(parents=True, exist_ok=True)
    with ThreadPoolExecutor(2) as pool:
        list(pool.map(render, [('choir', 0)] + [(n, i) for i in range(3) for n in [*scores, *effects]]))
