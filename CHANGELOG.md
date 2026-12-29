# Changelog

Release notes for version X.Y.Z are read from the `## [X.Y.Z]` section; prereleases fall back to `## [Unreleased]`.

## [4.1.0] - 2026-12-30

**Changes**

* Automatic resume is on by default: `SalesforceConfiguration.AutoResubscribe` (default `true`; set `false` for 4.0.0 behaviour).
* The client tracks each topic's listeners and last replay id. It resubscribes from that id after its reconnect and after a server-forced rehandshake (`ResubscribeOnRehandshake`). A listener is never subscribed twice on one session.
* The new `IResilientStreamingClient` interface (`IStreamingClient` is unchanged) adds the `Error` event (`StreamingClientErrorEventArgs`: `Message`, `Exception`, `Handled`) and `TryGetLastReplayId`. DI resolves it to the same instance.
* Reconnects are single-flight and bounded at `max(Retry, 3)` consecutive attempts, then `Error` reports "reconnect attempts exhausted". Call `Handshake()` to recover.

**Fixes**

* Resubscribing after a reconnect no longer replays old events (#22, #36).
* The client keeps receiving events after a forced rehandshake / 403 unknown client (#43).
* After an invalid replay id, the client resumes from -1 on a new session and raises `Reconnect`, instead of going silent (#42). Errors are surfaced through `Error`, exceptions no longer escape the CometD callbacks, and old sessions and transports are disposed.
* Docs: the stale TestApp README snippet is removed (#40). The docs site has an "expired access/refresh token" troubleshooting note (#32).

## [4.0.0] - 2026-12-29

**Breaking changes**

* The library now targets `netstandard2.0;net10.0`; `netstandard2.1` and `net6.0` are dropped.
* The `salesforce` tool now targets `net10.0` with `RollForward=Major`, so it runs on .NET 10 and later.
* Microsoft.Extensions.* are now 10.0.16 on every target framework, including netstandard2.0. Consumers pinning 8.x get NU1605 and must move to 10.0.16 or later.
* NetCoreForce.Client 3.0.0 to 6.1.0. The default Salesforce REST API version moves from v50.0 to v67.0. Token and instance URLs must be HTTPS, and auth redirects are no longer followed. `DateTimeKind.Unspecified` values are no longer converted to UTC.
* `ResilientForceClient` no longer retries `ArgumentException` (including `ArgumentNullException`), which NetCoreForce 6 throws for input-validation failures.

**Changes**

* The build pins the .NET 10 SDK via `global.json` (10.0.100, rollForward latestFeature).
* Central Package Management: `Directory.Packages.props` replaces `build/dependecies.props`.
* `Microsoft.SourceLink.GitHub` was removed; the SDK provides Source Link.
* CometD.NetCore2 2.2.1.
* Added `SUPPORT.md` and a "Paid help" section, and both packages now ship their README on nuget.org.
* McMaster.Extensions.CommandLineUtils 5.1.0.
* TextCopy 8.0.0.
* `Colorful.Console` was replaced by `Pastel`. The CLI's ASCII-art banners are now single coloured lines, and the colours are written as ANSI codes even when output is redirected.
* `System.Drawing.Common` is pinned to 10.0.16 in AuthApp/TestApp, which fixes the critical NU1904 advisory on the transitive 4.7.0.
* The CLI opens the browser with `UseShellExecute=true`.
* Tests moved to net10.0 on xunit.v3 (`xunit.v3.mtp-off`), Microsoft.NET.Test.Sdk 18.13.0 and coverlet.collector 10.1.1.
* CI uses the SDK from `global.json`; `publish.yml` keeps a .NET 8 runtime only for GitVersion. GitVersion `next-version` is 4.0.0.
* Both packages now declare the MIT license on nuget.org (`PackageLicenseExpression`); the previous `PackageLicense` property was not recognised by NuGet.
* Known: NU1902 for the transitive `Microsoft.Rest.ClientRuntime` 2.3.20 (via Bet.Extensions.AzureVault) remains.

## [3.1.0] - 2026-12-29

* Microsoft.Extensions.* dependency floor raised to 8.x for all target frameworks (required by CometD.NetCore2 2.2.0); fixes NU1605 restore errors.
* Added unit tests: `test/CometD.UnitTest` (library) and new `test/AuthApp.UnitTest` (salesforce CLI), both net8.0, with coverlet coverage.
* CI moved to GitHub Actions: `PR CI`, `Publish CI/CD` (NuGet trusted publishing and GitHub Releases) and GitHub Pages.
* Versions are computed by GitVersion (GitHubFlow, next version 3.1.0); the `dev` branch is retired.
* Added a GitHub Pages documentation site under `docs/`.
* Added `ISalesforceAuthenticator` / `SalesforceAuthenticator` seam (additive); token factories now use it and the duplicated auth block was removed.
* `ResilientStreamingClient.InvalidReplayIdStrategy` now defaults to a logging no-op instead of throwing `NullReferenceException`.
* Hardened replay id parsing for the "you provided was invalid" message (missing braces, non-numeric or out-of-range ids are logged, never thrown).
* `ResilientStreamingClient.Handshake` checks disposal first and always throws `ObjectDisposedException` when disposed; constructor validates arguments.
* `ResilientForceClient` constructor now throws `ArgumentNullException` for null `options`.
* `ResilientForceClient` no longer blocks on `.Result` inside async lambdas.
* `salesforce` CLI now exits with code 1 when configuration validation fails or an error occurs (previously 0).

## [3.0.3] - 2021-04-06

* [Add support for handling 401 Authentication Errors from Salesforce](https://github.com/kdcllc/CometD.NetCore.Salesforce/issues/23) thanks @[apaulro](https://github.com/apaulro)
## [3.0.2] - 2021-04-06

* Updated dependencies
    - NetCoreForce.Client
    - netstandard2.1 and net5.0 framework support client support via Microsoft.Bcl.AsyncInterfaces

* [Allow configuration of SF authentication token type](https://github.com/kdcllc/CometD.NetCore.Salesforce/pull/24)
* [Allow injecting a strategy for handling invalid replay Ids](https://github.com/kdcllc/CometD.NetCore.Salesforce/pull/25)
* [Silently fails when replay id is too old.](https://github.com/kdcllc/CometD.NetCore.Salesforce/issues/20)