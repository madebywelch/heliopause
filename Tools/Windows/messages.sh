#!/bin/bash
# messages.sh LOG : prints every shader and script message of a build once, with its count, and fails when one is an error.
# "error X" comes from the shader compiler, "error CS" from C#.
set -euo pipefail
log=${1:?Usage: messages.sh LOG}
found=$(grep -E '^Shader (error|warning)|[Ee]rror:? (CS|X|BC)[0-9]+|: (error|warning) (CS|X)[0-9]+|^(Compute )?[Ss]hader .*(error|warning)|Desired shader compiler platform' "$log" | sort | uniq -c | sort -rn || true)
[[ -z "$found" ]] || printf '%s\n' "$found"
! printf '%s\n' "$found" | grep -qiE '(shader error|error:? (CS|X|BC)[0-9]+)'
