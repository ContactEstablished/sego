# Test fixtures

`test-city.pmtiles` — a small offline map (a ~5 km box at zoom 0–13) cut from the Protomaps daily
build 20261205 with the app's own extractor (`Journey.Ingest/Maps`). End-to-end tests start the API
with `--map-source` pointing here, so "downloading the map" never touches the internet.

Map data © OpenStreetMap contributors, available under the Open Database License (ODbL).
