#!/bin/sh
# Run mkvmerge with only its private libraries and a fixed UTF-8 locale.
set -eu
unset TRIM_API_TOKEN

LC_ALL=C.UTF-8
LANG=C.UTF-8
export LC_ALL LANG

SCRIPT_DIR=$(CDPATH= cd -- "$(dirname -- "$0")" && pwd)
export LOCPATH="${SCRIPT_DIR}/mkvtoolnix/locale"
LD_LIBRARY_PATH="${SCRIPT_DIR}/mkvtoolnix/lib"
export LD_LIBRARY_PATH

exec "${SCRIPT_DIR}/mkvtoolnix/mkvmerge" --command-line-charset UTF-8 --output-charset UTF-8 "$@"
