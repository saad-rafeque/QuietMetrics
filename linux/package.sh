#!/bin/sh
# Builds dist/QuietMetrics-linux.zip. Needs zip and glib-compile-schemas.
set -eu
cd "$(dirname "$0")"
uuid=quietmetrics@saad-rafeque.github.io
work=$(mktemp -d)
trap 'rm -rf "$work"' EXIT
cp -R "$uuid/." "$work"
cp ../LICENSE "$work"
glib-compile-schemas --strict "$work/schemas"
mkdir -p ../dist
rm -f ../dist/QuietMetrics-linux.zip
out=$(cd ../dist && pwd)/QuietMetrics-linux.zip
(cd "$work" && zip -qrX "$out" .)
echo "$out"
