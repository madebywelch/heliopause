"""Measure compiler CPU on a shared Mac. Restart only if a row kills or hangs Unity."""
import os
from pathlib import Path
import signal
import subprocess
import sys
import time

out = Path(os.environ["OUT"]).resolve()
editor, project = sys.argv[1:]
rows = 15


def cpu(parent):
    # Darwin ps time is accumulated user + system time, to hundredths.
    data = subprocess.check_output(["/bin/ps", "-axww", "-o", "pid=,ppid=,time=,comm="],
                                   text=True, errors="replace", timeout=10)
    workers = {}
    for line in data.splitlines():
        fields = line.split(None, 3)
        if len(fields) != 4 or fields[1] != str(parent) or "UnityShaderCompiler" not in fields[3]:
            continue
        seconds = 0
        for part in fields[2].split(":"):
            seconds = 60 * seconds + float(part)
        workers[fields[0]] = seconds
    return workers


def wait_file(process, path, limit):
    deadline = time.monotonic() + limit
    while not path.exists():
        if process.poll() is not None:
            return "exited"
        if time.monotonic() >= deadline:
            return "timeout"
        time.sleep(.05)
    return "ready"


def run(skip):
    log = out / f"horizon-{skip}.log"
    command = [sys.executable, "-B", "Tools/Tests/guarded_unity.py", editor, "-batchmode",
               "-nographics", "-quit", "-projectPath", project, "-logFile", str(log),
               "-executeMethod", "Heliopause.HorizonCompile.Run"]
    env = dict(os.environ, HORIZON_SKIP=str(skip), OUT=str(out), HELIOPAUSE_SHARED="1")
    process = subprocess.Popen(command, env=env, start_new_session=True)
    try:
        for row in range(skip + 1, rows + 1):
            start = out / f"row{row}.start"
            end = out / f"row{row}.end"
            status = wait_file(process, start, 900 if row == skip + 1 else 60)
            if status != "ready":
                if log.exists():
                    print(log.read_text(errors="replace")[-4000:])
                raise SystemExit(f"Unity {status} before row {row}")
            editor_pid, label = start.read_text().split(" ", 1)
            before = cpu(editor_pid)
            limit = 120
            start.with_suffix(".start.ack").touch()
            status = wait_file(process, end, limit)
            after = cpu(editor_pid)
            cost = sum(value - before.get(pid, 0) for pid, value in after.items())
            result = end.read_text() if status == "ready" else status
            if not after or before.keys() - after.keys():
                result += " incomplete-worker-data"
            line = f"HORIZON shared {row} {label} {result} cpu_s={cost:.2f}"
            print(line, flush=True)
            with (out / "horizon.log").open("a") as report:
                print(line, file=report)
            if status != "ready":
                return row
            end.with_suffix(".end.ack").touch()
        process.wait(timeout=120)
        return rows
    finally:
        if process.poll() is None:
            os.killpg(process.pid, signal.SIGKILL)
            process.wait()


completed = 0
while completed < rows:
    completed = run(completed)
