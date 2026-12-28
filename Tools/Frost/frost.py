#!/usr/bin/env python3
"""Grows the ice that creeps over the visor and writes it as one strip.

    python3 Tools/Frost/frost.py Assets/Heliopause/Shore/Resources/VisorFrost.png

The strip runs once along the rim of the glass, left to right, and closes on
itself. Down is the rim, up is towards the middle of the view.
  red          when ice arrives here, from 0 at once to 1 at the very end
  green        how far it stands off the glass
  blue, alpha  which way its surface leans, .5 is level
Nothing is painted. Needles set out from the rim, throw out feathers to both
sides, and stop where another crystal has been before them.
"""
import heapq, math, random, struct, sys, zlib
import numpy as np

WIDE, HIGH = 4096, 512
LONGEST = 290                   # pixels, a needle never gets further into the view
rnd = random.Random(20261227)
came = np.full((HIGH, WIDE), np.inf, np.float32)
rise = np.zeros((HIGH, WIDE), np.float32)
owner = np.zeros((HIGH, WIDE), np.int32)


def stamp(x, y, w, t, who):
    r = int(w)+2
    x0, y0 = int(math.floor(x)), int(math.floor(y))
    ys = np.arange(max(0, y0-r), min(HIGH, y0+r+1))
    if len(ys) == 0:
        return
    xs = np.arange(x0-r, x0+r+1)
    d2 = (xs[None, :]-x)**2+(ys[:, None]-y)**2
    inside = d2 < (w+.5)**2
    grid = np.ix_(ys, xs % WIDE)
    was = came[grid]
    owner[grid] = np.where(inside & np.isinf(was), who, owner[grid])
    came[grid] = np.where(inside, np.minimum(was, t+np.sqrt(d2)*1.2), was)
    # A ridge with flat flanks, as a crystal has.
    ridge = np.clip(1-np.sqrt(d2)/(w+.5), 0, 1)*(w+.5)
    rise[grid] = np.maximum(rise[grid], np.where(inside, ridge, 0))


class Tip:
    __slots__ = "x y a bend left born age gen who root w side next".split()


def tip(x, y, a, length, t, gen, root, w, bend):
    o = Tip()
    tip.count += 1
    o.x, o.y, o.a, o.left, o.born, o.gen, o.root, o.w, o.bend = x, y, a, length, t, gen, root, w, bend
    o.age, o.who, o.side, o.next = 0, tip.count, rnd.choice((-1, 1)), rnd.uniform(5, 14)
    return o


tip.count = 0
queue, serial = [], 0


def push(t, o):
    global serial
    serial += 1
    heapq.heappush(queue, (t, serial, o))


# Needles start in fans, where a scratch or a grain of dust helped them. They
# sweep to one side as the glass curves, and no two fans are alike.
x = 0.
while x < WIDE:
    clump = .5+.5*math.sin(x*2*math.pi*7/WIDE+1)*math.sin(x*2*math.pi*3/WIDE)
    vigour = (.30+.70*rnd.random()**1.6)*(.55+.45*clump)
    sweep = rnd.gauss(0, .55)
    late = rnd.uniform(0, 80)*(1-.6*vigour)
    for _ in range(rnd.randint(2, 6)):
        lean = max(-1.35, min(1.35, sweep+rnd.gauss(0, .48)))
        # What leans over runs along the rim and gets no higher for it.
        length = LONGEST*vigour*rnd.uniform(.45, 1.15)*(1+.5*abs(math.sin(lean)))
        push(late+rnd.uniform(0, 30), tip(x+rnd.gauss(0, 7), -3, math.pi/2+lean, length, 0, 0, 0,
             rnd.uniform(2.0, 3.9)*(.6+.5*vigour), rnd.gauss(0, .0022)-.0016*math.copysign(1, lean)*rnd.random()))
    x += rnd.uniform(10, 46)

