# Changelog

Release metadata lives in [releases/manifest.json](releases/manifest.json).
The package builder generates in-app history and release notes from that manifest.
These entries describe development milestones. Public builds may start at a later milestone.

## 0.1.0-preview.11

### New

- Use Sonarr v5 first-run sign-in. Fresh installations generate a password for the sonarr account and show it in the container logs.

### Fixed

- Remove the required password file and authentication overrides from the default Docker deployment. Existing accounts retain their credentials.

## 0.1.0-preview.10

### New

- Add native Linux ARM64 images alongside AMD64 under the same Docker tags.

### Fixed

- Let Docker Compose select the image for the host architecture, including on ARM64 NAS devices.

## 0.1.0-preview.9

### New

- Provide a standalone source build with Arabic and English setup guides and authenticated local access by default.

### Fixed

- Update Microsoft.Bcl.Cryptography and the ASP.NET Core runtime to 10.0.16 for GHSA-jhxf-6qff-p2jg.

## 0.1.0-preview.8

### Fixed

- Include TVDB alternate-title results in scheduled episode and season searches so Sonarr can compare all matching editions before selecting a release.

## 0.1.0-preview.7

### Fixed

- Include TVDB alternate-title results when a user starts an automatic search so Sonarr can compare the quality and Custom Format scores of all matching editions.

## 0.1.0-preview.6

### Fixed

- Show releases listed under TVDB alternate titles in interactive searches even when the usual title returns results. This lets users compare different editions of the same episode.

## 0.1.0-preview.5

### New

- Save TVDB alternate titles automatically when adding or refreshing a series.
- Try alternate titles for Standard episode and season searches when a compatible indexer returns no results for the usual search.

### Fixed

- Recognize unambiguous TVDB alternate titles in releases and downloaded files, using the selected episode order and the existing import rules.
- Display the entire fork release history in English.

## 0.1.0-preview.4

### New

- Added HilalPlay and STARZPLAY episode orders, with automatic series lookup and manual edition selection when needed.
- Read seasons and all episode pages from the public catalogs, using the Bahrain catalog for STARZPLAY.

### Fixed

- Validate the HilalPlay or STARZPLAY catalog before saving an episode order change. The previous order is retained if the catalog cannot be fetched.

## 0.1.0-preview.3

### New

- Added a per-indexer **Release Title Search** option for Standard episodes and seasons. It searches by title and `SxxEyy` or `Sxx` without TV metadata filters.

### Fixed

- Find platform releases that indexers miss when filtering by season and episode. The option is disabled by default. Sonarr continues to handle matching, quality, monitoring, and downloads through its existing rules. [Usage and limitations](docs/indexer-search.md)

## 0.1.0-preview.2

### New

- Find Shahid series automatically using the original title and TVDB translations, with a choice when multiple editions match.

### Fixed

- Use the complete Shahid season catalog when a supplemental free-episodes list has the same ID. This fixes adding Uzak Şehir and other affected series.
- Keep translated titles for the same platform ID so the Arabic title can be matched. Reject incomplete or conflicting catalogs and only select a search result automatically after all discovery pages return a clear match.

## 0.1.0-preview.1

### New

- Choose Shahid, Noor Play, or Prime Video episode ordering per series. TVDB supplies the series metadata.
- Find Noor Play and Prime Video series IDs automatically, with manual edition selection when the match is ambiguous.
- Keep the last successful episode catalog and preserve episode identity, monitoring, and file links.
- Run and update the Linux amd64 container through Docker Compose, with NFS configuration and release notes available in Sonarr.

### Fixed

- Support single-season Prime Video series that have no season selector.
- Show why adding a series failed in a persistent message.
- Prevent late lookup results from overriding the selected edition or automatically choosing an ambiguous match.
