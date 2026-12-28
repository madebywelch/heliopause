"""KST1 in and out, and the wear map that goes beside it. Same layout as Kestrel/Game/export.py writes.

DRW1 holds four bytes for every vertex of every batch, in KST1 order: rubbed bare, heated, stained, sheltered. A stain up
to 115 is a streak that hangs from a joint, more is wet oil.
KestrelModel fills a four byte vertex stream with one batch number today, so three of those bytes are free.
"""
import gzip
import struct
import numpy as np
from finish import FINISH, NEAR, FAR, VERY_FAR, plain, row
from plan import DECK

FLIP = np.array([[1, 0, 0], [0, 0, 1], [0, 1, 0]], "f4")          # build frame to game frame, a mirror, so triangles turn over


def pack(ship, wear=None, refine=0.0, marks=False):
    """Merge a Ship into batches: (path, name, parent, finish) with unique vertices. marks adds vertices where hands and boots wear the paint."""
    outside, merge = getattr(ship, "outside", False), ship.merge
    remap = (dict(), NEAR if outside else dict(), FAR, VERY_FAR)[ship.k.lod]; soup = {}
    for (group, body, mat), parts in ship.k.out.items():
        m = mat
        while m in remap: m = remap[m]
        body = merge.get(body, body)
        if ship.k.lod == 1 and outside: m = plain(body, m)
        if ship.k.lod == 3:                              # past 400 m only the legs still move
            body = body if body.startswith("Leg") else ""; group = "Legs" if body else "Hull"
        elif ship.k.lod == 1 and outside: group = "Hull"     # one draw for every finish of everything that moves together
        elif ship.k.lod == 2 and not outside: group = group if group.startswith("Lamps") else "Inside"
        elif ship.k.lod == 2: group = ("Structure" if group in STRUCTURE else "Hull" if group in SHELL else group) if not body else group
        soup.setdefault((f"Dray/{group}", body or group, body, m), []).extend(parts)
    out = []
    for key in sorted(soup):
        P = np.concatenate([p for p, _ in soup[key]]).reshape(-1, 3, 3); N = np.concatenate([n for _, n in soup[key]]).reshape(-1, 3, 3)
        if refine and key[3] in REFINE:
            P, N = split(P, N, refine, near(wear.marks, key[2]) if marks else None)
        L = np.linalg.norm(N, axis=2, keepdims=True); N = N / np.maximum(L, 1e-9)
        a = np.linalg.norm(np.cross(P[:, 1] - P[:, 0], P[:, 2] - P[:, 0]), axis=1) > 1e-10
        P, N = P[a], N[a]
        v = np.concatenate([np.round(P.reshape(-1, 3), 5), np.round(N.reshape(-1, 3), 3)], 1).astype("<f4") + 0.0
        u, first, ix = np.unique(np.ascontiguousarray(v).view("V24").ravel(), return_index=True, return_inverse=True)
        order = np.argsort(first); rank = np.empty(len(order), int); rank[order] = np.arange(len(order))
        verts = u.view("<f4").reshape(-1, 6)[order]; ix = rank[ix.ravel()].reshape(-1, 3)
        ix = ix[(ix[:, 0] != ix[:, 1]) & (ix[:, 1] != ix[:, 2]) & (ix[:, 0] != ix[:, 2])]
        out.append((key, ship.k.pivots.get(key[2], (0, 0, 0)), verts, ix, wear(verts[:, :3], verts[:, 3:], key[2], key[3]) if wear else None))
    return out


STRUCTURE = {"Spine", "Fore frame", "Arms", "Winches", "Keel", "Sill", "Stern frame", "Crew door frame", "Service walk", "Cable tray"}
SHELL = {"Hold belly", "Hold skin", "Hold roof", "Shield", "Bumper", "Nacelles", "Pumps", "Chamber", "Reactor", "Radiators", "Bottles", "Pipes", "Stowage", "Marks", "Name", "Jets", "Structure"}
REFINE = {"chassis", "chassis2", "armour", "armour2", "slate", "slate2", "graphite", "orange", "tread", "teal", "bone", "cast", "steel", "hliner", "hrib", "deck", "grip", "hteal", "hoist", "cream", "sage", "trim", "lino", "oak", "bench", "board", "board2", "board3", "hide", "blanket"}


def near(marks, body):
    """How long an edge may be at a point: no longer than a worn patch can show on."""
    M = [(np.array(a), np.array(b), r) for kind, a, b, r, s, home in marks if home == body and kind != "run" and s >= .5 and r >= .07]
    def f(m, l):
        out = np.full(len(m), 99.0); w = l[:, None] * .5                 # an edge whose middle lies outside may still cross the patch
        for a, b, r in M:
            k = ((m > np.minimum(a, b) - r * 1.4 - w) & (m < np.maximum(a, b) + r * 1.4 + w)).all(1)
            if not k.any(): continue
            d = b - a; q = m[k]; t = np.clip((q - a) @ d / max(1e-9, d @ d), 0, 1); e = np.linalg.norm(q - a - np.outer(t, d), axis=1)
            out[k] = np.minimum(out[k], np.where(e < r * 1.4 + l[k] * .5, max(.085, r * .75), 99.0))
        return out
    return f if M else None


