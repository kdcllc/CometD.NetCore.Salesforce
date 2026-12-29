---
title: "Upgrade CometD.NetCore.Salesforce to .NET 10 LTS"
topic: dotnet-stable-upgrade
date: 2026-12-29
status: adopted
recheck_by: 2027-06-30
shipped_in: []
goals: [dotnet10-upgrade]
supersedes: []
memory: [20261229T205911Z-6bf7a3dc]
---

# Upgrade CometD.NetCore.Salesforce to .NET 10 LTS

## Question

What does the "current stable .NET" mean for this repo, and what target frameworks, dependency versions, SDK/CI setup and upgrade order should it use? Background: net6.0 has been EOL since 2024-11-12, and the tests run on net8.0.

## Load-bearing conclusions

- The stable target is **.NET 10 LTS** (EOL 2028-11-14). .NET 11 STS ends on the same date, so LTS wins. .NET 6, 8 and 9 are out of support.
- Library TFMs: **`netstandard2.0;net10.0`**. Keep netstandard2.0 for consumer reach and drop netstandard2.1 and net6.0.
- AuthApp global tool: single **`net10.0`** + **`RollForward=Major`**. TestApp and tests: `net10.0`.
- Pin the SDK with `global.json` (`10.0.100`, `rollForward: latestFeature`). Otherwise the local SDK 11 is picked. CI (GitHub Actions) sets `setup-dotnet` to 10.0.x.
- Dependencies: Microsoft.Extensions.* `10.x`; CometD.NetCore2 **`2.2.0`**; NetCoreForce.Client **`6.1.0`** (ns2.0 + net10, client credentials; breaking changes to verify by compiling); Polly 7.2.1 stays (v7 API is supported in v8); TextCopy `8.0.0`; McMaster `5.1.0`; remove `Microsoft.SourceLink.GitHub` (it ships in the SDK since .NET 8).
- The .NET 10 SDK audits transitive packages by default (NuGetAuditMode=all). Repo has `TreatWarningsAsErrors=false`, so these show up as warnings to triage.
- Package versioning: removing TFMs plus dependency majors justifies a **major** version bump.

## Per-question findings

Confidence: **high** = documented by an official source · **medium** = several independent sources agree · **low** = inferred or single community source.

### Q1: Supported releases / stable target
.NET 10 LTS (2025-11-11 to 2028-11-14). .NET 11 STS (2026-11-10 to 2028-11-14). .NET 8 and 9 EOL 2026-11-10; .NET 6 EOL 2024-11-12 [1] — confidence: high

### Q2: Library TFMs
Use `netstandard2.0;net10.0`. ns2.1 adds nothing next to ns2.0 plus a modern TFM. The ns2.0 group must not pin a higher Microsoft.Extensions major than the net10 group [4][5] — confidence: high

### Q3: Global tool TFM / RollForward
Use a single TFM. `RollForward=Major` lets a net10 tool run on 11+. No platform-specific TFMs (NETSDK1146) [8][9] — confidence: high

### Q4: Dependencies
Verified on nuget.org 2026-12-29:
- CometD.NetCore2 2.2.0 (ns2.0/net8/net10)
- NetCoreForce.Client 6.1.0 (ns2.0/ns2.1/net8/9/10/netfx)
- TextCopy 8.0.0

The report claimed 2.1.x and 5.0.0, which is outdated. Polly v7 API is fully supported [Polly migration-v8]. xunit 2 is deprecated in favour of xunit.v3 (test projects become Exe and default to MTP). Moq 4.20.72 is clean (SponsorLink was only in 4.20.0–4.20.1). Colorful.Console was last released in 2020 — confidence: high (versions), medium (xUnit v3 MTP details)

### Q5: SDK / CPM / SDK breaking changes
Recommends `global.json`, and Central Package Management to replace `build/dependecies.props`. The NuGet transitive audit is on by default for net10; package pruning is on by default [27] — confidence: high

### Q6: CI
The report answered for AppVeyor, which no longer applies: the repo moved to GitHub Actions in 20eb4e1. It confirms that `actions/setup-dotnet` installs any SDK version — confidence: high

### Q7: BCL breaking changes
No blocking break is known for HttpListener or Process.Start. `ConsoleHandler.cs:15` already falls back on the exception. Expect new nullable and SYSLIB warnings — confidence: low (report did not verify against Learn)

### Q8: Sequence
global.json → CI SDK → (CPM) → retarget → dependency bumps → test-stack modernization → audit triage → warning cleanup → full-matrix verify — confidence: medium

## Decisions

- **Adopted (Phase 3, 2026-12-29):**
  - Library ns2.0;net10.0, and AuthApp, TestApp and tests on net10.0.
  - NetCoreForce.Client 6.1.0.
  - Also in scope: global.json and CI SDK 10, the xUnit v3 test stack, Central Package Management, and replacing Colorful.Console.
  - Major version 4.0.0.
- **Rejected:** AppVeyor-specific guidance (CI is GitHub Actions); NetCoreForce 5.0.0 and CometD 2.1.x as "latest" (superseded on nuget.org)

## Open questions

- Library: add `net8.0` as a third leg? (net8 is already EOL, so probably not)
- NetCoreForce 6.x breaking changes vs `ResilientForceClient` / `SalesforceAuthenticator`; only a compile will tell
- In scope now, or deferred: xUnit v3, CPM, the Colorful.Console replacement, System.CommandLine?
- Does the GitVersion config (20eb4e1) need a major-version bump directive?

## Sources

1. [.NET 6 End of Support](https://devblogs.microsoft.com/dotnet/dotnet-6-end-of-support/) — Microsoft, via report
4. [Cross-platform targeting for .NET libraries](https://learn.microsoft.com/en-us/dotnet/standard/library-guidance/cross-platform-targeting) — Microsoft Learn, via report
5. [.NET Standard overview](https://learn.microsoft.com/en-us/dotnet/standard/net-standard) — Microsoft Learn, via report
8. [.NET SDK error list](https://learn.microsoft.com/en-us/dotnet/core/tools/sdk-errors/) — Microsoft Learn, via report
9. [Using and authoring .NET tools](https://andrewlock.net/using-and-authoring-dotnet-tools/) — Andrew Lock, via report
27. [dotnet restore audits transitive packages](https://learn.microsoft.com/en-us/dotnet/core/compatibility/sdk/10.0/nugetaudit-transitive-packages) — Microsoft Learn, via report
- nuget.org flat-container API (cometd.netcore2, netcoreforce.client, textcopy) — accessed 2026-12-29
- Full source list: `_memory/work/research/dotnet-stable-upgrade/report.md` § Sources
