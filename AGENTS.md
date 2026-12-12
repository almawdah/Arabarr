# Arabarr installation guide for AI agents

Use this guide when a user asks you to install Arabarr. Reply in the user's language. Reading this file alone does not authorize a deployment. For code changes, see [CONTRIBUTING.md](CONTRIBUTING.md).

## Check the target

1. Confirm that your terminal and Docker context point to the intended host. If you only have chat access, give the user the [Docker Compose guide](https://github.com/almawdah/Arabarr/blob/main/deploy/docker/README.md) and explain what remains to run. Never report an installation you could not verify.
2. Check `docker context show`, `docker info --format '{{.OSType}}/{{.Architecture}}'`, `docker compose version`, `id -u` and `id -g`. Use Bash, curl, Docker Engine and Compose v2 or newer on a Linux AMD64 or ARM64 host. Run on that host as a non-root user with Docker access. If a prerequisite is missing, explain it before making system changes.
3. Check `docker compose ls -a`, running and stopped containers, the destination directory and TCP port `18991`. Check for existing Arabarr containers even under a different project name. If Arabarr already exists, follow **Existing installations** below. Leave other Sonarr instances alone.
4. The default is a new `arabarr` directory under the user's home, local access only, and an empty library. Respect any paths or port the user already specified. Resolve conflicts before proceeding. On a NAS or remote server, explain how the user will reach the UI. Never publish to all interfaces, open firewall ports or change a reverse proxy without an explicit request.

## Fresh installation

Use the public image `ghcr.io/almawdah/arabarr:latest`. Docker selects the architecture. No source checkout, local build, registry sign-in or password file is needed.

Run this first block in a clean Bash session on the target. For a custom location, change the destination before running it. Keep runtime files outside the source checkout.

```bash
(
  set -eu
  umask 077
  mkdir "$HOME/arabarr"
  cd "$HOME/arabarr"
  mkdir config data data/Series
  printf 'SONARR_UID=%s\nSONARR_GID=%s\n' "$(id -u)" "$(id -g)" > .env
  curl -fsSL https://github.com/almawdah/Arabarr/releases/latest/download/compose.yaml -o compose.yaml
)
```

Stop on any error. Never overwrite an existing installation. Review the downloaded file before starting the service. Check for shell variables such as `COMPOSE_PROJECT_NAME` or `SONARR_*` that could override the defaults without printing their values. Verify the resolved project, image, mounts and port privately.

- The Compose project is `arabarr`, the service is `sonarr` and the port mapping is `127.0.0.1:18991:8989`. For an agreed alternate port, set `SONARR_PORT` in the new `.env` and adjust the checks below.
- Keep `/config` on dedicated local storage. Never reuse another Sonarr database. For existing media, use only a confirmed, mounted and writable parent directory as `SONARR_DATA_PATH` in `.env`. It maps to `/data`. Match the download client's paths and use a separate category. Do not import files, initiate downloads or manage a series folder from two instances during setup.

```bash
(
  set -eu
  cd "$HOME/arabarr"
  docker compose -f compose.yaml config --quiet
  docker compose -f compose.yaml pull sonarr
  docker compose -f compose.yaml up -d sonarr
)
```

## Verify and hand over

From the installation directory, check `docker compose ps sonarr`. Allow up to three minutes for the container to become healthy. Run `curl -fsS http://127.0.0.1:18991/ping` on the Docker host and verify that the UI opens at [http://127.0.0.1:18991](http://127.0.0.1:18991). If a check fails, report the failed step and inspect port, mount and permission issues. Preserve the configuration. Never use `down -v`, recursive permission changes or a database reset as a shortcut.

Tell the user where you installed Arabarr, how to reach it and which checks passed. On a remote host, loopback refers to the server. For example, the user can run `ssh -N -L 18991:127.0.0.1:18991 user@server` on their computer with their own SSH destination, then open the local URL while the tunnel is active.

For a new account, tell the user to run `docker compose logs sonarr | grep 'with the password'` **privately** in the installation directory. They sign in as `sonarr` and change the password under **Settings → General**. Do not run this command in the chat, request the password, or paste logs, credentials, API keys or configuration contents into a conversation.

## Existing installations

If Arabarr is already installed, report its status. Only update when the user requests an update. Use the existing project name, Compose files, environment and mounts. Back up the configuration and media before upgrading. Older Compose files may still reference `initial-password`. Keep it available while referenced. Follow the [upgrade instructions](https://github.com/almawdah/Arabarr/blob/main/deploy/docker/README.md) and repeat the health checks. The existing account remains in `/config`.
