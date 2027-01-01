#!/bin/bash
# test.sh : the checks of update, break and repair. test.sh windows builds the same checks for Windows and says where they lie.
set -euo pipefail
cd "$(dirname "$0")"
HELIOPAUSE_ACCOUNT_ISSUER=http://127.0.0.1:8765 cargo test --locked --lib real_issuer_ignores_environment
# The launchers in tests/starter.rs open windows and listen to clicks, so one after the other.
cargo test --locked --features publish,sample -- --test-threads=1
if [[ "${1:-}" == windows ]]; then
    export CARGO_TARGET_X86_64_PC_WINDOWS_GNULLVM_LINKER=x86_64-w64-mingw32-clang CARGO_TARGET_X86_64_PC_WINDOWS_GNULLVM_RUSTFLAGS='-C target-feature=+crt-static'
    cargo test --locked --no-run --features sample --target x86_64-pc-windows-gnullvm
fi
