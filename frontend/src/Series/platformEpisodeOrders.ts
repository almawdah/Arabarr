export const platformEpisodeOrders = {
  'shahid:': {
    label: 'ShahidExperimental',
    help: 'ShahidSeriesIdHelpText',
    placeholder: '891580',
  },
  'noorplay:': {
    label: 'NoorPlayExperimental',
    help: 'NoorPlaySeriesIdHelpText',
    placeholder: '238699',
  },
  'primevideo:': {
    label: 'PrimeVideoExperimental',
    help: 'PrimeVideoSeriesIdHelpText',
    placeholder: '0TCNXRHCBYDPA4KMPAVPR16ZEM',
  },
  'hilalplay:': {
    label: 'HilalPlayExperimental',
    help: 'HilalPlaySeriesIdHelpText',
    placeholder: 'the-circle',
  },
  'starzplay:': {
    label: 'StarzPlayExperimental',
    help: 'StarzPlaySeriesIdHelpText',
    placeholder: '702417960125',
  },
} as const;

export const platformOrderPrefixes = Object.keys(
  platformEpisodeOrders
) as (keyof typeof platformEpisodeOrders)[];

export function getPlatformOrderPrefix(value: string) {
  return platformOrderPrefixes.find((prefix) => value.startsWith(prefix));
}
