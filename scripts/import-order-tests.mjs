import assert from 'node:assert/strict';
import test from 'node:test';
import resolveImportSeriesOrder from '../frontend/src/AddSeries/ImportSeries/Import/resolveImportSeriesOrder.ts';

for (const order of ['noorplay:', 'noorplay:238699', 'primevideo:', 'primevideo:0TCNXRHCBYDPA4KMPAVPR16ZEM', 'shahid:891580', 'hilalplay:', 'hilalplay:the-circle', 'starzplay:', 'starzplay:702417960125']) {
  test(`import preserves ${order} while its platform lookup is pending or complete`, () => {
    assert.equal(resolveImportSeriesOrder(order, ['official'], 288984, 288984), order);
  });
}

test('changing the matched TVDB series clears its old platform identity', () => {
  assert.equal(resolveImportSeriesOrder('noorplay:238699', ['official'], 288984, 455800), 'official');
});

test('default TVDB order remains unchanged', () => {
  assert.equal(resolveImportSeriesOrder('official', ['official'], 288984, 288984), 'official');
});

test('unsupported TVDB orders still reset', () => {
  assert.equal(resolveImportSeriesOrder('dvd', ['official'], 288984, 288984), 'official');
});
