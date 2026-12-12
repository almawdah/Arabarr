export default function resolveImportSeriesOrder(
  order: string,
  availableOrders: readonly string[],
  previousTvdbId?: number,
  tvdbId?: number
) {
  if (!tvdbId || !order) {
    return order;
  }

  const external = ['shahid:', 'noorplay:', 'primevideo:', 'hilalplay:', 'starzplay:'].some(
    (prefix) => order.startsWith(prefix)
  );

  if (external) {
    return previousTvdbId && previousTvdbId !== tvdbId ? 'official' : order;
  }

  return availableOrders.includes(order) ? order : 'official';
}
