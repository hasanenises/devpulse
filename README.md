# DevPulse

**A lightweight, read-only Windows performance monitor for everyday development machines.**

DevPulse helps distinguish CPU, memory and physical-disk pressure from short-lived spikes when loading an IDE, building projects or switching applications. Designed for modest Windows laptops, it uses native Windows counters instead of heavyweight monitoring frameworks. Turkish desktop UI; no AI service, background agent, account, network connection, or administrator privileges required.

## Features

- Real-time CPU, available RAM and aggregate physical-disk activity.
- Disk read/write throughput, queue length and average operation latency.
- Searchable process list with normalized CPU, working-set RAM and total read/write I/O rates.
- Small sparklines, a pause button and a bounded ten-minute session history (300 two-second samples).
- Conservative diagnostic hints based on three consecutive samples.
- Explicitly requested, local CSV summary exports. No automatic storage or uploads.

Process I/O includes disk, network and device traffic; it must not be mistaken for direct physical-disk throughput. Protected processes and unavailable counters are shown as unknown rather than falsely reporting zero. This private, read-only tool never stops processes, alters system services, changes registry settings or deletes files.

## Requirements and running

Windows 10/11 x64, .NET 10 SDK (Visual Studio Community 2026 with the .NET desktop development workload, or the official .NET SDK). No external NuGet dependencies.

Open `DevPulse.slnx` in Visual Studio and select **DevPulse.App** as startup project, or run:

```powershell
dotnet run --project src/DevPulse.App
```

## Test

```powershell
dotnet run --project tests/DevPulse.Tests
dotnet build DevPulse.slnx -c Release
```

Tests cover CPU and I/O deltas, counter resets, sustained load versus transient spikes, unknown values, and CSV escaping. On Windows the same suite also verifies live CPU, memory and process enumeration, and validates the disk counter if available. A Windows runtime is needed to exercise live native counters and the UI. The Windows GitHub Actions workflow builds and tests each push and pull request.

## Architecture

- `DevPulse.Core` – immutable sample records, diagnostic rules and CSV export.
- `DevPulse.App` – Windows-native read-only sampling via Kernel32 and PDH; WinForms dashboard.
- `DevPulse.Tests` – dependency-free deterministic regression tests.

References: [Windows performance counters](https://learn.microsoft.com/en-us/windows/win32/perfctrs/about-performance-counters), [PDH English counter names](https://learn.microsoft.com/en-us/windows/win32/api/pdh/nf-pdh-pdhaddenglishcounterw), [process I/O counters](https://learn.microsoft.com/en-us/windows/win32/api/winbase/nf-winbase-getprocessiocounters).
