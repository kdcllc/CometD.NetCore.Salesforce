# Changelog

Release notes for version X.Y.Z are read from the `## [X.Y.Z]` section; prereleases fall back to `## [Unreleased]`.

## [Unreleased]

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