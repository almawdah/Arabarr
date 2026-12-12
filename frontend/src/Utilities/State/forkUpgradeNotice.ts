type VersionStorage = Pick<Storage, 'getItem' | 'setItem'>;

export function getForkUpgradeNotice(
  version: string,
  urlBase: string,
  enabled: boolean,
  storage: () => VersionStorage
): { isUpdated: boolean; prevVersion?: string } {
  if (!enabled) {
    return { isUpdated: false };
  }

  try {
    const store = storage();
    const key = `sonarr-platform-version:${urlBase}`;
    const previous = store.getItem(key);

    if (!previous) {
      store.setItem(key, version);
      return { isUpdated: false };
    }

    return previous === version
      ? { isUpdated: false }
      : { isUpdated: true, prevVersion: previous };
  } catch {
    return { isUpdated: false };
  }
}

export function rememberForkVersion(
  version: string,
  urlBase: string,
  storage: () => VersionStorage
) {
  try {
    storage().setItem(`sonarr-platform-version:${urlBase}`, version);
  } catch {
    // Local storage may be disabled; the native in-session update notice still works.
  }
}
