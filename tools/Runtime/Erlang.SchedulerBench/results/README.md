# Scheduler measurements

Windows 10 build 19045, 16 logical processors, .NET SDK 10.0.404, CLR 10.0.15, Release. The SDK was invoked from the parent directory with the repository pin left unchanged. Exploratory measurements on a shared machine under memory pressure (Windows reported page-file exhaustion starting a separate shell during the four-worker series). Treat differences as observations only. Run date, 2026-12-24. See [method and workload definitions](../README.md). Each row summarizes six batches at scale 1. Ranges include outliers. P95 is the median of batch p95 values for echo round trips.

## Requested workers 1

[Raw measurements](workers-1.csv)

| Workload | Mode | Workers | Median ops/s | Min–max ops/s | Relative | B/op | P95 µs |
|---|---|---:|---:|---:|---:|---:|---:|
| spawn | Compatible | 1 | 12,911 | 11,163–17,959 | 1.00× | 23,041.59 | — |
| spawn | Optimized | 1 | 13,851 | 8,487–17,169 | 1.07× | 23,051.82 | — |
| spawn | Deterministic | 1 | 13,724 | 9,163–18,174 | 1.06× | 23,089.57 | — |
| reduce | Compatible | 1 | 12,711,010 | 11,157,570–14,885,632 | 1.00× | 0.98 | — |
| reduce | Optimized | 1 | 13,285,194 | 8,902,034–15,501,022 | 1.05× | 0.98 | — |
| reduce | Deterministic | 1 | 13,335,595 | 9,985,671–14,954,585 | 1.05× | 0.98 | — |
| select | Compatible | 1 | 29,681 | 21,761–38,138 | 1.00× | 13,100.66 | — |
| select | Optimized | 1 | 31,629 | 21,061–38,673 | 1.07× | 13,102.48 | — |
| select | Deterministic | 1 | 34,101 | 19,094–37,528 | 1.15× | 13,100.98 | — |
| ping | Compatible | 1 | 8,438 | 1,301–13,176 | 1.00× | 27,840.66 | 4,006.8 |
| ping | Optimized | 1 | 8,477 | 1,841–17,061 | 1.00× | 27,839.69 | 3,998.2 |
| ping | Deterministic | 1 | 8,806 | 5,304–19,533 | 1.04× | 27,840.57 | 5,893.6 |

## Requested workers 4

[Raw measurements](workers-4.csv)

| Workload | Mode | Workers | Median ops/s | Min–max ops/s | Relative | B/op | P95 µs |
|---|---|---:|---:|---:|---:|---:|---:|
| spawn | Compatible | 4 | 6,874 | 5,684–12,351 | 1.00× | 23,263.72 | — |
| spawn | Optimized | 4 | 8,243 | 4,412–9,786 | 1.20× | 23,214.98 | — |
| spawn | Deterministic | 1 | 8,149 | 4,928–14,530 | 1.19× | 23,196.98 | — |
| reduce | Compatible | 4 | 2,809,647 | 2,326,847–3,706,096 | 1.00× | 1.01 | — |
| reduce | Optimized | 4 | 3,470,503 | 2,847,605–7,498,465 | 1.24× | 0.98 | — |
| reduce | Deterministic | 1 | 7,571,831 | 5,845,377–13,245,121 | 2.69× | 0.98 | — |
| select | Compatible | 4 | 37,666 | 32,679–41,768 | 1.00× | 13,102.97 | — |
| select | Optimized | 4 | 33,868 | 17,756–41,331 | 0.90× | 13,103.73 | — |
| select | Deterministic | 1 | 28,831 | 24,848–36,105 | 0.77× | 13,101.10 | — |
| ping | Compatible | 4 | 16,699 | 9,373–17,856 | 1.00× | 27,890.87 | 2,346.3 |
| ping | Optimized | 4 | 16,435 | 12,844–18,909 | 0.98× | 27,850.48 | 2,423.6 |
| ping | Deterministic | 1 | 14,204 | 5,028–15,811 | 0.85× | 27,839.43 | 1,868.4 |
