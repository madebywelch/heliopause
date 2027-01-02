"""Offline Windows PrepareSite replay. Integer microseconds, synthetic work, no timings."""
from pathlib import Path

runtime = Path(__file__).resolve().parents[3] / "Assets/Heliopause/Runtime"
site = (runtime / "TitleSite.cs").read_text()
way = (runtime / "WayIn.cs").read_text()


def ordered(source, *steps):
    for step in steps:
        assert step in source, step
        source = source.split(step, 1)[1]


# Keep the model tied to the two production paths, including the main-thread boundary.
ordered(site, "start+(hurry ? .009 : 0)", "view.Idle<.3f", "CompileUntil(start+.002)",
        "way.PrepareShaders()", "if(now>=until) return", "if(!siteFirst)",
        "CompileUntil(Math.Min(now+.002,until-.001))", "if(siteFirst) return",
        "AdvanceSite(dt,hurry,until)", "CompileUntil(until)")
ordered(way, "Task.Run", "typeof(Footing)", "typeof(Footfalls)", "typeof(GravityMotor)",
        "typeof(SoilMotor)", "typeof(GroundTool)", "typeof(GroundJudge)", "typeof(GroundStream)",
        "typeof(MoverRig)", "typeof(HeldTools)", "typeof(HomeBuild)", "typeof(HomeAim)", "first.AddRange(rest)",
        "void CompileUntil", "while(compiled<methods.Length && Time.realtimeSinceStartupAsDouble<end)",
        "methods[compiled++].GetFunctionPointer()", "catch(Exception", "code=null",
        "void Settle(", "CompileUntil(Time.realtimeSinceStartupAsDouble+.012)")


class Replay:
    def __init__(self, cost, old=False):
        self.cost, self.old = cost, old
        self.now = self.methods = self.tiles = self.shaders = 0
        self.site_first = self.failed = False

    def compile(self, end, fault=False):
        while not self.failed and self.methods < 20000 and self.now < end:
            if fault:
                self.failed = True  # WayIn clears the task and falls back to first use.
                return
            self.methods += 1
            self.now += self.cost

    def idle(self, elapsed=0, active=False):
        self.now = elapsed
        if not active:
            self.compile(elapsed + 2000 if self.old else 2000)

    def board(self, shader, tile, elapsed=0, fault=False):
        self.now = elapsed
        if self.old:
            self.compile(self.now + 12000)
        elif self.now >= 9000:
            return
        self.shaders += 1
        self.now += shader
        if not self.old:
            if self.now >= 9000:
                return
            if not self.site_first:
                self.compile(min(self.now + 2000, 8000), fault)
            self.site_first = self.now >= 9000
            if self.site_first:
                return
        self.tiles += 1
        self.now += tile
        if not self.old:
            self.compile(9000)


r = Replay(20000)
r.idle(active=True)
r.idle(elapsed=2000)
r.board(0, 0, elapsed=9000)
assert (r.methods, r.shaders, r.tiles) == (0, 0, 0)
r.board(9000, 0)
assert (r.methods, r.shaders, r.tiles) == (0, 1, 0)
r.board(6000, 1000)
assert (r.methods, r.tiles, r.now) == (1, 0, 26000)
r.board(6000, 3000)
assert (r.methods, r.tiles) == (1, 1)
for _ in range(20):
    r.board(6000, 3000)
assert (r.methods, r.tiles, r.shaders) == (11, 11, 23)
r = Replay(100)
r.board(6000, 5000)
assert (r.methods, r.tiles) == (20, 1)  # no second slice after long site work
r.board(0, 0, fault=True)
r.board(0, 0)
assert r.failed and (r.methods, r.tiles) == (20, 3)


def reveal(old, idle, boarding, cost):
    # Same work trace to reveal for both. Model six covered cabin frames.
    # Synthetic first-use handles scattered through the old list, stable partition in new.
    r = Replay(cost, old)
    for _ in range(idle):
        r.idle()
    for i in range(boarding):
        r.board(6000 if i < 10 else 0, 3000)
    assert r.tiles == r.shaders == boarding
    before = r.methods
    for _ in range(6):
        r.now = 0
        r.compile(12000)
    hot = range(0, 20000, 50) if old else range(400)
    return before, r.methods, sum(i < r.methods for i in hot)


for label, idle, boarding in (("Idle then New", 200, 2), ("Quick New", 0, 30), ("Continue", 8, 18)):
    old, new = (reveal(legacy, idle, boarding, 20) for legacy in (True, False))
    assert new[2] == 400 and new[1] - new[0] <= 3600
    assert new == old if idle == 200 else new[1] < old[1]
    print(f"{label} (before cabin, reveal, priority at reveal)  old {old}  new {new}")
