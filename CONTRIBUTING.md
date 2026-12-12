# Contributing to Arabarr

Open a fork issue with the package version, selected order, a public series example, expected and actual numbering, and reproducible steps. Follow the [security policy](SECURITY.md). Discuss major changes first.

Work on a focused branch. Include tests and call out migrations. Verify TVDB defaults, platform refresh safety, episode identity, monitoring and file associations. For packaging changes, build the image from [the Docker guide](deploy/docker/README.md) and run the isolated smoke test with a non-root Docker user.

```bash
node --test scripts/import-order-tests.mjs scripts/fork-upgrade-tests.mjs scripts/release-package-tests.mjs
python3 scripts/check-package.py
python3 deploy/docker/test_entrypoint.py
python3 deploy/docker/smoke.py arabarr:0.1.0-preview.10
```

Use Node 24 and Python 3.11 or newer. These checks cover selected workflows. Run relevant .NET 10 tests for backend changes. Keep release notes in English. Review every line and submit your own work. Remove generated footers and boilerplate. Unreviewed automated submissions may be closed. See the [upstream contribution policy](https://github.com/Sonarr/Sonarr/blob/c018578e4b79ee048575c02d7a8aa2b929e4b837/CONTRIBUTING.md) for work sent upstream.

Running **Platform checks** manually builds and tests each Linux image on a native AMD64 or ARM64 runner. It verifies the architecture, startup, login, a disposable media root and persistence across restart. The tested image archives are available as workflow artifacts for three days. It has read-only repository access and does not publish images or releases.
