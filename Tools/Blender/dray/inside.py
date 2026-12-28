"""The inside of the Dray at one level of detail. Inside(lod) builds every room in the parked pose."""
from hold import HoldRoom
from lock import LockRoom
from cell import CellRoom
from cockpit import CabRoom


class Inside(HoldRoom, LockRoom, CellRoom, CabRoom):
    def __init__(self, lod=0):
        super().__init__(lod)
        self.k.body = ""
        self.hold_inside(); self.lock_inside(); self.cell_inside(); self.cab_inside()
        # Preserve all 34 existing fittings in their saved and networked order.
        with self.inside("Toilet inside", "Toilet", "Cab"): self.stores()
        # From another room a switch is part of its panel, and from outside the ship so is a drawer
        keep = {0: None, 1: {"door", "door2", "touch", "seat", "table", "hoist", "ramp", "stick", "armrest", "lever", "blind", "cloth", "basin", "lamp"}, 2: {"door", "ramp"}}[lod]
        self.merge = {}
        for n, b in self.bodies.items():
            m = n
            while keep is not None and m in self.bodies and self.bodies[m]["role"] not in keep: m = self.bodies[m]["parent"]
            if m != n: self.merge[n] = m
