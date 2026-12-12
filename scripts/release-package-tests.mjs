import assert from 'node:assert/strict';
import { spawnSync } from 'node:child_process';
import { mkdtempSync, writeFileSync, readFileSync, rmSync } from 'node:fs';
import { tmpdir } from 'node:os';
import path from 'node:path';
import test from 'node:test';

const manifest = {
  version: '0.1.0-preview.1', assemblyVersion: '5.0.0.1', branch: 'platform-preview',
  upstreamCommit: 'c018578e4b79ee048575c02d7a8aa2b929e4b837',
  updates: [{ version: '5.0.0.1', branch: 'platform-preview', releaseDate: '2026-11-04T00:00:00Z', changes: { new: ['Release test'], fixed: ['Single-season catalogue'] } }],
};

function run(value, expected = '0.1.0-preview.1') {
  const dir = mkdtempSync(path.join(tmpdir(), 'sonarr-release-'));
  writeFileSync(path.join(dir, 'manifest.json'), JSON.stringify(value));
  const result = spawnSync(process.execPath, ['deploy/docker/prepare-release.mjs', path.join(dir, 'manifest.json'), path.join(dir, 'out'), expected], { encoding: 'utf8' });
  return { dir, result, read: (file) => readFileSync(path.join(dir, 'out', file), 'utf8') };
}

test('release metadata uses Docker updates and preserves exact fork changes and identity', () => {
  const r = run(manifest);
  try {
    assert.equal(r.result.status, 0, r.result.stderr);
    assert.match(r.read('package_info'), /^UpdateMethod=Docker$/m);
    assert.match(r.read('package_info'), /^PackageVersion=0\.1\.0-preview\.1$/m);
    assert.match(r.read('bin/release_info'), /^Branch=platform-preview$/m);
    assert.equal(r.read('assembly-version').trim(), '5.0.0.1');
    assert.deepEqual(JSON.parse(r.read('bin/fork-release-history.json')), manifest.updates);
  } finally { rmSync(r.dir, { recursive: true, force: true }); }
});

for (const [name, change, expected] of [
  ['mismatched image tag', {}, '0.2.0'],
  ['unsafe branch', { branch: 'preview\nUpdateMethod=BuiltIn' }],
  ['invalid assembly version', { assemblyVersion: 'not-a-version' }],
  ['missing release notes', { updates: [] }],
  ['mismatched release history', { assemblyVersion: '5.0.0.2' }],
  ['missing upstream reference', { upstreamCommit: '' }],
]) {
  test(`release preparation rejects ${name}`, () => {
    const r = run({ ...manifest, ...change }, expected);
    try { assert.notEqual(r.result.status, 0); }
    finally { rmSync(r.dir, { recursive: true, force: true }); }
  });
}

test('release preparation rejects Arabic notes in older releases', () => {
  const history = [
    ...manifest.updates,
    { ...manifest.updates[0], version: '5.0.0.0', changes: { new: [], fixed: ['ملاحظات الإصدار'] } },
  ];
  const r = run({ ...manifest, updates: history });
  try {
    assert.notEqual(r.result.status, 0);
    assert.match(r.result.stderr, /release notes must be written in English/i);
  } finally { rmSync(r.dir, { recursive: true, force: true }); }
});
