#!/bin/sh
# Run ass2bdnxml with its private native libraries, without leaking them into
# the long-lived .NET server environment. Only the renderer subprocess sees
# this LD_LIBRARY_PATH.
set -eu
unset TRIM_API_TOKEN

SCRIPT_DIR=$(CDPATH= cd -- "$(dirname -- "$0")" && pwd)
LIB_DIR="${SCRIPT_DIR}/lib"

if [ -n "${LD_LIBRARY_PATH:-}" ]; then
    LD_LIBRARY_PATH="${LIB_DIR}:${LD_LIBRARY_PATH}"
else
    LD_LIBRARY_PATH="${LIB_DIR}"
fi
export LD_LIBRARY_PATH

exec "${SCRIPT_DIR}/ass2bdnxml" "$@"
