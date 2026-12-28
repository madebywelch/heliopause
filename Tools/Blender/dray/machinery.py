"""What moves the ship and what holds its loads: legs, engines, lift units, clamps, jets."""
from hardware import *


class Machinery(Fit):
    # ---------------------------------------------------------------- legs
    def legs(self):
        for i, L in enumerate(LEGS):
            self.leg(i, L)

    def leg(self, i, L):
        """Square outrigger. The tube retracts for flight, the piston inside it is the spring, the foot turns in a ball."""
        k, x, y, s, low, top, nm = self.k, L["x"], L["y"], L["s"], L["low"], L["top"], L["name"]
        ax, out = FOOT["ankle"], X * s
        tube = self.body(f"Leg tube {nm}", (x, y, 0), "slide", "", axis=(0, 0, 1), min=0, max=L["up"], role="retract")
        piston = self.body(f"Leg piston {nm}", (x, y, 0), "slide", tube, axis=(0, 0, 1), min=-FOOT["droop"], max=FOOT["bump"], role="spring")
        foot = self.body(f"Leg foot {nm}", (x, y, ax), "ball", piston, max=FOOT["tilt"], role="foot")
        # Outer box: four plates welded at the corners, collars where the load comes in
        with k.on(group="Gear", tier=3, r=.014):
            k.span(x - .30, x + .30, y - .30, y + .30, low + .02, top, "chassis")
        with k.on(group="Gear", tier=2, r=.010):
            for z, h in ((low + .07, .14), (low + .62, .10), (top - (.62 if L["fore"] else .10), .10)):
                k.box((x, y, z), (.70, .70, h), "chassis")
        with k.on(group="Gear", tier=0):
            for a in (-1, 1):
                for b in (-1, 1):
                    k.weld([(x + a * .300, y + b * .286, low + .70), (x + a * .300, y + b * .286, top - .08)], .009)
        for a, u in ((1, X), (-1, X), (1, Y), (-1, Y)):
            f = V((x, y, low + .07)) + u * a * .35; w = u.cross(Z)
            k.bolts([f + w * q + Z * b for q in (-.26, -.09, .09, .26) for b in (-.035, .035)], u * a, .016)
        with k.on(group="Gear", tier=1, r=.004):          # wear pads around the mouth
            for a in (-1, 1):
                k.span(x + a * .240, x + a * .275, y - .18, y + .18, low - .025, low + .05, "steel"); k.span(x - .18, x + .18, y + a * .240, y + a * .275, low - .025, low + .05, "steel")
            k.box((x + s * .302, y, low + .33), (.010, .34, .22), "slate2")
        k.text(f"L{corner(L)}", (x + s * .307, y, low + .33), Y * s, Z, .13, "mark", .002)
        # Inner tube with a bearing collar
        tt = low + (.62 if L["fore"] else .52)
        with k.on(group="Gear", body=tube, tier=3, r=.012):
            k.span(x - .225, x + .225, y - .225, y + .225, 1.00, tt, "cast")
        with k.on(group="Gear", body=tube, tier=2, r=.010):
            k.span(x - .275, x + .275, y - .275, y + .275, .98, 1.13, "graphite")
        with k.on(group="Gear", body=tube, tier=1, r=.005):
            k.lathe((x, y, .98), -Z, [(.160, 0), (.215, 0), (.205, .045), (.160, .050)], "cast", 28, True)
            for a in (-1, 1):
                k.span(x - .12, x + .12, y + a * .275, y + a * .375, 1.00, 1.10, "graphite")
                k.span(x - .150, x - .110, y + a * .226, y + a * .232, 1.20, tt - .1, "chrome"); k.span(x + .110, x + .150, y + a * .226, y + a * .232, 1.20, tt - .1, "chrome")
        with k.on(group="Gear", body=tube):
            k.bolts([(x + a, y + b, .985) for a in (-.23, .23) for b in (-.23, .23)], -Z, .016)
            for j in range(7):                              # how far the tube is out, readable from the ground
                k.rect((x + s * .2262, y - .075, 1.32 + .10 * j), Y * s, Z, .12 if j % 2 else .20, .014, "mark", .001)
            k.text("1.5", (x + s * .2262, y + .115, 1.52), Y * s, Z, .055, "mark", .001); k.text("2.0", (x + s * .2262, y + .115, 1.92), Y * s, Z, .055, "mark", .001)
        # Jacks either side pull the tube up
        for a in (-1, 1):
            yy = y + a * .425
            with k.on(group="Gear", tier=1, r=.005):
                k.cyl((x, yy, low - .06), (x, yy, low + 1.52 if L["fore"] else top + .02), .058, "graphite", 20); k.ring((x, yy, low - .03), Z, .070, .036, .07, "graphite", 20)
                for z in (low + .07, low + .62):
                    k.box((x, yy - a * .04, z), (.15, .11, .06), "graphite")
                k.tube([(x + s * .05, yy, low + .04), (x + s * .11, yy, low + .04), (x + s * .115, yy, low + 1.3), (x + s * .05, y + a * .31, low + 1.36)] if L["fore"] else [(x + s * .05, yy, low + .04), (x + s * .11, yy, low + .04), (x + s * .115, yy, top - .1), (x + s * .05, y + a * .31, top - .04)], .010, "steel", 8, bend=.05)
            with k.on(group="Gear", body=tube, tier=1, r=.004):
                k.cyl((x, yy, 1.05), (x, yy, low + (.45 if L["fore"] else .42)), .033, "chrome", 16)
                k.box((x, yy, 1.05), (.11, .11, .10), "cast"); k.cyl((x, yy, 1.10), (x, yy, 1.17), .048, "cast", 16)
        # Spring piston, torque links and ball
        with k.on(group="Gear", body=piston, tier=3, r=.006):              # to the last level, or the feet part from the legs
            k.cyl((x, y, .44 if k.lod < 3 else .08), (x, y, 1.52), .145, "chrome", 32)
        with k.on(group="Gear", body=piston, tier=1, r=.006):
            k.lathe((x, y, .355), Z, [(0, -.10), (.075, -.085), (.115, -.03), (.118, .03), (.10, .070), (.165, .085), (.180, .10), (.180, .17), (.150, .19), (0, .19)], "cast", 32)
        k.wear("oil", (x, y, .92), None, .22, .8, body=piston); k.wear("oil", (x, y, 1.0), None, .30, .55, body=tube)
        a, b, c = torque_links(0, 0)
        P = lambda q, w=0.0: V((x + s * q[0], y + w, q[1]))
        up = self.body(f"Leg link upper {nm}", P(a), "aim", tube, toward="", point=tuple(P(c)), role="link")
        lo = self.body(f"Leg link lower {nm}", P(b), "aim", piston, toward="", point=tuple(P(c)), role="link")
        for body, p, half, mat in ((up, a, .085, "graphite"), (lo, b, .050, "graphite")):
            d = (P(c) - P(p)).normalized(); q = Y.cross(d)
            with k.on(group="Gear", body=body, tier=1, r=.005):
                for e in (-1, 1):
                    w0, w1 = e * half, e * (half + .024)
                    poly = [(-.032, -.030), (-.032, .030), (.10, .045), (LINK["l"], .028), (LINK["l"] + .030, 0), (LINK["l"], -.028), (.10, -.045)]
                    k.loft([[P(p, w) + d * u + q * v for u, v in poly] for w in (w0, w1)], mat)
                k.box(P(p) + d * .17, (.022, 2 * half, .055), mat, basis(d.cross(Y), Y))
        with k.on(group="Gear", body=up):
            self.pin(P(c), Y, .017, .235)
        for body, p, half in ((tube, a, .070), (piston, b, .036)):
            with k.on(group="Gear", body=body, tier=1, r=.005):
                k.cyl(P(p, -.135 if half > .05 else -.085), P(p, .135 if half > .05 else .085), .020, "steel", 14)
                zc = p[1]
                if half > .05: k.box(P((p[0] - .04, zc - .03)), (.10, 2 * half, .09), "graphite")
                else: k.box(P((p[0] - .075, zc)), (.12, 2 * half, .075), "cast")
        # Foot: a cast spider on a wide tread plate, with a rubber sole that beds into stones
        R = FOOT["radius"]
        with k.on(group="Gear", body=foot, tier=3, r=.012):
            ring = lambda r, z: [(x + r * cos(q), y + r * sin(q), z) for q in [pi / 8 + j * pi / 4 for j in range(8)]]
            k.loft([ring(R - .03, .012), ring(R, .045), ring(R, .085), ring(R - .05, .105)], "cast")
        with k.on(group="Gear", body=foot, tier=2, r=.008):
            k.loft([ring(R - .06, 0), ring(R - .04, .014)], "rubber")
            k.lathe((x, y, .10), Z, [(0, .003), (.33, .003), (.31, .06), (.235, .13), (.215, .20), (.200, .225), (.138, .225), (.128, .16), (0, .13)], "graphite", 32)
            for j in range(8):
                q = j * pi / 4; d = V((cos(q), sin(q), 0)); w = Z.cross(d)
                k.loft([[V((x, y, 0)) + d * u + Z * v + w * e for u, v in ((.20, .10), (.72, .10), (.70, .135), (.24, .265))] for e in (-.020, .020)], "cast")
        with k.on(group="Gear", body=foot, tier=1, r=.006):
            for j in range(8):
                q = j * pi / 4
                k.box((x + .755 * cos(q), y + .755 * sin(q), .065), (.075, .34, .085), "graphite", Matrix.Rotation(q, 3, "Z"))
        with k.on(group="Gear", body=foot):
            k.bolts([V((x + .62 * cos(q), y + .62 * sin(q), .105)) for q in [pi / 8 + j * pi / 4 for j in range(8)]], Z, .020)
            k.bolts([V((x + .55 * cos(q + .22 * e), y + .55 * sin(q + .22 * e), .105)) for q in [j * pi / 4 for j in range(8)] for e in (-1, 1)], Z, .014)
        k.wear("cargo", (x, y, .02), None, R * .98, .45, body=foot); k.wear("oil", (x, y, .30), None, .34, .5, body=foot)
        with k.on(group="Gear", tier=1, r=.003): k.box((x - s * .10, y + (.35 if L["fore"] else -.38), low + (.98 if L["fore"] else 1.22)), (.05, .16 if L["fore"] else .20, .06), "graphite")
        k.wear("cargo", (x, y, low + .05), None, .42, .6)
        for a in (1, -1): self.run_off((x - .28, y + a * .30, low + .66), (x + .28, y + a * .30, low + .66), .5, .8); self.run_off((x + a * .30, y - .28, low + .66), (x + a * .30, y + .28, low + .66), .5, .8)
        self.lamp("work", (x - s * .10, y + (.42 if L["fore"] else -.50), low + (.98 if L["fore"] else 1.22)), (x - s * .3, y + (3.2 if L["fore"] else -3.2), 0), .045, power=2.5, cone=100, label=f"Leg {nm}")

    # ---------------------------------------------------------------- main engines
    def engines(self):
        for s in (1, -1):
            self.nacelle(s); self.pumps(s); self.chamber(s)

    def nacelle(self, s):
        k, h, cut = self.k, NAC["h"], NAC["cut"]
        cx, cz, rings = s * NAC["x"], NAC["z"], NAC["rings"]
        with k.on(group="Nacelles", tier=2, r=.010):
            for y in rings:
                o, i = octo(cx, cz, h - .015, cut), octo(cx, cz, h - .20, cut - .10)
                k.loft([[V((p[0], y - .075, p[1])) for p in o], [V((p[0], y + .075, p[1])) for p in o], [V((p[0], y + .075, p[1])) for p in i], [V((p[0], y - .075, p[1])) for p in i]], "chassis", False, True)
            k.lathe((cx, -6.5, cz), -Y, [(0, 0), (1.02, 0), (1.02, 4.12), (0, 4.12)], "graphite", 36)
        with k.on(group="Nacelles", tier=1, r=.006):
            for y in (rings[3], rings[4]):       # ring joints that a fitter could split
                for j in (1, 3, 5, 7):
                    p = octo(cx, cz, h - .10, cut - .05)[j]
                    k.box((p[0], y, p[1]), (.10, .20, .10), "chassis")
        sec, off = octo(cx, cz, h, cut), lambda d: octo(cx, cz, h + d, cut + .586 * d)          # off: the same section, grown by d on every face
        for i in range(8):
            p, q = sec[i], sec[(i + 1) % 8]; w = V((q[0] - p[0], 0, q[1] - p[1])); W = w.length; w = w / W; n = w.cross(Y); mid = V(((p[0] + q[0]) / 2, 0, (p[1] + q[1]) / 2))
            if n.dot(mid - V((cx, 0, cz))) < 0: n = -n
            side = i == (6 if s > 0 else 2); outer = i == (2 if s > 0 else 6); name = i in ((3, 1) if s > 0 else (5, 7))
            for j in range(3):
                y1, y2 = rings[j] - .010, rings[j + 1] + .010; L = y1 - y2; o = mid + Y * (y1 + y2) / 2; at = lambda u, v, c=0.0: o + Y * u + w * v + n * c
                if i == 0 and j == 0:                      # lift unit comes out here: plate split around it
                    with k.on(group="Nacelles", tier=2, r=.008):
                        for a, b in ((-.88, -.735), (.735, .88)):
                            k.span(cx + a, cx + b, y1, y2, cz - h - .05, cz - h + .005, "armour2")
                        k.span(cx - .735, cx + .735, y2 + .0, -7.70, cz - h - .05, cz - h + .005, "armour2") if y2 < -7.71 else None
                        k.span(cx - .735, cx + .735, -6.60, y1, cz - h - .05, cz - h + .005, "armour2") if y1 > -6.59 else None
                    continue
                if outer: self.gills(at, n, w, L, W); continue
                m = ("armour", "armour", "armour2")[(i + j * 2) % 3]; quad = [at(a * (L / 2 - .010), b * (W / 2 - .010)) for a, b in ((-1, -1), (1, -1), (1, 1), (-1, 1))]
                if normal(quad).dot(n) < 0: quad.reverse()
                with k.on(group="Nacelles", tier=3, r=.012): k.slab(quad, .055, m)
                k.bolts([at(a * (L / 2 - .07), b * W, .055) for a in (-1, -.6, -.2, .2, .6, 1) for b in (-.455, .455)] + [at(a * (L / 2 - .07), b * W, .055) for a in (-1, 1) for b in (-.23, 0, .23)], n, .013)
                self.dress(at, n, w, L, W, (i * 3 + j * 5 + (s > 0)) % 4 if not (name and j < 2) and not side else 3, m, s)
                if abs(n.z) < .9:                          # soot from the lift fans, rain from the joints above
                    t = 1 if w.z > 0 else -1; self.run_off(at(-L / 2, t * W * .46, .055), at(L / 2, t * W * .46, .055), W * .75, .9)
        with k.on(group="Nacelles", tier=1, r=.004):       # angles over the eight corners
            for i in range(8):
                p, q, u = [V((c[0], 0, c[1])) for c in (off(.030)[i], off(.030)[i - 1], off(.030)[(i + 1) % 8])]; d = (p - V((cx, 0, cz))).normalized()
                k.beam(p + Y * (rings[0] - .02), p + Y * (rings[3] + .02), .085, .036, "slate2", d)
        # Hoops of the frame lie outside the plates. Whatever holds this housing is bolted to them
        with k.on(group="Nacelles", tier=2, r=.008):
            a, b = off(.052), off(.088)
            for j in range(4):
                for i in range(8):
                    if i == 0 and j < 2: continue
                    e = (i + 1) % 8; k.loft([[V((c[0], y, c[1])) for c in (a[i], a[e], b[e], b[i])] for y in (rings[j] - .060, rings[j] + .060)], "chassis")
        for j in range(4):
            for i in range(8):
                if i == 0 and j < 2: continue
                p, q = off(.088)[i], off(.088)[(i + 1) % 8]; d = V((q[0] - p[0], 0, q[1] - p[1])).normalized(); n = d.cross(Y); m = V(((p[0] + q[0]) / 2 - cx, 0, (p[1] + q[1]) / 2 - cz)); n = n if n.dot(m) > 0 else -n
                k.bolts([V((p[0] + (q[0] - p[0]) * t, rings[j], p[1] + (q[1] - p[1]) * t)) for t in (.08, .36, .64, .92)], n, .014)
        k.wear("heat", (cx, rings[3] - .1, cz), None, 1.9, .55, body=""); k.wear("heat", (cx, -7.15, cz - h - .1), None, 1.05, .8, body="")
        # Blunt cap ahead of the pumps
        a, c = octo(cx, cz, h, cut), octo(cx, cz + .08, .78, .34)
        with k.on(group="Nacelles", tier=3, r=.012):
            for i in range(8):
                j = (i + 1) % 8
                quad = [V((a[i][0], -6.385, a[i][1])), V((a[j][0], -6.385, a[j][1])), V((c[j][0], -5.70, c[j][1])), V((c[i][0], -5.70, c[i][1]))]
                m = sum(quad, V()) / 4
                if normal(quad).dot(m - V((cx, -7, cz))) < 0: quad.reverse()
                k.slab([m + (v - m) * (1 - .011 / (v - m).length) for v in quad], .050, "armour2" if i % 3 == 1 else "armour")
            k.loft([[V((p[0], -5.76, p[1])) for p in c], [V((p[0], -5.655, p[1])) for p in c]], "graphite")
        with k.on(group="Nacelles", tier=1, r=0):          # the shell those eight plates are bolted to
            g = lambda P, d, y: [V((p[0] + (cx - p[0]) * d, y, p[1] + (cz - p[1]) * d)) for p in P]
            k.loft([g(a, -.005, -6.390), g(c, -.012, -5.72), g(c, .06, -5.72), g(a, .03, -6.390)], "graphite", False, True)
        for i in range(8):
            j = (i + 1) % 8; q = [V((a[i][0], -6.385, a[i][1])), V((a[j][0], -6.385, a[j][1])), V((c[j][0], -5.70, c[j][1])), V((c[i][0], -5.70, c[i][1]))]; n = normal(q); m = sum(q, V()) / 4; n = n if n.dot(m - V((cx, -7, cz))) > 0 else -n
            k.bolts([lerp(m, lerp(q[a_], q[(a_ + 1) % 4], t), .90) + n * .050 for a_ in range(4) for t in (.08, .5)], n, .012)
        self.louvre((cx, -5.655, cz + .08), -X, Z, 1.20, .86, 7, .05)
        k.bolts([(cx + a, -5.655, cz + .08 + b) for a in (-.68, .68) for b in (-.30, 0, .30)], Y, .015)
        # Thrust frames. The push goes from the ball through the ring frames and hoops into the spine.
        i0, face = s * (SPINE["half"] + SPINE["chord"] / 2 - .02), lambda d: cx - s * (h + d)
        for y, e in ((-6.50, rings[0]), (-9.90, rings[3]), (-11.60, rings[4])):
            c, t = (.053, .118) if y > -11 else (-.030, .050)
            with k.on(group="Nacelles", tier=2, r=.010):
                for z0, z1, w in ((4.92, 4.62, .22), (6.38, 5.62, .20)):
                    with k.on(tier=3): k.beam((i0, y, z0), (face(t - .02), e, z1), .20, w, "chassis")
                k.beam((i0, y, 5.05), (face(t - .02), e, 5.52), .10, .10, "chassis2" if y < -11 else "chassis", Y)
                k.span(face(c), face(t), e - .19, e + .19, 4.36, 5.88, "chassis") if y > -11 else [k.span(face(c), face(t), e - .19, e + .19, z - .20, z + .20, "chassis") for z in (4.62, 5.62)]       # foot plate on the hoop
            with k.on(group="Nacelles", tier=1, r=.005):
                for z in (4.92, 6.38):
                    k.box((i0 + s * .04, y, z), (.05, .42, .40), "chassis")
                for z in (4.62, 5.62):                     # gussets above and below every foot
                    for a in (-.085, .085):
                        for d in (1, -1): k.prism([(face(t - .004), z + d * .08), (face(t) - s * .15, z + d * .08), (face(t - .004), z + d * .19)], "y", e + a - .008, e + a + .008, "chassis")
            k.bolts([(i0 + s * .065, y + p, z + q) for z in (4.92, 6.38) for p in (-.16, .16) for q in (-.14, 0, .14)], X * s, .017)
            k.bolts([(face(t), e + p, z + q) for z in (4.62, 5.62) for p in (-.15, .15) for q in (-.15, 0, .15)], -X * s, .020)
        with k.on(group="Nacelles", tier=2, r=.008):
            for z0, z1 in ((5.02, 4.62), (6.28, 5.62)):
                k.beam((i0, -4.75 - .30, z0), (face(.10), -6.36, z1), .15, .15, "chassis")
        with k.on(group="Nacelles", tier=3, r=.008):
            # Longerons over the aft leg carry its load to both ring frames
            for e in (-.335, .335):
                x = s * (LEGS[3]["s"] * LEGS[3]["x"]) + e
                k.span(x - .035, x + .035, rings[3] - .06, rings[4] + .06, 3.47, 3.66, "chassis")
        with k.on(group="Nacelles", tier=2, r=.008):
            L = LEGS[3 if s > 0 else 2]
            k.beam((L["x"] - s * .31, L["y"], 2.72), (i0 - s * .08, -11.60, 4.74), .12, .16, "chassis2")
            k.box((L["x"] - s * .325, L["y"], 2.74), (.03, .30, .34), "chassis")
            k.beam((L["x"] - s * .05, L["y"] + .32, 2.86), (s * 2.62, HOLD[0] - .10, 3.86), .11, .14, "chassis")
            k.box((s * 2.62, HOLD[0] - .10, 3.86), (.06, .26, .34), "chassis")
        with k.on(group="Marks", tier=1):
            d = V((-s * .7071, 0, .7071)); f = V((cx + s * (h - cut / 2), -8.55, cz + h - cut / 2)); n = V((s, 0, 1)).normalized()
            with k.on(tier=2): k.text("DRAY", f + n * .0555, Y * s, d, .36, "ink", .002 if k.lod < 2 else .014)
            d = V((s * .7071, 0, .7071)); f = V((cx + s * (h - cut / 2), -7.15, cz - h + cut / 2)); n = V((s, 0, -1)).normalized()
            k.text("EXHAUST\n40 M", f + n * .0555 + d * .11, Y * s, d, .15, "ink", .002)
            k.text(f"LIFT {RATED['lift'] / 9.81:.0f} T", (s * 5.6425, LEGS[0]["y"], 5.10), Y * s, Z, .10, "ink", .002); k.text("EACH ENGINE", (s * 5.6425, LEGS[0]["y"], 4.95), Y * s, Z, .055, "ink", .002)
        for y in (-6.45, -9.25):
            self.lamp("marker", (cx + s * (h + .0875), y, cz + .78), (cx + s * 9, y, cz + .78), .030, "amber", .1, 150, "Nacelle marker", bezel=False)
        for y, z, to, pw in ((-8.35, 3.36, (s * 1.0, -11.6, .4), 6), (-12.25, 3.34, (s * 1.7, -16.0, 0), 9)):
            self.lamp("work", (cx - s * 1.02, y, z), to, .075, power=pw, cone=85, label="Stern flood")
            with k.on(tier=1, r=.003, group="Nacelles"):
                k.span(cx - s * 1.05, cx - s * .99, y - .03, y + .03, z + .05, z + .27, "graphite")

    def gills(self, at, n, w, L, W):
        """Cooling air leaves here. A box sixteen centimetres deep with real blades in it: from below you look between them into the dark."""
        k = self.k; e = V((0, 0, 1)); v = w if w.z > 0 else -w; t = -1 if v.dot(w) < 0 else 1; q = lambda a, b, c=0.0: at(a, b * t, c); u = v.cross(n); R = basis(u, v); a0, b0 = L / 2 - .010, W / 2 - .010
        with k.on(group="Nacelles", tier=3, r=.010):
            if k.lod > 1: return k.box(q(0, 0, .015), (2 * a0, 2 * b0, .070), "graphite", R)
            for a, b, x, z in ((a0 - .040, 0, .08, 2 * b0), (-a0 + .040, 0, .08, 2 * b0), (0, b0 - .040, 2 * a0 - .16, .08), (0, -b0 + .040, 2 * a0 - .16, .08)): k.box(q(a, b, -.030), (x, z, .230), "slate2", R)
        with k.on(group="Nacelles", tier=1, r=.003):
            k.rect(q(0, 0, -.140), u, v, 2 * a0 - .12, 2 * b0 - .12, "dark", 0)
            m = 13; pitch = (2 * b0 - .16) / m; B = R @ Matrix.Rotation(radians(-46), 3, "X")          # outer edge low, so water runs out
            for i in range(m): k.box(q(0, -b0 + .08 + pitch * (i + .5), .008), (2 * a0 - .162, .150, .007), "slate2", B, .0025); k.box(q(0, -b0 + .08 + pitch * (i + .5) - .050, .062), (2 * a0 - .162, .022, .010), "slate2", R, .003) if k.lod == 0 else None
            for a in (-a0 * .36, a0 * .36): k.box(q(a, 0, -.078), (.028, 2 * b0 - .16, .028), "graphite", R)
        k.bolts([q(a, b * (b0 - .04), .085) for a in (-a0 + .04, -a0 * .5, 0, a0 * .5, a0 - .04) for b in (-1, 1)] + [q(a * (a0 - .04), b, .085) for a in (-1, 1) for b in (-b0 * .5, 0, b0 * .5)], n, .012)
        self.run_off(q(-a0, -b0 + .10, .085), q(a0, -b0 + .10, .085), .9, 1); k.wear("heat", q(-a0 * .8, b0, .05), q(a0 * .8, b0, .05), .32, .8, body="")

    def dress(self, at, n, w, L, W, kind, mat, s):
        """What a plate this size carries: stiffeners, a cover somebody opens, a vent, a mended corner."""
        k = self.k; u = Y; v = w; R = basis(u, v); g = "Nacelles"; up = 1 if w.z > .2 else -1
        if kind == 0:                                 # pressed stiffeners
            with k.on(group=g, tier=1, r=.007):
                for b in (-.27, 0, .27): k.box(at(0, b * W, .060), (L * .74, .060, .024), mat, R)
        elif kind == 1:                               # hinged cover
            a, b = .33, .24
            with k.on(group=g, tier=1, r=.006): k.box(at(.12, 0, .056), (2 * a + .05, 2 * b + .05, .010), "rubber", R); k.box(at(.12, 0, .062), (2 * a, 2 * b, .022), "armour" if mat == "armour2" else "armour2", R)
            for e in (-.20, .20): self.hinge(at(.12 + e, b * up - .01 * up, .073), u, n, .12); self.latch(at(.12 + e, -b * up + .05 * up, .073), w, n)
            k.bolts([at(.12 + e, z, .073) for e in (-.29, 0, .29) for z in (-.20, .20)], n, .008)
            self.run_off(at(.12 - a, -b * up, .055), at(.12 + a, -b * up, .055), .5, 1); k.wear("touch", at(-.05, -b * up, .07), at(.3, -b * up, .07), .14, .7)
        elif kind == 2:                               # small vent and a lifting eye
            self.louvre(at(.22, .05 * up, .055), u * (1 if u.cross(w).dot(n) > 0 else -1), w, .46, .30, 5, .035)
            with k.on(group=g, tier=1, r=.005): k.box(at(-.36, 0, .060), (.20, .14, .014), "steel", R); k.torus(at(-.36, 0, .095), u, .042, .011, "steel", 20, 8)
            k.bolts([at(-.36 + e, z, .067) for e in (-.075, .075) for z in (-.045, .045)], n, .010); self.run_off(at(0, -.14 * up, .055), at(.44, -.14 * up, .055), .5, 1); self.run_off(at(-.45, -.07 * up, .055), at(-.27, -.07 * up, .055), .6, 1)
        with k.on(group=g, tier=0, r=.003): k.box(at(-L * .30, W * .33, .0565), (.16, .055, .005), "steel", R)      # data plate
        k.bolts([at(-L * .30 + e, W * .33, .059) for e in (-.070, .070)], n, .005)

    def pumps(self, s):
        """Open pump bay. Two turbopumps, preburner, valves and bottles, and every pipe goes from something to something."""
        k, cx, cz = self.k, s * NAC["x"], NAC["z"]
        O = lambda r, q, y: V((cx + s * r * cos(q), y, cz + r * sin(q)))
        y0 = -10.62
        if k.lod == 3:                                    # from 400 m the open pump bay is a dark cone between housing and bell
            with k.on(group="Pumps", tier=3): return k.lathe((cx, y0 + .1, cz), -Y, [(0, 0), (1.61, 0), (1.10, .10), (.62, 1.60), (.45, 2.40), (.40, 3.10), (0, 3.10)], "cast", 40)
        with k.on(group="Pumps", tier=2, r=.008):
            k.lathe((cx, y0, cz), -Y, [(0, 0), (.96, 0), (.96, .10), (.80, .22), (.62, .55), (.56, .90), (.56, 1.30), (0, 1.30)], "cast", 44)      # thrust cone
            for q in (radians(60), radians(240)):
                c = O(.92, q, y0 - .30)
                k.lathe(c, -Y, [(0, -.16), (.10, -.14), (.13, -.04), (.23, 0), (.26, .10), (.26, .24), (.17, .32), (.17, .46), (.24, .52), (.25, .66), (.19, .76), (.09, .82), (0, .83)], "titan", 28)
        with k.on(group="Pumps", tier=1, r=.004):
            for q in (radians(60), radians(240)):
                c = O(.92, q, y0 - .30); t = V((-s * sin(q), 0, cos(q))); d = V((s * cos(q), 0, sin(q)))
                for w in (.12, .58):
                    k.ring(c - Y * w, Y, .285, .22, .035, "steel", 28)
                k.torus(c - Y * .17, Y, .27, .060, "titan", 28, 10, (0, 4.6), d)                      # volute
                # Suction from the spine side, delivery to the ball
                self.run([c + Y * .10, c + Y * .27, c + Y * .27 - d * .02 + t * .001], .070, "copper", clamps=False)
                self.run([c - Y * .17 + t * .27, c - Y * .17 + t * .50, O(.86, q + .62, y0 - .95), O(.62, q + .62, y0 - 1.20)], .062, "copper", bend=.12, clamps=False)
                self.flange(O(.70, q + .62, y0 - 1.107), (O(.62, q + .62, y0 - 1.20) - O(.86, q + .62, y0 - .95)), .062)
                self.run([c - Y * .60 + d * .20, c - Y * .60 + d * .30, O(1.20, q, y0 - 1.25), O(.90, q - .3, y0 - 1.42), O(.60, q - .3, y0 - 1.42)], .040, "steel", bend=.09, clamps=False)
                k.bolts([c - Y * .60 + (d * cos(j * tau / 12) + t * sin(j * tau / 12)) * .262 for j in range(12)], -Y, .010)
            for q, m, l in ((radians(128), "orange", .62), (radians(150), "bone", .62), (radians(12), "teal", .52), (radians(-22), "graphite", .52)):
                c = O(1.13, q, y0 - .16)
                k.lathe(c, -Y, [(0, 0), (.09, .02), (.125, .09), (.125, l - .09), (.09, l - .02), (.03, l), (.03, l + .06), (0, l + .06)], m, 22)
                for w in (.16, l - .16):
                    k.ring(c - Y * w, Y, .134, .122, .035, "steel", 22)
                    d = (c - V((cx, c.y, cz))).normalized(); f = w + .16; r0 = max(.56, .96 - max(0, f - .10) * 1.33 if f < .22 else .80 - (f - .22) * .545)      # down to the thrust cone
                    k.box(V((cx, c.y - w, cz)) + d * (r0 + .985) / 2, (1.025 - r0, .035, .10), "graphite", Matrix.Rotation(-atan2(d.z, d.x), 3, "Y"))
                self.run([c - Y * (l + .05), c - Y * (l + .16), O(.80, q - .10, y0 - l - .42), O(.57, q - .10, y0 - l - .42)], .018, "copper", bend=.05, clamps=False)
            c = O(1.06, radians(190), y0 - .55)
            k.box(c, (.30, .62, .42), "graphite", r=.012); self.louvre(c - X * s * .15, Y * -s, Z, .50, .32, 5, .03)
            for j in range(5):
                self.run([c - Y * .31 + Z * (.14 - .07 * j), c - Y * (.42 + .03 * j) + Z * (.14 - .07 * j), O(.66, radians(196 - 6 * j), y0 - 1.05 - .02 * j), O(.56, radians(196 - 6 * j), y0 - 1.12 - .02 * j)], .011, "cable", bend=.05, clamps=False)
            for q in (radians(100), radians(20), radians(-50), radians(172)):
                e = lambda t: min(1.49 / max(1e-6, abs(cos(t))), 1.49 / max(1e-6, abs(sin(t))), (2.98 - .67) / (abs(cos(t)) + abs(sin(t))))       # on the ring's own centreline
                with k.on(tier=2): k.beam(O(e(q), q, y0 + .02), O(e(q + .32), q + .32, NAC["rings"][4] + .06), .055, .055, "chassis"); k.beam(O(.90, q, y0 - .02), O(e(q), q, y0 + .02), .055, .055, "chassis")
            for j in range(12):                     # thrust cone ribs, and the feed bundle that hugs the cone into the ball
                q = j * tau / 12 + .22; w = V((-s * sin(q), 0, cos(q)))
                k.loft([[O(a, q, b) + w * e for a, b in ((.93, y0 - .10), (.99, y0 - .10), (.72, y0 - .52), (.62, y0 - .88), (.565, y0 - .88), (.60, y0 - .55))] for e in (-.012, .012)], "cast")
            for j, (m, r) in enumerate((("copper", .030), ("steel", .036), ("copper", .024), ("steel", .024), ("copper", .034), ("steel", .030))):
                q = j * tau / 6 + .50
                self.run([O(1.03, q, y0 + .45), O(1.03, q, y0 - .20), O(.80, q, y0 - .62), O(.66, q, y0 - .86), O(.66, q, y0 - 1.24), O(.56, q, y0 - 1.24)], r, m, bend=.12, clamps=False)
                self.flange(O(1.03, q, y0 + .06), Y, r)
                k.ring(O(1.03, q, y0 - .06), Y, r * 1.5, r * .9, .05, "graphite", 14)
            k.torus((cx, y0 - 1.02, cz), Y, .60, .042, "copper", 40, 10)
            for j in range(12):
                q = j * tau / 12 + .1
                k.cyl(O(.60, q, y0 - 1.02), O(.565, q, y0 - 1.20), .016, "copper", 8)
        k.wear("heat", (cx, y0 - 1.2, cz), None, .9, .5, body="")

    def chamber(self, s):
        """Chamber and bell on a ball. The pivot is the centre of the ball, so the feed lines enter through it and never flex."""
        k, cx, cz, y = self.k, s * NAC["x"], NAC["z"], BELL["pivot"]
        nm = "starboard" if s > 0 else "port"
        b = self.body(f"Bell {nm}", (cx, y, cz), "ball", "", max=BELL["swing"], role="gimbal")
        with k.on(group="Chamber", tier=2, r=.006):
            # Fixed cup, seen from outside as a polished band
            k.lathe((cx, y, cz), Y, [(.30, -.02), (.575, -.02), (.62, .03), (.62, .30), (.56, .42), (.56, .72), (0, .72)], "cast", 44)
        k.bolts([(cx + .585 * cos(j * tau / 24), y - .0201, cz + .585 * sin(j * tau / 24)) for j in range(24)], -Y, .013)
        with k.on(group="Chamber", body=b, tier=2, r=.005):
            sph = [(.545 * cos(q), .545 * sin(q)) for q in [radians(a) for a in range(24, -61, -12)]]
            k.lathe((cx, y, cz), Y, [(0, .22)] + [(r, h) for r, h in sph] + [(0, -.47)], "chrome", 44, r=0)
        # Contour: distance behind the pivot and radius
        prof = [(.30, .40), (.42, .43), (.55, .43), (.68, .36), (.80, .335), (.95, .40), (1.20, .555), (1.55, .75), (2.00, .945), (2.50, 1.11), (3.05, 1.24), (3.60, 1.33), (4.08, BELL["exit"])]
        n = max(24, k.seg(96))
        ridge = k.lod < 2
        def shell(mat, off, lo, hi, tubes, out, tier):
            P = [p for p in prof if lo <= p[0] <= hi]
            if not k.seen(tier): return
            m = n * 2 if tubes and ridge else n
            q = np.arange(m) * tau / m
            wob = np.where(np.arange(m) % 2, .013, 0.0) if tubes and ridge else np.zeros(m)
            R = np.array([[(cx + (r + off + wob[j] * min(1, r)) * cos(q[j]), y - h, cz + (r + off + wob[j] * min(1, r)) * sin(q[j])) for j in range(m)] for h, r in P])
            du = np.roll(R, -1, 1) - np.roll(R, 1, 1); dv = np.gradient(R, axis=0)
            N = np.cross(du, dv); N /= np.linalg.norm(N, axis=2, keepdims=True)
            rad = R - np.array((cx, 0, cz)) * (1, 0, 1); rad[..., 1] = 0
            N *= np.sign((N * rad).sum(2, keepdims=True)) * (1 if out else -1)
            if tubes and ridge:                     # tilt the normals so each tube reads as round
                t = du / np.linalg.norm(du, axis=2, keepdims=True)
            a, c, d, e = R[:-1], np.roll(R, -1, 1)[:-1], np.roll(R, -1, 1)[1:], R[1:]
            na, nc, nd, ne = N[:-1], np.roll(N, -1, 1)[:-1], np.roll(N, -1, 1)[1:], N[1:]
            if tubes and ridge:
                f = np.cross(c - a, e - a); f /= np.linalg.norm(f, axis=2, keepdims=True); f *= np.sign((f * na).sum(2, keepdims=True))
                na, nc, nd, ne = [(x_ * .35 + f * .65) for x_ in (na, nc, nd, ne)]
            with k.on(tier=tier):
                k.raw(*wind(np.stack([a, c, d, a, d, e], 2).reshape(-1, 3), np.stack([na, nc, nd, na, nd, ne], 2).reshape(-1, 3)), mat)
        with k.on(group="Bells", body=b, tier=2, r=.004):
            k.lathe((cx, y - .28, cz), -Y, [(.36, 0), (.47, 0), (.47, .05), (.44, .07), (.40, .07)], "cast", 40, True)
            shell("titan", .0, .30, .95, False, True, 2); shell("bell", .0, .95, 4.08, True, True, 3)
            shell("throat", -.035, .80, 2.50, False, False, 3); shell("bell", -.035, 2.50, 4.08, True, False, 3)      # black to the joint, bare tubes after it
            for h, r in ((1.55, .75), (2.50, 1.11)):       # film cooling slot and the extension joint
                k.lathe((cx, y - h, cz), Y, [(r - .036, -.022), (r - .036, .022), (r - .058, .012), (r - .058, -.012)], "titan", 96, True)
            if k.lod == 0:                                 # injector posts, so a look into the bell finds an engine
                for a in range(5):
                    for i in range(max(1, 6 * a)):
                        q = i * tau / max(1, 6 * a); k.cyl((cx + .062 * a * cos(q), y - .826, cz + .062 * a * sin(q)), (cx + .062 * a * cos(q), y - .852, cz + .062 * a * sin(q)), .016, "copper", 6)
            k.lathe((cx, y - 4.08, cz), Y, [(BELL["exit"] - .037, .02), (BELL["exit"] - .037, -.012), (BELL["exit"] + .030, -.012), (BELL["exit"] + .034, .05), (BELL["exit"] + .012, .06)], "titan", 96, True)
            k.disc((cx, y - .83, cz), -Y, .330, "injector", 32); k.lathe((cx, y - .95, cz), -Y, [(.355, -.03), (.448, -.03), (.448, .05), (.355, .05)], "titan", 48, True)      # flange between chamber and bell
        with k.on(group="Bells", body=b, tier=1, r=.005):
            for h, w in ((1.20, .07), (1.55, .07), (2.00, .06), (2.50, .06), (3.05, .06), (3.60, .06)):
                r = [p[1] for p in prof if p[0] == h][0]
                k.lathe((cx, y - h, cz), Y, [(r + .006, -w / 2), (r + .050, -w / 2 + .006), (r + .050, w / 2 - .006), (r + .006, w / 2)], "titan", 72, True)
            # Collector rings: coolant goes in at the lip, spent gas comes in at the throat
            k.torus((cx, y - .82, cz), Y, .395, .060, "copper", 48, 12)
            k.torus((cx, y - 3.93, cz), Y, BELL["exit"] + .024, .036, "copper", 80, 10)
            for t in (radians(100), radians(-80), radians(190)):
                d = lambda r, h, e=0: V((cx + r * cos(t + e), y - h, cz + r * sin(t + e)))
                k.tube([d(.455, .82), d(.53, .95), d(.72, 1.25), d(.90, 1.62), d(1.09, 2.05), d(1.255, 2.55), d(1.385, 3.10), d(1.44, 3.55), d(1.405, 3.92)], .026, "copper", 10, 3)
            for j in range(16):
                t = j * tau / 16
                k.cyl((cx + .40 * cos(t), y - .77, cz + .40 * sin(t)), (cx + .430 * cos(t), y - .44, cz + .430 * sin(t)), .014, "copper", 8)
            for a in BELL["angles"]:
                t = radians(a if s > 0 else 180 - a); d = V((cos(t), 0, sin(t)))
                p = V((cx, BELL["lug"][1], cz)) + d * BELL["lug"][0]
                w = Y.cross(d)
                for e in (-.052, .052):
                    k.loft([[p + d * u + Y * v + w * (e + f) for u, v in ((-.29, .26), (-.19, -.22), (.02, -.05), (.045, 0), (.02, .05))] for f in (-.011, .011)], "cast")
                self.pin(p, w, .022, .15)
        with k.on(tier=1, r=.004, group="Chamber"):
            for a in BELL["angles"]:
                t = radians(a if s > 0 else 180 - a); d = V((cos(t), 0, sin(t))); w = Y.cross(d)
                p = V((cx, BELL["base"][1], cz)) + d * BELL["base"][0]
                for e in (-.062, .062):
                    k.loft([[p + d * u + Y * v + w * (e + f) for u, v in ((-.045, .02), (-.030, -.032), (.05, -.032), (.26, .066), (.26, .082), (.05, .082))] for f in (-.012, .012)], "cast")
                k.box(p + d * .16 + Y * .078, (.24, .24, .026), "cast", Matrix((d, Y.cross(d), Y)).transposed())
                self.pin(p, w, .026, .17)
        for j, a in enumerate(BELL["angles"]):
            t = radians(a if s > 0 else 180 - a); d = V((cos(t), 0, sin(t)))
            p0, p1 = V((cx, BELL["base"][1], cz)) + d * BELL["base"][0], V((cx, BELL["lug"][1], cz)) + d * BELL["lug"][0]
            tag = f"{nm} {('low', 'high')[j]}"
            self.ram(p0, p1, .070, .60, "Chamber", (f"Bell ram barrel {tag}", f"Bell ram rod {tag}"), ("", b), eye=.052, width=.085, axis=Y.cross(d))
        k.wear("heat", (cx, y - .6, cz), (cx, y - 1.5, cz), 1.05, 1, body=b); k.wear("heat", (cx, y - 4.1, cz), None, 1.9, .55, body=b)
        self.ports.append(dict(kind="main", name=f"Main {nm}", p=(cx, BELL["mouth"], cz), d=(0, -1, 0), radius=BELL["exit"] - .04, throat=.335, body=b))

    # ---------------------------------------------------------------- lift units
    def lifts(self):
        k = self.k
        for i, L in enumerate(LIFT):
            x, y, top, r, bot, pv, s = L["x"], L["y"], L["top"], L["r"], L["exit"], L["pivot"], L["s"]
            with k.on(group="Lift", tier=2, r=.008):
                k.lathe((x, y, top + .03), -Z, [(0, 0), (r * .92, 0), (r * 1.0, .05), (r * 1.0, .44), (r * .90, .53), (r * .74, .56), (0, .50)], "armour2" if i % 2 else "armour", 40)
            with k.on(group="Lift", tier=1, r=.005):
                for z in (top - .08, top - .36):
                    k.ring((x, y, z), Z, r * 1.03, r * .97, .035, "steel", 40)
                for j in range(8):
                    q = j * tau / 8 + tau / 16
                    self.louvre((x + r * cos(q), y + r * sin(q), top - .22), V((-sin(q), cos(q), 0)), Z, .20, .20, 4, .025) if k.lod == 0 else None
                k.ring((x, y, top + .035), Z, r * 1.10, r * .8, .03, "graphite", 40)
            k.bolts([(x + r * 1.05 * cos(j * tau / 16), y + r * 1.05 * sin(j * tau / 16), top + .02) for j in range(16)], -Z, .014)
            b = self.body(f"Lift nozzle {L['name']}", (x, y, pv), "hinge", "", axis=(1, 0, 0), min=-L["swing"], max=L["swing"], role="gimbal")
            H = pv - bot
            with k.on(group="Lift", tier=1, r=.004):       # trunnion cheeks fixed to the can
                for e in (-1, 1):
                    k.prism([(y - .11, top - .50), (y + .11, top - .50), (y + .06, pv - .06), (y - .06, pv - .06)], "x", x + e * (r * .80), x + e * (r * .80 + .03), "cast")
                    k.cyl((x + e * (r * .80 + .045), y, pv), (x + e * (r * .60), y, pv), .030, "steel", 16)
            with k.on(group="Lift", body=b, tier=2, r=.004):
                P = [(r * .50, -.06), (r * .56, .04), (r * .66, H * .22), (r * .80, H * .50), (r * .91, H * .76), (r * .97, H)]
                k.lathe((x, y, pv), -Z, P + [(r * .94, H)] + [(a - .025, h) for a, h in reversed(P[1:-1])] + [(r * .44, -.06)], "bell", 56, True)
                k.disc((x, y, pv - .05), -Z, r * .53, "throat", 28)
            with k.on(group="Lift", body=b, tier=1, r=.004):
                for f in (.22, .50, .76):
                    a = r * (.66 if f < .3 else .80 if f < .6 else .91)
                    k.ring((x, y, pv - H * f), Z, a + .026, a - .004, .035, "titan", 56)
                k.torus((x, y, pv - .02), Z, r * .60, .030, "copper", 40, 8)
                k.torus((x, y, pv - H + .03), Z, r * .965, .020, "titan", 56, 8)
            # One jack leans each nozzle fore and aft to trim the hover
            f = 1 if y < 0 else -1
            p0, p1 = V((x, y + f * r * .86, top - .60)), V((x, y + f * (r * .84 + .055), pv - H * .62))
            with k.on(group="Lift", tier=1, r=.003):
                k.box(p0 + V((0, 0, .055)), (.10, .06, .055), "cast")
                with k.on(body=b):
                    k.box(p1 - Y * f * .045, (.05, .07, .06), "cast")
            self.ram(p0, p1, .032, .60, "Lift", (f"Lift ram barrel {L['name']}", f"Lift ram rod {L['name']}"), ("", b), eye=.026, width=.055, tail=.115)
            k.wear("heat", (x, y, bot), (x, y, bot + .15), r * 1.35, 1, body=b); k.wear("heat", (x, y, pv), None, r * .9, .5, body=b)
            self.ports.append(dict(kind="lift", name=f"Lift {L['name']}", p=(x, y, bot), d=(0, 0, -1), radius=r * .94, throat=r * .5, body=b))

    # ---------------------------------------------------------------- clamps
    def stations(self):
        for i, (cx, cy, s) in enumerate(STATIONS):
            self.spreader(i + 1, cx, cy, s)

    def spreader(self, n, cx, cy, s):
        """A frame on four wire falls. It stays with the ship; the pod stays with the job."""
        k, S = self.k, SPREADER
        z0, z1 = S["low"], S["high"]
        b = self.body(f"Spreader {n}", (cx, cy, z0), "slide", "", axis=(0, 0, 1), min=-S["drop"], max=0, role="clamp")
        g = "Clamps"
        with k.on(group=g, body=b, tier=3, r=.010):
            for e in (-1, 1):
                k.span(cx + e * .80 - .075, cx + e * .80 + .075, cy - 1.80, cy + 1.80, z0, z1, "graphite")
        with k.on(group=g, body=b, tier=2, r=.008):
            for y in (-1.52, -.42, .42, 1.52):
                k.span(cx - .725, cx + .725, cy + y - .06, cy + y + .06, z0 + .02, z1 - .02, "graphite")
            k.span(cx - .36, cx + .36, cy - .37, cy + .37, z0 - .03, z1 - .03, "chassis")
        with k.on(group=g, body=b, tier=1, r=.005):
            self.louvre((cx + .0, cy - .370, z0 + .07), X, Z, .50, .14, 3, .02) if k.lod == 0 else None
            for e in (-1, 1):
                for v in (-1, 1):
                    k.box((cx + e * .80, cy + v * 1.40, z1 + .012), (.13, .22, .024), "rubber")
                    x, y = cx + e * S["fall_x"], cy + v * S["fall_y"]
                    k.box((x, y, z1 - .05), (.22, .14, .05), "graphite")
                    for w in (-.026, .026):
                        k.prism([(y - .055, z1 - .03), (y + .055, z1 - .03), (y + .03, z1 + .07), (y - .03, z1 + .07)], "x", x + w - .006, x + w + .006, "graphite")
                    k.cyl((x - .045, y, z1 + .04), (x + .045, y, z1 + .04), .013, "steel", 12)
            k.tube([(cx + .30, cy + .36, z1 - .06), (cx + .55, cy + .60, z1 - .02), (cx + .69, cy + .95, z0 + .10), (cx + .70, cy + 1.45, z0 + .06)], .014, "cable", 8, 5)
            k.tube([(cx - .30, cy - .36, z1 - .06), (cx - .55, cy - .60, z1 - .02), (cx - .69, cy - .95, z0 + .10), (cx - .70, cy - 1.45, z0 + .06)], .014, "cable", 8, 5)
        with k.on(group=g, body=b):
            for e in (1, -1):
                k.bolts([(cx + e * .875, cy + y + q, z) for y in (-1.10, -.42, .42, 1.10) for q in (-.04, .04) for z in (z0 + .05, z1 - .05)], X * e, .012)
            with k.on(group="Marks"): self.boxed(str(n), (cx + s * .8755, cy, z0 + .10), Y * s, Z, .105, "mark")
            self.lamp("work", (cx, cy + .42, z0 - .02), (cx, cy + .9, 0), .045, power=2, cone=110, label=f"Clamp {n}")
        for j, (e, v) in enumerate(((1, 1), (1, -1), (-1, 1), (-1, -1))):
            x, y = cx + e * S["fall_x"], cy + v * S["fall_y"]
            f = self.body(f"Fall {n}.{j + 1}", (x, y, 5.20), "stretch", "", toward=b, point=(x, y, z1 + .04), role="wire")
            with k.on(group=g, body=f, tier=1):
                k.tube([(x, y, 5.20), (x, y, z1 + .055)], .011, "cast", 8)
            px, py = cx + e * POD["pin_x"], cy + v * POD["pin_y"]
            c = self.body(f"Claw {n}.{j + 1}", (px, py, CLAW["z"]), "hinge", b, axis=(v, 0, 0), min=0, max=CLAW["open"], role="claw")
            L = POD["pin"] - CLAW["z"]
            shape = [(-.085, .085), (.075, .085), (.150, -.02), (.155, L + .06), (.125, L - .085), (.02, L - .155), (-.115, L - .130), (-.145, L - .055), (-.125, L - .022), (-.060, L - .046), (.0, L - .048), (.046, L - .015), (.050, L + .04), (.020, L + .13), (-.075, L + .30)]
            with k.on(group=g, body=c, tier=2, r=.008):
                for w in (-.0525, .0525):
                    k.loft([[V((px + w + f_, py + v * a, CLAW["z"] + h)) for a, h in shape] for f_ in (-.021, .021)], "orange")
            with k.on(group=g, body=c, tier=1, r=.004):
                k.box((px, py + v * .085, CLAW["z"] - .28), (.064, .05, .16), "graphite")
                for w in (-1, 1):                       # cast bosses around both pins and a rib down the back
                    k.ring((px + w * .0775, py, CLAW["z"]), X, .062, .034, .014, "orange", 20); k.ring((px + w * .0775, py, CLAW["z"] - CLAW["ram_b"]), X, .042, .020, .014, "orange", 18)
                    k.span(px + w * .0735, px + w * .082, py + v * .122, py + v * .140, CLAW["z"] + L + .10, CLAW["z"] - .06, "orange")
                    k.text("1.3 T", (px + w * .0745, py + v * .045, CLAW["z"] - .345), Y * w, Z, .034, "ink", .0008)
                k.cyl((px - .085, py, CLAW["z"] - CLAW["ram_b"]), (px + .085, py, CLAW["z"] - CLAW["ram_b"]), .018, "steel", 14)
            k.wear("cargo", (px, py - v * .04, POD["pin"] - .06), None, .17, 1, body=c); k.wear("oil", (px, py, CLAW["z"]), None, .12, .75, body=c); k.wear("oil", (px, py, CLAW["z"] - CLAW["ram_b"]), None, .08, .7, body=c)
            with k.on(group=g, body=b, tier=1, r=.005):    # bearing block on the beam
                k.span(cx + e * .875, cx + e * .915, py - .10, py + .10, z0 - .005, z1 + .005, "graphite")
                k.cyl((cx + e * .90, py, CLAW["z"]), (px + e * .100, py, CLAW["z"]), .030, "steel", 16)
                k.cyl((px + e * .083, py, CLAW["z"]), (px + e * .104, py, CLAW["z"]), .046, "fastener", 12)
            a, z = CLAW["ram_a"]
            p0, p1 = V((px, py - v * a, z)), V((px, py, CLAW["z"] - CLAW["ram_b"]))
            with k.on(group=g, body=b, tier=1, r=.004):
                k.span(cx + e * .86, px + e * .045, p0.y - .045, p0.y + .045, z1 - .13, z1 - .06, "graphite")
                for w in (-.052, .052):
                    k.box((px + w, p0.y, (z + z1 - .07) / 2), (.014, .060, z1 - .07 - z + .06), "graphite")
                k.cyl((px - .066, p0.y, z), (px + .066, p0.y, z), .015, "steel", 12)
            self.ram(p0, p1, .036, .66, g, (f"Claw ram barrel {n}.{j + 1}", f"Claw ram rod {n}.{j + 1}"), (b, c), eye=.028, width=.055)

    # ---------------------------------------------------------------- attitude jets
    JETS = (("LateralFore", (5.74, 8.02, 5.90), (1, 0, 0), .070), ("RollDown", (5.50, 8.02, 6.06), (0, 0, 1), .080), ("Reverse", (5.50, 8.24, 5.90), (0, 1, 0), .085),
            ("RollUp", (4.22, 8.86, 4.50), (0, 0, -1), .080), ("Brake", (4.22, 9.02, 4.72), (0, 1, 0), .085),
            ("LateralAft", (6.46, -12.25, 5.86), (1, 0, 0), .070), ("Dorsal", (6.26, -12.25, 6.03), (0, 0, 1), .080), ("Trim", (6.42, -12.25, 4.28), (0, 0, -1), .080))

    def jets(self):
        """Eight circuits a side. Names and duties match the control mixer the other ships use."""
        k = self.k
        with k.on(group="Jets", tier=2, r=.010):
            for s in (1, -1):
                k.span(s * 5.32, s * 5.62, 7.86, 8.16, 5.76, 6.00, "graphite"); k.box((s * 5.42, 8.02, 5.74), (.34, .40, .05), "graphite")
                k.span(s * 4.06, s * 4.38, 8.66, 8.92, 4.62, 4.84, "graphite"); k.box((s * 4.22, 8.66, 4.75), (.40, .05, .30), "graphite")
                k.span(s * 6.115, s * 6.36, -12.40, -12.096, 5.735, 5.98, "graphite")
                k.span(s * 6.30, s * 6.54, -12.38, -12.12, 4.34, 4.56, "graphite")
        for name, p, d, r in self.JETS:
            for s in (1, -1):
                q, a = V((s * p[0], p[1], p[2])), V((s * d[0], d[1], d[2]))
                with k.on(group="Jets", tier=1, r=.003):
                    k.lathe(q, -a, [(r, 0), (r * .88, .05), (r * .60, .12), (r * .42, .15), (r * .36, .15), (r * .52, .12), (r * .80, .05), (r * .92, 0)], "titan", 22, True)
                    k.disc(q - a * .115, a, r * .50, "dark", 16)
                    k.ring(q - a * .125, a, r * 1.05, r * .4, .02, "steel", 22)
                k.wear("heat", q, None, r * 3.2, .9, body="")
                self.ports.append(dict(kind="jet", name=name, p=tuple(q), d=tuple(a), radius=r, throat=r * .4, body="", side=s))
