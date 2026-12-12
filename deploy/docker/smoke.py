#!/usr/bin/env python3
"""Exercise a local image with disposable local data, without exposing credentials."""

import argparse
import json
import os
from pathlib import Path
import re
import subprocess
import tempfile
import time
import urllib.error
import urllib.request
import urllib.parse
import uuid
import wave
import xml.etree.ElementTree as ET


def docker(*args):
    result = subprocess.run(
        ["docker", *args], capture_output=True, text=True, check=False,
    )
    if result.returncode:
        # Docker commands contain no secret values. Application logs stay private.
        raise RuntimeError(f"docker {args[0]} failed: {result.stderr.strip()}")
    return result.stdout.strip()


def check(condition, message):
    if not condition:
        raise RuntimeError(message)


def request(base, path, api_key=None, data=None):
    headers = {"X-Api-Key": api_key} if api_key else {}
    if data is not None:
        headers["Content-Type"] = "application/json"
    req = urllib.request.Request(
        base + path, headers=headers,
        data=json.dumps(data).encode() if data is not None else None,
    )
    with urllib.request.urlopen(req, timeout=10) as response:
        return response.read()


def wait_ready(name, base):
    deadline = time.monotonic() + 180
    while time.monotonic() < deadline:
        state = json.loads(docker("inspect", "--format", "{{json .State}}", name))
        check(state["Running"], "temporary container exited during startup; inspect its protected logs locally")
        try:
            if request(base, "/ping"):
                return
        except (OSError, urllib.error.URLError):
            pass
        time.sleep(1)
    raise RuntimeError("native /ping did not become ready within 180 seconds")


