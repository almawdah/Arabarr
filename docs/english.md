# Arabarr

[العربية](../README.md) · [Installation](../deploy/docker/README.md) · [Changes](../CHANGELOG.md)

The [latest release](https://github.com/almawdah/Arabarr/releases/latest) includes a ready-to-run Compose file for `ghcr.io/almawdah/arabarr:latest` on Linux AMD64.

An unofficial Sonarr v5 fork for series whose streaming editions use different episode numbers. A 30-episode season may be split into 90 shorter episodes. Pick the catalogue matching your files in **Episode Order** when adding the series. Each episode can then be monitored, searched and imported separately.

TVDB remains the default. Shahid, Noor Play, Prime Video, HilalPlay and STARZPLAY are experimental. Check the selected edition, dubbing and episode count. Prime Video depends on server location. STARZPLAY currently uses the Bahrain catalogue and estimates availability from first observation. Catalogue access can change. A previous successful catalogue may be retained during a disruption.

The platform supplies numbering. It does not supply video or guarantee that a release matches that edition. Configure your own authorized indexers and download client. Test an interactive search before monitoring a whole season. For compatible indexers missing results, try **Settings → Indexers → Show Advanced → Release Title Search**. It uses text queries for Standard shows. Alternate titles can increase request volume.

Start with fresh storage and a separate download category. Never share the configuration database or let two instances manage the same series folder. Use this repository for fork issues and read the [security policy](../SECURITY.md) before reporting.
