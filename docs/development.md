[Back to the README](../README.md) · Previous: [Help](help.md)

# Development

- **[What to try on an Atlas 8](../TESTING.md):** every feature with its details, and what should happen
- **[The plan](../SPEC.md):** what is possible, what was measured, and how it is built

## Build it

You need the .NET 10 SDK.

```bash
dotnet test tests
```

```bash
dotnet run --project src/App
```

On a Mac or Linux it shows the panel with made-up values. GitHub builds the Windows download after every change, under Actions → Build.

## Make a release

1. Write what is new in [CHANGELOG.md](../CHANGELOG.md), and set the version in `Directory.Build.props`.
2. Push a tag like `v0.1.0`. GitHub runs all checks, and then makes the release.

## The drawings

`mockups` has the drawings from before the app was built. Set `CHROME` to a Chrome, Edge or Chromium program, then run `mockups/source/render.sh`. The animation is made by `mockups/source/animate.py`, which needs Pillow.