def main():
    parser = argparse.ArgumentParser(description=__doc__)
    parser.add_argument("image")
    parser.add_argument("--version", default="0.1.0-preview.11")
    parser.add_argument("--assembly-version", default="5.0.0.11")
    parser.add_argument("--branch", default="platform-preview")
    parser.add_argument("--url-base", default="")
    parser.add_argument("--architecture", choices=("amd64", "arm64"))
    args = parser.parse_args()
    check(os.getuid() != 0, "run this smoke test as the normal host user to exercise non-root operation")
    platform = docker("image", "inspect", "--format", "{{.Os}}/{{.Architecture}}", args.image)
    if args.architecture:
        check(platform == f"linux/{args.architecture}", f"unexpected image platform {platform}")
    name = "sonarr-packaging-smoke-" + uuid.uuid4().hex[:12]
    with tempfile.TemporaryDirectory(prefix="sonarr-packaging-smoke-") as temp:
        root = Path(temp)
        config = root / "config"
        data = root / "data"
        library = data / "media" / "tv"
        config.mkdir()
        library.mkdir(parents=True)
        audio = data / "probe.wav"
        with wave.open(str(audio), "wb") as stream:
            stream.setparams((1, 2, 8000, 8000, "NONE", "not compressed"))
            stream.writeframes(b"\0\0" * 8000)
        try:
            docker(
                "run", "--detach", "--pull=never", "--name", name,
                "--user", f"{os.getuid()}:{os.getgid()}", "--init", "--read-only",
                "--cap-drop=ALL", "--security-opt=no-new-privileges:true",
                "--tmpfs", "/tmp:rw,noexec,nosuid,size=512m,mode=1777",
                "--publish", "127.0.0.1::8989",
                "--mount", f"type=bind,src={config},dst=/config",
                "--mount", f"type=bind,src={data},dst=/data",
                "--env", f"SONARR__SERVER__URLBASE={args.url_base}",
                args.image,
            )
            address = docker("port", name, "8989/tcp").splitlines()[0]
            base = "http://" + address + args.url_base.rstrip("/")
            wait_ready(name, base)
            if args.architecture:
                machine, elf_id = {"amd64": ("x86_64", "62"), "arm64": ("aarch64", "183")}[args.architecture]
                check(docker("exec", name, "uname", "-m") == machine, "unexpected runtime architecture")
                # ELF e_machine is a two-byte field at offset 18 on both Linux targets.
                for binary in ("ffprobe", "libMono.Unix.so"):
                    actual = docker("exec", name, "od", "-An", "-tu2", "-j18", "-N2", "/opt/sonarr/bin/" + binary)
                    check(actual == elf_id, f"{binary} does not match {platform}")
                print(f"PASS: {platform} image, runtime and native media libraries")
            # /ping can respond before the first user has been created.
            deadline = time.monotonic() + 90
            # Read the generated credential in memory only. Never print startup logs in CI.
            generated = re.compile(r"created 'sonarr' with the password: ([A-Za-z0-9]+)")
            while not (match := generated.search(docker("logs", name))):
                check(time.monotonic() < deadline, "native first-run credential missing from container logs")
                time.sleep(1)
            api_key = ET.parse(config / "config.xml").findtext("ApiKey")
            check(bool(api_key), "native configuration did not persist an API key")
            status = json.loads(request(base, "/api/v3/system/status", api_key))
            check(status["version"] == args.assembly_version, "assembly version differs from release metadata")
            check(status["packageVersion"] == args.version, "native package version differs from image release")
            check(status["packageUpdateMechanism"].lower() == "docker", "native package update mechanism is not Docker")
            check(status["isDocker"] and status["isLinux"], "native runtime did not detect Linux Docker")
            check(status["appData"] == "/config", "native app data path is not /config")
            check(status["startupPath"].rstrip("/") == "/opt/sonarr/bin", "native deployment topology is incorrect")
            # Check the first-run sign-in without disabling authentication.
            browser = urllib.request.build_opener(urllib.request.HTTPCookieProcessor())
            with browser.open(base + "/", timeout=10) as landing:
                check(urllib.parse.urlsplit(landing.url).path.endswith("/login"), "anonymous UI is not protected")
            credentials = urllib.parse.urlencode({
                "username": "sonarr", "password": match.group(1),
            }).encode()
            with browser.open(base + "/login", credentials, timeout=10) as signed_in:
                check("/login" not in signed_in.url, "first login did not succeed")
            with browser.open(base + "/", timeout=10) as home:
                ui = home.read()
            check(b'<div id="root"' in ui, "built UI did not load")
            bundle = re.search(rb'<script[^>]+src="([^"]*/assets/[^\"]+)"', ui)
            check(bundle is not None, "UI does not reference a compiled script bundle")
            bundle_path = bundle.group(1).decode().removeprefix(args.url_base)
            with browser.open(base + bundle_path, timeout=10) as script:
                check("javascript" in script.headers.get_content_type() and len(script.read()) > 1000,
                      "compiled UI script is missing")
            check(len(request(base, "/Content/Fonts/fonts.css")) > 0, "static UI fonts stylesheet is missing")
            updates = json.loads(request(base, "/api/v3/update", api_key))
            check(any(item["version"] == args.assembly_version and item["installed"] for item in updates),
                  "native update history does not mark the packaged fork release as installed")
            check(all(item["branch"] == args.branch for item in updates),
                  "native update history contains a different release channel")
            added = json.loads(request(base, "/api/v3/rootfolder", api_key, {"path": "/data/media/tv"}))
            check(added["path"] == "/data/media/tv", "native root folder creation failed")
            check(added.get("accessible") and (added.get("freeSpace") or 0) > 0,
                  "native Unix disk provider could not inspect the mounted library")
            probe = json.loads(docker(
                "exec", name, "/opt/sonarr/bin/ffprobe", "-v", "quiet",
                "-show_format", "-of", "json", "/data/probe.wav",
            ))
            check(probe["format"]["format_name"] == "wav", "bundled ffprobe could not read local media")
            docker("exec", name, "sh", "-c",
                   "ln /data/probe.wav /data/media/tv/probe-link.wav && cmp /data/probe.wav /data/media/tv/probe-link.wav")
            check(audio.stat().st_ino == (library / "probe-link.wav").stat().st_ino,
                  "common /data mount did not preserve hardlinks")
            docker("restart", "--time", "45", name)
            # Docker may allocate another ephemeral host port on restart.
            address = docker("port", name, "8989/tcp").splitlines()[0]
            base = "http://" + address + args.url_base.rstrip("/")
            wait_ready(name, base)
            check(len(generated.findall(docker("logs", name))) == 1, "password regenerated on restart")
            fresh_browser = urllib.request.build_opener(urllib.request.HTTPCookieProcessor())
            with fresh_browser.open(base + "/login", credentials, timeout=10) as response:
                check("/login" not in response.url, "original credentials failed after restart")
            folders = json.loads(request(base, "/api/v3/rootfolder", api_key))
            check(any(item["path"] == "/data/media/tv" for item in folders),
                  "native SQLite configuration did not survive restart")
            deadline = time.monotonic() + 45
            while time.monotonic() < deadline:
                health = docker("inspect", "--format", "{{.State.Health.Status}}", name)
                if health == "healthy":
                    break
                time.sleep(1)
            check(health == "healthy", "image healthcheck did not become healthy")
            docker("stop", "--time", "45", name)
            exit_code = docker("inspect", "--format", "{{.State.ExitCode}}", name)
            check(exit_code in ("0", "143"), f"shutdown did not complete cleanly (exit {exit_code})")
            print("PASS: non-root read-only runtime; health/UI; native login and restart; native release metadata/history; Unix disk + SQLite persistence; bundled ffprobe; local hardlinks; bounded shutdown")
        finally:
            subprocess.run(["docker", "rm", "--force", "--volumes", name],
                           capture_output=True, check=False)


if __name__ == "__main__":
    try:
        main()
    except (RuntimeError, OSError, ValueError, ET.ParseError, urllib.error.URLError) as error:
        raise SystemExit(str(error)) from None
