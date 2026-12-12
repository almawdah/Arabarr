declare module '*.module.css';

interface Window {
  Sonarr: {
    apiKey: string;
    apiRoot: string;
    instanceName: string;
    theme: string;
    urlBase: string;
    version: string;
    isProduction: boolean;
    isForkPackage?: boolean;
  };
}

interface ImportMeta {
  glob: (pattern: string, options: { eager: true }) => unknown;
}
