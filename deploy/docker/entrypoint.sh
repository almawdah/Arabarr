#!/bin/sh
set -eu

config_dir=${SONARR_CONFIG_DIR:-/config}
if [ ! -d "$config_dir" ] || [ ! -w "$config_dir" ]; then
    echo "Sonarr config directory must already exist and be writable by the configured UID:GID: $config_dir" >&2
    exit 1
fi
if ! config_probe=$(mktemp "$config_dir/.sonarr-write-check.XXXXXX"); then
    echo "Sonarr cannot write its config directory: $config_dir" >&2
    exit 1
fi
rm -f "$config_probe"

if [ -n "${SONARR__AUTH__INITIALPASSWORD_FILE:-}" ]; then
    if [ -n "${SONARR__AUTH__INITIALPASSWORD:-}" ]; then
        echo "Set only one initial password source: environment or secret file." >&2
        exit 1
    fi
    if [ ! -r "$SONARR__AUTH__INITIALPASSWORD_FILE" ]; then
        echo "The initial password secret file must be readable by the configured UID:GID." >&2
        exit 1
    fi
    SONARR__AUTH__INITIALPASSWORD=$(cat "$SONARR__AUTH__INITIALPASSWORD_FILE")
    case "$SONARR__AUTH__INITIALPASSWORD" in
        *[![:space:]]*) ;;
        *) echo "The initial password secret file must not be empty or whitespace." >&2; exit 1 ;;
    esac
    export SONARR__AUTH__INITIALPASSWORD
fi

if [ "$#" -gt 0 ]; then
    exec "$@"
fi
exec dotnet /opt/sonarr/bin/Sonarr.dll -nobrowser "-data=$config_dir"
