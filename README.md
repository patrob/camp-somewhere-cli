# Camp Somewhere CLI

Camp Somewhere is a .NET CLI for checking campsite availability without
clicking through campground calendars.

The first feature targets Texas State Parks on the ReserveAmerica-backed site,
starting with Guadalupe River State Park.

## Usage

```bash
dotnet run --project src/CampSomewhere.Cli -- availability --park guadalupe --date 2026-11-12 --nights 2 --water
```

Useful filters:

- `--electric`
- `--water`
- `--sewer`
- `--limit 10`
- `--json`

## Architecture

The CLI is organized by feature. Each feature owns its command parsing,
application flow, transport boundary, parser, and tests.

Current feature:

- `src/CampSomewhere.Cli/Availability`

## Tests and Coverage

The repo uses xUnit and a 100% coverage gate.

```bash
dotnet test /p:CollectCoverage=true /p:CoverletOutputFormat=cobertura /p:CoverletOutput=TestResults/coverage/ /p:Threshold=100 /p:ThresholdType=line
```

Testcontainers is available for local-only integration tests as the CLI grows.