def split(P, N, limit, near=None):
    """Halve every edge longer than limit. Both sides of an edge decide alike, so no seam opens."""
    for _ in range(12):
        L = np.linalg.norm(P - np.roll(P, -1, 1), axis=2); E = L > limit     # edge i runs from corner i to i + 1
        if near: E |= L > near(((P + np.roll(P, -1, 1)) / 2).reshape(-1, 3), L.ravel()).reshape(L.shape)
        n = E.sum(1)
        if not n.any(): break
        outP, outN = [P[n == 0]], [N[n == 0]]
        for c in (1, 2, 3):
            m = n == c
            if not m.any(): continue
            p, q, e = P[m], N[m], E[m]
            if c < 3:                                                # turn the triangle so the odd edge comes first
                k = np.argmax(e, 1) if c == 1 else np.argmin(e, 1)
                r = (np.arange(3)[None] + k[:, None]) % 3
                i = np.arange(len(p))[:, None]
                p, q = p[i, r], q[i, r]
            a, b, d = p[:, 0], p[:, 1], p[:, 2]; na, nb, nd = q[:, 0], q[:, 1], q[:, 2]
            ab, bd, da = (a + b) / 2, (b + d) / 2, (d + a) / 2; nab, nbd, nda = (na + nb) / 2, (nb + nd) / 2, (nd + na) / 2
            T = {1: ((a, ab, d), (ab, b, d)), 2: ((a, b, bd), (a, bd, da), (da, bd, d)), 3: ((a, ab, da), (ab, b, bd), (da, bd, d), (ab, bd, da))}[c]
            M = {1: ((na, nab, nd), (nab, nb, nd)), 2: ((na, nb, nbd), (na, nbd, nda), (nda, nbd, nd)), 3: ((na, nab, nda), (nab, nb, nbd), (nda, nbd, nd), (nab, nbd, nda))}[c]
            for t, u in zip(T, M):
                outP.append(np.stack(t, 1)); outN.append(np.stack(u, 1))
        P, N = np.concatenate(outP), np.concatenate(outN)
    return P, N


def write(path, batches):
    used = sorted({b[0][3] for b in batches})
    with open(path, "wb") as raw, gzip.GzipFile(filename="", fileobj=raw, mode="wb", compresslevel=6, mtime=0) as f:
        num = lambda n: f.write(struct.pack("<i", n))
        def text(s):
            e = s.encode("utf8"); num(len(e)); f.write(e)
        f.write(b"KST1"); num(len(used))
        for k in used:
            text(FINISH[k]["name"]); f.write(struct.pack("<14f", *row(k)))
        num(len(batches))
        for (pathname, name, parent, mat), pivot, v, ix, _ in batches:
            for t in (pathname, name, parent, FINISH[mat]["name"]): text(t)
            f.write(struct.pack("<3f", pivot[0], (pivot[2] - DECK) if parent else 0.0, pivot[1]))
            w = np.concatenate([(v[:, :3] - (0, 0, DECK)) @ FLIP.T, v[:, 3:] @ FLIP.T], 1).astype("<f4")
            num(len(w)); num(ix.size); f.write(w.tobytes()); f.write(ix[:, ::-1].astype("<i4").tobytes())


def write_wear(path, batches):
    with open(path, "wb") as raw, gzip.GzipFile(filename="", fileobj=raw, mode="wb", compresslevel=6, mtime=0) as f:
        f.write(b"DRW1"); f.write(struct.pack("<i", len(batches)))
        for b in batches:
            f.write(struct.pack("<i", len(b[4]))); f.write(b[4].tobytes())


def read(path, wear=None):
    """Read as KestrelModel.Read does, with its limits, and hand back build frame meshes."""
    d = gzip.open(path).read(); p = 0
    def num(limit=None):
        nonlocal p
        n = struct.unpack_from("<i", d, p)[0]; p += 4
        if limit and not 0 < n <= limit: raise ValueError(f"Invalid geometry count {n}")
        return n
    def text():
        nonlocal p
        n = num(); assert 0 <= n <= 4096
        s = d[p:p + n].decode(); p += n; return s
    assert d[:4] == b"KST1"; p = 4
    fin, parts = {}, []
    for _ in range(num(1024)):
        n = text(); fin[n] = struct.unpack_from("<14f", d, p); p += 56
    for _ in range(num(4096)):
        key = text(), text(), text(), text(); piv = struct.unpack_from("<3f", d, p); p += 12
        assert key[3] in fin
        nv, ni = num(1000000), num(6000000); assert ni % 3 == 0
        v = np.frombuffer(d, "<f4", nv * 6, p).reshape(-1, 6); p += nv * 24
        ix = np.frombuffer(d, "<i4", ni, p).reshape(-1, 3); p += ni * 4
        assert ix.min() >= 0 and ix.max() < nv and np.isfinite(v).all()
        parts.append(dict(path=key[0], name=key[1], parent=key[2], finish=key[3], pivot=(piv[0], piv[2], piv[1] + DECK), v=v[:, :3] @ FLIP + (0, 0, DECK), n=v[:, 3:] @ FLIP, ix=ix[:, ::-1]))
    assert p == len(d), "trailing data"
    if wear:
        d = gzip.open(wear).read(); assert d[:4] == b"DRW1"; p = 8
        for q in parts:
            n = struct.unpack_from("<i", d, p)[0]; p += 4; assert n == len(q["v"])
            q["wear"] = np.frombuffer(d, "u1", n * 4, p).reshape(-1, 4); p += n * 4
        assert p == len(d)
    return fin, parts
