import React, { useCallback, useEffect, useMemo, useState } from 'react';
import {
  getPlatformOrderPrefix,
  platformEpisodeOrders,
  platformOrderPrefixes,
} from 'Series/platformEpisodeOrders';
import { SeasonType } from 'Series/Series';
import { InputChanged } from 'typings/inputs';
import fetchJson from 'Utilities/Fetch/fetchJson';
import getQueryPath from 'Utilities/Fetch/getQueryPath';
import translate from 'Utilities/String/translate';
import FormInputHelpText from '../FormInputHelpText';
import TextInput from '../TextInput';
import EnhancedSelectInput, {
  EnhancedSelectInputValue,
} from './EnhancedSelectInput';

export interface SeasonTypeSelectInputProps {
  name: string;
  value: string;
  seasonTypes: SeasonType[];
  tvdbId?: number;
  modalTitle?: string;
  isDisabled?: boolean;
  includeNoChange: boolean;
  includeNoChangeDisabled?: boolean;
  includeMixed: boolean;
  onChange: (payload: InputChanged<string>) => void;
}

interface PlatformDiscovery {
  status: 'matched' | 'choose' | 'notFound' | 'unavailable';
  selectedSelection?: string;
  candidates: { selection: string; title: string; year?: number }[];
}

function getSeasonTypeHint(seasonCount: number, episodeCount: number) {
  if (!episodeCount) {
    return seasonCount === 1
      ? translate('OneSeason')
      : translate('CountSeasons', { count: seasonCount });
  }

  if (seasonCount === 1) {
    return episodeCount === 1
      ? translate('OneSeasonOneEpisode')
      : translate('OneSeasonCountEpisodes', { episodeCount });
  }

  return episodeCount === 1
    ? translate('CountSeasonsOneEpisode', { seasonCount })
    : translate('CountSeasonsCountEpisodes', { seasonCount, episodeCount });
}

export default function SeasonTypeSelectInput(
  props: SeasonTypeSelectInputProps
) {
  const {
    value,
    seasonTypes,
    includeNoChange,
    includeNoChangeDisabled,
    includeMixed,
    onChange,
  } = props;

  const platformPrefix = getPlatformOrderPrefix(value);
  const [lookupResult, setLookupResult] = useState<{
    tvdbId: number;
    prefix: string;
    result: PlatformDiscovery;
  } | null>(null);
  const discovery =
    lookupResult &&
    lookupResult.tvdbId === props.tvdbId &&
    lookupResult.prefix === platformPrefix
      ? lookupResult.result
      : null;
  const [isDiscovering, setIsDiscovering] = useState(false);
  useEffect(() => {
    if (
      !platformPrefix ||
      !props.tvdbId ||
      props.isDisabled ||
      value !== platformPrefix
    ) {
      setIsDiscovering(false);
      return;
    }

    const controller = new AbortController();
    let cancelled = false;
    setLookupResult(null);
    setIsDiscovering(true);
    const query = new URLSearchParams({
      tvdbId: String(props.tvdbId),
      platform: platformPrefix.slice(0, -1),
    });
    fetchJson<PlatformDiscovery, never>({
      path: `${getQueryPath('/platformcatalog/lookup')}?${query}`,
      headers: {
        'X-Api-Key': window.Sonarr.apiKey,
        'X-Sonarr-Client': 'Sonarr',
      },
      signal: controller.signal,
      timeout: 120000,
    })
      .then((result) => {
        if (cancelled) {
          return;
        }

        setIsDiscovering(false);
        setLookupResult({
          tvdbId: props.tvdbId!,
          prefix: platformPrefix,
          result,
        });

        if (result.selectedSelection) {
          onChange({ name: props.name, value: result.selectedSelection });
        }
      })
      .catch(() => {
        if (!cancelled) {
          setIsDiscovering(false);
          setLookupResult({
            tvdbId: props.tvdbId!,
            prefix: platformPrefix,
            result: { status: 'unavailable', candidates: [] },
          });
        }
      });

    return () => {
      cancelled = true;
      controller.abort();
    };
  }, [
    platformPrefix,
    props.tvdbId,
    props.isDisabled,
    props.name,
    value,
    onChange,
  ]);

  const handlePlatformIdChange = useCallback(
    ({ value: id }: InputChanged<string>) => {
      onChange({ name: props.name, value: `${platformPrefix}${id.trim()}` });
    },
    [onChange, props.name, platformPrefix]
  );

  const values = useMemo(() => {
    const result: EnhancedSelectInputValue<string>[] = seasonTypes
      .filter((seasonType) => !getPlatformOrderPrefix(seasonType.type))
      .map((seasonType) => {
        const seasonCount = seasonType.seasonNumbers.filter(
          (seasonNumber) => seasonNumber > 0
        ).length;
        const { episodeCount } = seasonType;

        return {
          key: seasonType.type,
          value: seasonType.name,
          hint: getSeasonTypeHint(seasonCount, episodeCount),
        };
      });

    if (!includeNoChange && !includeMixed) {
      platformOrderPrefixes.forEach((prefix) => {
        result.push({
          key: prefix,
          value: translate(platformEpisodeOrders[prefix].label),
        });
      });
    }

    if (includeNoChange) {
      result.unshift({
        key: 'noChange',
        value: translate('NoChange'),
        isDisabled: includeNoChangeDisabled,
      });
    }

    if (includeMixed) {
      result.unshift({
        key: 'mixed',
        value: `(${translate('Mixed')})`,
        isDisabled: true,
      });
    }

    return result;
  }, [seasonTypes, includeNoChange, includeNoChangeDisabled, includeMixed]);

  return (
    <>
      <EnhancedSelectInput
        {...props}
        value={platformPrefix ?? value}
        values={values}
        onChange={onChange}
      />
      {platformPrefix ? (
        <>
          <FormInputHelpText
            text={translate(platformEpisodeOrders[platformPrefix].help)}
          />
          {isDiscovering ? (
            <FormInputHelpText text={translate('PlatformSeriesLookingUp')} />
          ) : null}
          {discovery ? (
            <FormInputHelpText
              text={translate(
                {
                  matched: 'PlatformSeriesMatched',
                  choose: 'PlatformSeriesChoose',
                  notFound: 'PlatformSeriesNotFound',
                  unavailable: 'PlatformSeriesLookupUnavailable',
                }[discovery.status]
              )}
              isWarning={discovery.status !== 'matched'}
            />
          ) : null}
          {discovery &&
          discovery.candidates.length > 0 &&
          (discovery.status !== 'matched' ||
            discovery.candidates.length > 1) ? (
            <EnhancedSelectInput
              name={props.name}
              value={value}
              isDisabled={props.isDisabled}
              values={[
                {
                  key: platformPrefix,
                  value: translate('PlatformSeriesChoose'),
                },
                ...discovery.candidates.map((candidate) => ({
                  key: candidate.selection,
                  value: `${candidate.title}${
                    candidate.year ? ` (${candidate.year})` : ''
                  } — ${candidate.selection.split(':')[1]}`,
                })),
              ]}
              onChange={onChange}
            />
          ) : null}
          <TextInput
            name={props.name}
            value={value.substring(platformPrefix.length)}
            placeholder={platformEpisodeOrders[platformPrefix].placeholder}
            readOnly={props.isDisabled}
            onChange={handlePlatformIdChange}
          />
        </>
      ) : null}
    </>
  );
}
