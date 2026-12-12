# Arabarr

[العربية](../README.md) · [Installation](../deploy/docker/README.md) · [Changes](../CHANGELOG.md)

The [latest release](https://github.com/almawdah/Arabarr/releases/latest) includes a ready-to-run Compose file for `ghcr.io/almawdah/arabarr:latest` on Linux. Docker automatically selects the AMD64 or ARM64 image for your host.

## Install with an AI agent

Paste this into an agent with terminal access to the target machine. Include your preferred installation path or port if needed.

```text
Install Arabarr on this host with Docker Compose. Follow the project instructions at
https://raw.githubusercontent.com/almawdah/Arabarr/main/AGENTS.md
Check for an existing installation first. Leave my other Sonarr instances and media untouched.
Verify the service and tell me how to open it and sign in without displaying the password here.
```

[Review the agent instructions](../AGENTS.md). For a remote server, ask how to reach the UI from your computer. Keep credentials and API keys private.

## Episode ordering

Arabarr is an independent Sonarr v5 fork that lets you choose the episode order for each series based on the streaming edition you use. A 30-episode season may be split into 90 shorter episodes. Pick the catalogue matching your files in **Episode Order** when adding the series. Each episode can then be monitored, searched and imported separately.

TVDB is the default. You can also choose Shahid, Noor Play, Prime Video, HilalPlay or STARZPLAY. Check the selected edition, dubbing and episode count. Prime Video depends on server location. STARZPLAY currently uses the Bahrain catalogue and estimates availability from first observation. Catalogue access can change. A previous successful catalogue may be retained during a disruption.

The platform supplies numbering. It does not supply video or guarantee that a release matches that edition. Configure your own authorized indexers and download client. Test an interactive search before monitoring a whole season. For compatible indexers missing results, try **Settings → Indexers → Show Advanced → Release Title Search**. It uses text queries for Standard shows. Alternate titles can increase request volume.

Start with fresh storage and a separate download category. Never share the configuration database or let two instances manage the same series folder. Use this repository for fork issues and read the [security policy](../SECURITY.md) before reporting.
