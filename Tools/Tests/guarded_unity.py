"""Run the shell harness's batch editor under the shared verification lock."""
import os
from pathlib import Path
import sys

import verify


def main(command):
    if not command or "-batchmode" not in command:
        raise SystemExit("Expected a Unity batch command.")
    if "-projectPath" not in command[:-1]:
        raise SystemExit("Expected -projectPath with a disposable project.")
    search = Path(command[command.index("-projectPath") + 1]) / verify.SEARCH
    with verify.unity_slot() as fd:
        # The shell runners copy their projects without verify.mirror, which writes the same line.
        search.parent.mkdir(exist_ok=True)
        search.write_text("indexOnEditorStartup = false\n")
        # Keep the PID that the shell targets on cancellation and timeout.
        if fd is not None:
            os.set_inheritable(fd, True)
        os.execvp(command[0], command)


if __name__ == "__main__":
    try:
        main(sys.argv[1:])
    except (OSError, RuntimeError) as error:
        sys.exit(f"Cannot start Unity. {error}")
