# Performance tests

Run by hand; not part of the test suites or CI. Each needs Docker and writes its results to `perf/results/`.

## GroundUp.Security.Performance (GU-40)

Measures object-level security at a case's size before it is built: lists, counts, fetches and set-based checks over 10 million records in a container tree, lists across 200 scopes, single-record grants, and the recompute of effective grants on trees of 5,000 and 50,000 containers. It uses prototype tables shaped like the design's (`.kiro/specs/phase-12-object-security/design.md`), not the module itself.

```powershell
dotnet run -c Release --project perf/GroundUp.Security.Performance             # about 4 minutes, 10 million records
dotnet run -c Release --project perf/GroundUp.Security.Performance -- --quick  # about 40 seconds, 1 million
```

Options: `--records N`, `--runs N` (timed runs per measurement, default 5), `--connection "<connection string>"` (an existing empty database instead of a container). The results and their interpretation are in the design's "Performance test results".
