# Performance

| Metric | Initial target |
| --- | --- |
| Fresh tray start with no browser | Host working set below 100 MiB after startup settles |
| Idle monitoring | Below 0.2% of one core over 60 seconds on a quiet Windows session |
| Warm launcher activation | First visible launcher frame below 250 ms |
| Search at 20,000 usage events | 95th percentile below 150 ms excluding query debounce |
| Unavailable location | Main window and search remain responsive during network shell operations |

Implementation bounds the WinEvent/UIA queue to 256 tasks, active dialog sessions to 32, and the capture channel to 128 observations. Diagnostics use a configurable memory buffer. The shell concurrency limit is two. Shell checks, database access and UIA run outside the WPF dispatcher. A typed request returns an error or fallback on timeout. A blocking provider call can occupy the UIA worker until Windows returns control.

The packaged x64 executable started in background mode against a fresh isolated data directory. It initialized SQLite and did not create a WebView2 profile. During a 30.1-second sample it recorded no increase in process CPU time, 132.4 MiB working set, and 91.5 MiB private memory. The working set exceeded the 100 MiB target. Repeat longer runs before making a steady-state CPU claim.

One development sample on an Intel i9-13950HX with the WPF overview loaded showed a host working set of 280 MiB and private memory of 177 MiB. This is a single process snapshot and excludes WebView2 child processes. It reflects the visible overview only. Collect repeatable cold/warm process-tree telemetry and keyboard-to-frame timings before a performance claim.

## Search benchmark

Run **dotnet run --project tools/HistoryProfile -c Release** to create 20,000 synthetic usage events in an isolated temporary database. The tool warms each query and then measures 20 runs. On the Windows 11 development machine, after indexing and adding two bounded, invalidated search snapshots, measured results were:

| Query | Median | 95th percentile |
| --- | ---: | ---: |
| Suggested locations | 3.5 ms | 12.2 ms |
| Partial path | 0.9 ms | 0.9 ms |
| Application and file filter | 7.6 ms | 10.2 ms |

These timings cover in-process storage queries with a warm cache. They exclude the first query after a write, WebView2, search debounce, and UI rendering. Before the cache, the indexed implementation measured 619.2 ms p95 for suggested history. The history settings can cap or disable the cache.
