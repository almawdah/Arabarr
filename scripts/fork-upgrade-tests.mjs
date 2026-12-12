import assert from 'node:assert/strict';
import test from 'node:test';
import { getForkUpgradeNotice, rememberForkVersion } from '../frontend/src/Utilities/State/forkUpgradeNotice.ts';

function memory() {
  const values = new Map();
  return { getItem: (key) => values.get(key) ?? null, setItem: (key, value) => values.set(key, value) };
}

test('a fresh install is recorded without claiming an upgrade', () => {
  const store = memory();
  assert.deepEqual(getForkUpgradeNotice('5.0.0.1', '', true, () => store), { isUpdated: false });
  assert.deepEqual(getForkUpgradeNotice('5.0.0.2', '', true, () => store), { isUpdated: true, prevVersion: '5.0.0.1' });
});
test('a release remains unacknowledged until the native modal is closed', () => {
  const store = memory();
  rememberForkVersion('5.0.0.1', '', () => store);
  assert.equal(getForkUpgradeNotice('5.0.0.2', '', true, () => store).isUpdated, true);
  assert.equal(getForkUpgradeNotice('5.0.0.2', '', true, () => store).isUpdated, true);
  rememberForkVersion('5.0.0.2', '', () => store);
  assert.deepEqual(getForkUpgradeNotice('5.0.0.2', '', true, () => store), { isUpdated: false });
});
test('an ordinary upstream install does not read or change fork state', () => {
  assert.deepEqual(getForkUpgradeNotice('5.0.0.1', '', false, () => { throw new Error('must not access storage'); }), { isUpdated: false });
});
test('blocked browser storage does not break startup or modal closure', () => {
  const blocked = () => { throw new Error('storage blocked'); };
  assert.deepEqual(getForkUpgradeNotice('5.0.0.1', '', true, blocked), { isUpdated: false });
  assert.doesNotThrow(() => rememberForkVersion('5.0.0.1', '', blocked));
});
test('separate URL bases do not share version acknowledgements', () => {
  const store = memory();
  rememberForkVersion('5.0.0.1', '/one', () => store);
  assert.deepEqual(getForkUpgradeNotice('5.0.0.2', '/two', true, () => store), { isUpdated: false });
  assert.equal(getForkUpgradeNotice('5.0.0.2', '/one', true, () => store).isUpdated, true);
});
