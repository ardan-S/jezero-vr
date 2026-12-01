# Contributing

Jezero VR is a **finished project**. It was built for a single public event and
is not under active development. Issues and pull requests are welcome and will be
looked at on a best-effort basis, but there is no roadmap and replies may be slow.

Forks are very welcome, whether that's another crater, another headset or new
data layers. The pipeline is driven by `config/site.json` and `data/sources.json`,
so pointing it at another HiRISE DEM is mostly a configuration change.

## Reporting a problem

Use the bug report template and include logs. For build and launcher problems,
check [docs/TROUBLESHOOTING.md](docs/TROUBLESHOOTING.md) first.

## Pull requests

- Keep each change small and focused, and explain what it fixes or adds.
- Run the Python tests: `python -m pytest -q`. CI runs them on Windows and Linux.
- For Unity changes, run the launcher with `-RunTests` and say in the PR that the
  EditMode and Play-mode tests pass. CI cannot run Unity.
- Follow the style of the surrounding code.
- **Never commit source rasters, terrain exports or builds.** They are large, and
  some of the data is licensed CC BY-NC-SA 4.0 (see [THIRD_PARTY.md](THIRD_PARTY.md)).
  `.gitignore` already excludes the usual locations.

By contributing, you agree that your code is released under the project's
[MIT licence](LICENSE).

See [docs/BUILDING.md](docs/BUILDING.md) for setting up a development environment.
