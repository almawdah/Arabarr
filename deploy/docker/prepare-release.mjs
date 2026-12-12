import { mkdirSync, readFileSync, writeFileSync } from 'node:fs';
import path from 'node:path';

function fail(message) { throw new Error(message); }
function assemblyVersion(value) {
  if (typeof value !== 'string' || !/^\d+\.\d+\.\d+\.\d+$/.test(value) || value.split('.').some((n) => Number(n) > 65534)) {
    fail('Assembly version must contain four valid numeric components.');
  }
}

try {
  const [input, destination, expectedVersion] = process.argv.slice(2);
  if (!input || !destination) { fail('Usage: prepare-release.mjs manifest.json output-dir [expected-version]'); }
  const manifest = JSON.parse(readFileSync(input, 'utf8'));
  const { version, branch, upstreamCommit, updates } = manifest;
  if (typeof version !== 'string' || !/^\d+\.\d+\.\d+(?:-[0-9A-Za-z.-]+)?$/.test(version)) { fail('Invalid image release version.'); }
  if (expectedVersion && expectedVersion !== version) { fail('Image tag does not match the release manifest.'); }
  assemblyVersion(manifest.assemblyVersion);
  if (typeof branch !== 'string' || !/^[a-z0-9-]+$/.test(branch)) { fail('Invalid fork branch.'); }
  if (typeof upstreamCommit !== 'string' || !/^[0-9a-f]{40}$/.test(upstreamCommit)) { fail('A full upstream commit is required.'); }
  if (!Array.isArray(updates) || updates.length === 0 || updates[0].version !== manifest.assemblyVersion) { fail('Release history must start with the packaged assembly version.'); }
  const seen = new Set();
  for (const update of updates) {
    assemblyVersion(update.version);
    if (seen.has(update.version)) { fail('Duplicate release version.'); }
    seen.add(update.version);
    if (update.branch !== branch || !Number.isFinite(Date.parse(update.releaseDate))) { fail('Release branch/date is invalid.'); }
    for (const kind of ['new', 'fixed']) {
      if (!Array.isArray(update.changes?.[kind]) || update.changes[kind].some((text) => typeof text !== 'string' || !text.trim())) {
        fail('Release changes must be arrays of nonempty text.');
      }
      if (update.changes[kind].some((text) => /\p{Script=Arabic}/u.test(text))) {
        fail(`Release notes must be written in English (${update.version}).`);
      }
    }
  }
  const output = path.resolve(destination);
  mkdirSync(path.join(output, 'bin'), { recursive: true });
  const metadata = [
    `PackageVersion=${version}`, 'PackageAuthor=Arabarr',
    'PackageGlobalMessage=Experimental platform-ordering fork. Install updates using Docker Compose.',
    'UpdateMethod=Docker', 'UpdateMethodMessage=Build the reviewed source or pull its matching image and recreate the service with Docker Compose.',
    `Branch=${branch}`, `ReleaseVersion=${version}`, '',
  ].join('\n');
  writeFileSync(path.join(output, 'package_info'), metadata);
  writeFileSync(path.join(output, 'assembly-version'), manifest.assemblyVersion + '\n');
  writeFileSync(path.join(output, 'bin', 'release_info'), `ReleaseVersion=${version}\nBranch=${branch}\n`);
  writeFileSync(path.join(output, 'bin', 'fork-release-history.json'), JSON.stringify(updates, null, 2) + '\n');
  const changes = updates[0].changes;
  const notes = [`# ${version}`, '', `Native version: ${manifest.assemblyVersion}`, `Upstream: Sonarr/Sonarr@${upstreamCommit}`, '',
    '## New', '', ...changes.new.map((text) => `- ${text}`), '', '## Fixed', '', ...changes.fixed.map((text) => `- ${text}`), '',
    'Update through Docker Compose using the matching build. Back up configuration before upgrading.', ''];
  writeFileSync(path.join(output, 'release-notes.md'), notes.join('\n'));
  process.stdout.write(`Prepared release ${version} (${manifest.assemblyVersion}).\n`);
} catch (error) {
  process.stderr.write(`Release preparation failed: ${error.message}\n`);
  process.exitCode = 1;
}
