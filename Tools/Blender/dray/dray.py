"""Dray, the open frame hauler. Ship(lod) builds the whole outside in the parked pose."""
import numpy as np
from mathutils import Matrix, Vector as V
import pose
from structure import Structure
from hull import Hull
from machinery import Machinery
from systems import Systems
from plan import LIFT


# From thirty metres on, parts that always move alike are one part. The first of them keeps its name and carries the others.
JOIN = {**{f"{p} {n}.{j}": f"{p} {n}.{j - 2}" for p in ("Claw", "Claw ram barrel", "Claw ram rod") for n in (1, 2, 3, 4) for j in (3, 4)}, **{f"Fall {n}.{j}": f"Fall {n}.1" for n in (1, 2, 3, 4) for j in (2, 3, 4)},
        **{f"Lift ram barrel {L['name']}": "" for L in LIFT}, **{f"Lift ram rod {L['name']}": f"Lift nozzle {L['name']}" for L in LIFT}, **{f"Cab spring {i}": "Cab spring 1" for i in (2, 3, 4)}, **{f"Wiper {n}": "Cab" for n in ("port", "starboard")}}


class Ship(Structure, Hull, Machinery, Systems):
    outside = True

    def __init__(self, lod=0):
        super().__init__(lod); self.merge = JOIN if lod in (1, 2) else {}
        for step in (self.spine, self.portal, self.arms, self.keel, self.hold, self.door, self.stair, self.stern, self.cab, self.legs, self.engines, self.lifts, self.stations, self.jets,
                     self.bottles, self.reactor, self.radiators, self.walk, self.stowage):
            step()
        self.park()

    def park(self):
        """Move everything drawn elsewhere into the parked pose, facts included."""
        M, B = pose.fold(self.bodies), self.bodies
        home = {n: (V(b["pivot"]), V(b["point"]) if "point" in b else None) for n, b in B.items()}
        for key, parts in self.k.out.items():
            if key[1] in M:
                m = np.array(M[key[1]]); parts[:] = [((p @ m[:3, :3].T + m[:3, 3]).astype("f4"), (n @ m[:3, :3].T).astype("f4")) for p, n in parts]
        for n, m in M.items():
            b = B[n]; b["pivot"] = tuple((M[b["parent"]] if n.startswith("Ramp ram") and b["parent"] else m if not n.startswith("Ramp ram") else Matrix()) @ home[n][0]); self.k.pivots[n] = b["pivot"]
            if home[n][1] is not None: b["point"] = tuple((M[b["toward"]] if b["toward"] else Matrix()) @ home[n][1])
        self.k.rub = [(k, tuple(M[b] @ V(p)) if b in M else p, tuple(M[b] @ V(q)) if b in M else q, r, s, b) for k, p, q, r, s, b in self.k.rub]
