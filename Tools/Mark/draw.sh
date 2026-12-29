#!/bin/sh
# After a change to Mark.svg or Name.svg. Needs a Mac, nothing to install.
here=$(cd "$(dirname "$0")" && pwd)
exec swift "$here/draw.swift" "$here/../.."