STEP = 1.5
while queue:
    t, _, o = heapq.heappop(queue)
    o.x += math.cos(o.a)*STEP
    o.y += math.sin(o.a)*STEP
    o.a += o.bend*STEP+rnd.gauss(0, .012 if o.gen else .008)
    o.age += STEP
    o.left -= STEP
    if o.left <= 0 or o.y >= HIGH-4 or o.y > LONGEST or o.y < -6:
        continue
    fx, fy = int(o.x+math.cos(o.a)*(o.w+2.5)) % WIDE, int(o.y+math.sin(o.a)*(o.w+2.5))
    if 0 <= fy < HIGH:
        there = owner[fy, fx]
        if there and there != o.who and not (there == o.root and o.age < 9):
            continue
    # Every crystal ends in a point.
    w = o.w*min(1, .25+o.left/(26 if o.gen else 70))
    stamp(o.x, o.y, max(.45, w), t, o.who)
    if o.gen < 2 and o.age >= o.next:
        o.next = o.age+(rnd.uniform(3.5, 7.5) if o.gen == 0 else rnd.uniform(4.5, 9))
        # Feathers: long near the foot, short near the tip, and longer on the
        # outside of a bend. Now and then one of them becomes a needle itself.
        side, o.side = o.side, -o.side
        great = o.gen == 0 and rnd.random() < .07
        reach = (.80 if great else .46 if o.gen == 0 else .42)*o.left*rnd.uniform(.35, 1.15)*(1.3 if side*o.bend < 0 else .8)+4
        turn = math.radians((34 if great else 46 if o.gen == 0 else 52)+rnd.gauss(0, 7))
        push(t+rnd.uniform(1, 10), tip(o.x, o.y, o.a+side*turn, reach if great else min(reach, 80), t, 0 if great else o.gen+1, o.who,
             o.w*(.8 if great else .64), -side*rnd.uniform(.001, .008)))
    push(t+STEP*(1 if o.gen == 0 else 1.35), o)

# Between the feathers a thin film closes later, needle by needle.
noise = np.random.default_rng(7)
grain = noise.random((HIGH, WIDE), np.float32)
cost = 2.6+2.4*grain
film = came.copy()
film[0] = np.minimum(film[0], 30)
for _ in range(70):
    for dy, dx, far in ((0, 1, 1), (0, -1, 1), (1, 0, 1), (-1, 0, 1), (1, 1, 1.41), (1, -1, 1.41), (-1, 1, 1.41), (-1, -1, 1.41)):
        s = np.roll(film, dx, 1)
        if dy == 1:
            s = np.vstack([np.full((1, WIDE), np.inf, np.float32), s[:-1]])
        elif dy == -1:
            s = np.vstack([s[1:], np.full((1, WIDE), np.inf, np.float32)])
        film = np.minimum(film, s+far*cost)
LAST = 1.12*LONGEST
arrive = np.clip(film/LAST, 0, 1)
ys = np.arange(HIGH, dtype=np.float32)[:, None]
arrive = np.where(ys > LONGEST+6, 1, arrive)
tall = rise


gx = (np.roll(tall, -1, 1)-np.roll(tall, 1, 1))*.5
gy = np.vstack([tall[1:], tall[-1:]])-np.vstack([tall[:1], tall[:-1]])
gy *= .5
rgba = np.stack([arrive, np.clip(tall/3.6, 0, 1), np.clip(.5-gx*.5, 0, 1), np.clip(.5-gy*.5, 0, 1)], -1)
rows = (rgba*255+.5).astype(np.uint8)[::-1]


def chunk(kind, data):
    return struct.pack(">I", len(data))+kind+data+struct.pack(">I", zlib.crc32(kind+data))


raw = b"".join(b"\0"+r.tobytes() for r in rows)
with open(sys.argv[1], "wb") as f:
    f.write(b"\x89PNG\r\n\x1a\n"+chunk(b"IHDR", struct.pack(">IIBBBBB", rows.shape[1], rows.shape[0], 8, 6, 0, 0, 0))+
            chunk(b"IDAT", zlib.compress(raw, 9))+chunk(b"IEND", b""))
print(tip.count, "crystals")
