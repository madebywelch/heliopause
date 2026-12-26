"""Run the shell harness's batch editor under the shared verification lock."""
import os
import sys

import verify


def main(command):
    if not command or "-batchmode" not in command:
        raise SystemExit("Expected a Unity batch command.")
    with verify.unity_slot() as fd:
        # Keep the PID that the shell targets on cancellation and timeout.
        if fd is not None:
            os.set_inheritable(fd, True)
        os.execvp(command[0], command)


if __name__ == "__main__":
    try:
        main(sys.argv[1:])
    except (OSError, RuntimeError) as error:
        sys.exit(f"Cannot start Unity. {error}")
