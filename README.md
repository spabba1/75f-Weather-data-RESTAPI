# Weather station API

A .NET 8 portfolio project about one practical problem. A station sends a reading, loses the response and retries. How can the service avoid double-counting without hiding conflicting readings?

**Stack** · ASP.NET Core Minimal APIs, C#, SQLite, HTTP integration tests

## Run locally

Install the .NET 8 SDK. From the repository root run these commands.

```sh
dotnet build
dotnet run --no-launch-profile --urls http://localhost:5080
```

Send a fictional observation in a second terminal, or use [requests.http](requests.http) in an HTTP client.

```sh
curl -i http://localhost:5080/stations/dfw/observations \
  -H 'Content-Type: application/json' \
  -d '{"observedAt":"2026-06-01T00:00:00Z","temperatureC":22,"humidity":45}'
curl 'http://localhost:5080/stations/DFW/summary?from=2026-06-01T00:00:00Z&to=2026-06-02T00:00:00Z'
```

## Design decisions

| Situation | Behavior |
| --- | --- |
| New observation | 201 with a Location link to the saved reading |
| Same station, time and values | 200 without a second insert |
| Same station and time, different values | 409 so a correction cannot silently overwrite data |
| Invalid humidity or missing temperature | 400 |
| Empty reporting period | Count zero and null aggregates |

[Program.cs](Program.cs) normalizes station IDs and converts timestamps to Unix milliseconds. [ObservationStore.cs](ObservationStore.cs) uses the database key to resolve concurrent writes. The same composite key supports time-range scans. Send timestamps with an explicit UTC offset. Summary windows include the start and exclude the end, so adjacent daily reports do not share a boundary reading.

## Verify

Run `python verify.py` after a debug build with Python 3.9 or later. The test starts the compiled API on loopback against a temporary database. It exercises concurrent retries, conflicts, validation, offset equivalence, isolated stations, empty results and time boundaries. No external weather service or API key is required.

## Limits

This is a local demonstration with no authentication. SQLite serializes writes. A multi-instance service would need shared storage, authenticated station identities, write limits and observability. If publishing events, persist the event alongside the reading in a transaction and let a separate worker deliver it.

[Portfolio](https://spabba1.github.io/) · [Device analytics](https://github.com/spabba1/devicewebapi)
