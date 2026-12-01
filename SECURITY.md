# Security

Jezero VR is a finished project maintained on a best-effort basis. Only the
latest release is supported.

## Reporting a problem

Please don't open a public issue for a security problem. Report it privately
through GitHub instead: on the repository's **Security** tab, choose
**Report a vulnerability**. You should hear back within a couple of weeks.

## What the software does

Useful context when judging a report:

- The app and the web viewer make **no network requests** of their own, apart
  from the web viewer loading its own files. Unity analytics, crash reporting
  and ads are all switched off, and the app does not collect or send data.
- The app writes only to its own folder,
  `%USERPROFILE%\AppData\LocalLow\Ardan Suphi\Jezero VR` (its log and F12
  screenshots).
- The Python pipeline and Windows scripts download source data only from the
  publishers listed in `data/sources.json`, over HTTPS.
- The web viewer is a static page with a strict Content Security Policy. It
  loads nothing from other sites.
