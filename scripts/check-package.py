"""Basic repository hygiene and documentation checks for an Arabarr source build."""
import json
import re
import subprocess
from pathlib import Path

root = Path(__file__).resolve().parents[1]
manifest = json.loads((root / 'releases/manifest.json').read_text())
version = manifest['version']
if (root / '.git').exists():
    names = subprocess.check_output(['git', 'ls-files', '-z'], cwd=root).decode().strip('\0').split('\0')
else:
    names = [str(p.relative_to(root)) for p in root.rglob('*') if p.is_file() or p.is_symlink()]

for name in names:
    path = root / name
    parts = {p.lower() for p in Path(name).parts}
    if path.is_symlink() or parts & {'.git', '.codex', '.claude', 'graphify-out', 'backups', 'secrets'}:
        raise SystemExit(f'Local-only path: {name}')
    if name != 'deploy/.env.example' and re.fullmatch(
        r'\.env.*|.*\.env|initial-password|config\.xml|.*\.(?:db(?:-.*)?|sqlite.*|p12|pfx|pem|key|log)', path.name, re.I
    ):
        raise SystemExit(f'Possible runtime data: {name}')

for name in ['compose.yaml', 'deploy/compose.yaml', 'deploy/compose.synology.yaml']:
    if re.search(r'^\s*platform\s*:', (root / name).read_text(), re.M):
        raise SystemExit(f'Compose must select the host architecture automatically in {name}')

for name in ['Dockerfile', 'compose.yaml', 'deploy/compose.yaml', 'deploy/compose.synology.yaml', 'deploy/compose.local.yaml']:
    if re.search(r'SONARR__AUTH__|sonarr_initial_password|initial-password', (root / name).read_text(), re.I):
        raise SystemExit(f'Default deployment must use native Sonarr authentication in {name}')

for name in ['Dockerfile', 'deploy/compose.local.yaml', 'deploy/.env.example',
             'deploy/docker/smoke.py', 'CONTRIBUTING.md', 'CHANGELOG.md']:
    if version not in (root / name).read_text():
        raise SystemExit(f'Check version in {name}')
for name in ['AGENTS.md', 'README.md', 'UPSTREAM.md', 'SECURITY.md', 'CHANGELOG.md', 'CONTRIBUTING.md',
             'deploy/docker/README.md', 'docs/english.md', 'docs/platform-ordering.md', 'docs/indexer-search.md']:
    path = root / name
    for link in re.findall(r'\]\(([^)]+)\)', path.read_text()):
        if link.startswith(('https://', 'http://', '#')):
            continue
        target = (path.parent / link.split('#')[0]).resolve()
        if not target.is_relative_to(root) or not target.exists():
            raise SystemExit(f'Broken link in {name}: {link}')
print(f'Package checks passed for {version} ({len(names)} files).')
