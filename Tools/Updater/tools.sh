#!/bin/bash
# tools.sh FOLDER : puts Rust and llvm-mingw into FOLDER, from their makers, and nothing anywhere else.
# Afterwards: source FOLDER/env
set -euo pipefail
folder=${1:?tools.sh FOLDER}; mkdir -p "$folder/dl"; folder=$(cd "$folder" && pwd -P)
mingw=20261215
export CARGO_HOME="$folder/cargo" RUSTUP_HOME="$folder/rustup"
curl --proto '=https' --tlsv1.2 -sSf https://sh.rustup.rs -o "$folder/dl/rustup-init.sh"
sh "$folder/dl/rustup-init.sh" -y --no-modify-path --profile minimal --target x86_64-pc-windows-gnullvm,aarch64-apple-darwin
curl --proto '=https' -sSfL -o "$folder/dl/mingw.tar.xz" "https://github.com/mstorsjo/llvm-mingw/releases/download/$mingw/llvm-mingw-$mingw-ucrt-macos-universal.tar.xz"
mkdir -p "$folder/mingw"; tar xJf "$folder/dl/mingw.tar.xz" -C "$folder/mingw" --strip-components 1
cat > "$folder/env" <<ENV
export CARGO_HOME="$folder/cargo" RUSTUP_HOME="$folder/rustup" PATH="$folder/cargo/bin:\$PATH:$folder/mingw/bin"
ENV
echo "Ready. Now: source $folder/env"
