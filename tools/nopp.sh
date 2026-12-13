#!/bin/sh
# Pass-through "preprocessor" for windres: prints the input file (last argument).
for a; do last="$a"; done
cat "$last"
