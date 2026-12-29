# CometD.NetCore.Salesforce

[![GitHub license](https://img.shields.io/badge/license-MIT-blue.svg?style=flat-square)](https://raw.githubusercontent.com/kdcllc/cometd-netcore-salesforce/master/LICENSE)
[![PR CI](https://github.com/kdcllc/CometD.NetCore.Salesforce/actions/workflows/pr.yml/badge.svg)](https://github.com/kdcllc/CometD.NetCore.Salesforce/actions/workflows/pr.yml)
[![Publish CI/CD](https://github.com/kdcllc/CometD.NetCore.Salesforce/actions/workflows/publish.yml/badge.svg)](https://github.com/kdcllc/CometD.NetCore.Salesforce/actions/workflows/publish.yml)
[![NuGet](https://img.shields.io/nuget/v/CometD.NetCore.Salesforce.svg)](https://www.nuget.org/packages/CometD.NetCore.Salesforce)
![Nuget](https://img.shields.io/nuget/dt/CometD.NetCore.Salesforce)
[![Docs](https://img.shields.io/badge/docs-GitHub%20Pages-blue.svg?style=flat-square)](https://kdcllc.github.io/CometD.NetCore.Salesforce/)

_Note: Prerelease packages are published to NuGet.org on demand from feature/fix branches._

Documentation: [project site](https://kdcllc.github.io/CometD.NetCore.Salesforce/) and [setup guide](https://kdcllc.github.io/CometD.NetCore.Salesforce/setup.html).

## Summary

This repo contains the CometD .NET Core implementation for Salesforce Platform events.

These events can be subscribed to and listened to by your custom `Event Listener`. The sample application of this library can be found [here](https://github.com/kdcllc/Bet.BuildingBlocks.SalesforceEventBus).


The solution contains the following:

1. [`CometD.NetCore2.Salesforce`](./src/CometD.NetCore.Salesforce/)
     - A Salesforce Platform Events implementation based [Even Bus idea of eShopOnContainers](https://github.com/dotnet-architecture/eShopOnContainers).
     - [Reusable Building Blocks and sample application that listens to Salesforce push events](https://github.com/kdcllc/Bet.BuildingBlocks.SalesforceEventBus).

2. [DotNet Cli tool `salesforce`](./src/AuthApp/)
   - This dotnet cli tool allows for retrieval of `Access` or `Refresh Tokens`  to be used by any other application.
   Please refer to [How Are Apps Authenticated with the Web Server OAuth Authentication Flow](https://developer.salesforce.com/docs/atlas.en-us.api_rest.meta/api_rest/intro_understanding_web_server_oauth_flow.htm)

[![buymeacoffee](https://www.buymeacoffee.com/assets/img/custom_images/orange_img.png)](https://www.buymeacoffee.com/vyve0og)

## Paid help

Do you need help moving to 4.0.0, setting up the Salesforce OAuth token flow with the `salesforce` tool, or running this library in production? The maintainer, an engineer with more than 25 years of experience, does this work at King David Consulting LLC. [Use the contact form](https://kingdavidconsulting.com/contact?utm_source=nuget&utm_medium=readme&utm_campaign=cometd.netcore.salesforce) or read [SUPPORT.md](https://github.com/kdcllc/CometD.NetCore.Salesforce/blob/master/SUPPORT.md).

## Release model

`master` is the only long-lived branch (`dev` is retired). Work on `feature/<name>` or `fix/<name>` branches and open a pull request to `master`.

- **Pull requests:** the `PR CI` workflow (`.github/workflows/pr.yml`) builds and tests. A change under `src/` also requires a `CHANGELOG.md` update; add the `skip-changelog` label to bypass this check.
- **Stable releases:** merging to `master` with changes under `src/` or the build files runs the `Publish CI/CD` workflow (`.github/workflows/publish.yml`). GitVersion computes the stable version, the packages are pushed to NuGet.org (trusted publishing) and a GitHub Release is created with notes from `CHANGELOG.md`.
- **Prereleases:** go to Actions → "Publish CI/CD" → Run workflow and select a `feature/` or `fix/` branch. The version override is optional. A stable version (without `-`) can only be published from `master`, so an override on a feature/fix branch must carry a prerelease suffix (e.g. `3.1.0-fix.1`).
- **Next version:** edit `next-version` in `GitVersion.yml` or create a tag.
- **Check the version locally:** `dotnet tool restore && dotnet dotnet-gitversion /showvariable SemVer`
- **Release notes:** before merging a release PR, rename `## [Unreleased]` to `## [X.Y.Z] - YYYY-MM-DD` (X.Y.Z is the version GitVersion will compute) so the GitHub Release uses those notes. Otherwise a prerelease uses the `## [X.Y.Z]` section when one exists, else `## [Unreleased]`, and a stable release falls back to generated notes.

## Give a Star! :star:

If you like or are using this project to learn or start your solution, please give it a star. Thanks!

## Install

```csharp
    dotnet add package CometD.NetCore.Salesforce
```

## Build and test

Prerequisites: .NET 10 SDK (pinned by `global.json`). The library targets `netstandard2.0` and `net10.0`.

```bash
dotnet build CometD.NetCore.Salesforce.sln -c Release
dotnet test CometD.NetCore.Salesforce.sln -c Release
dotnet test CometD.NetCore.Salesforce.sln -c Release --collect:"XPlat Code Coverage"
```

Coverage reports (cobertura) are written under each test project's `TestResults/` folder. Tests never call Salesforce; all external access is mocked.

## Saleforce Setup

[Watch Video](https://www.youtube.com/watch?v=L6OWyCfQD6U)

1. Sing up for development sandbox with Saleforce: [https://developer.salesforce.com/signup](https://developer.salesforce.com/signup).
2. Create Connected App in Salesforce.
3. Create a Platform Event.

### Create Connected App in Salesforce

1. Setup -> Quick Find -> manage -> App Manager -> New Connected App.
2. Basic Info:

![info](./img/new-app-basic-info.jpg)

3. API (Enable OAuth Settings):
![settings](./img/new-app-api-auth.jpg)

4. Retrieve `Consumer Key` and `Consumer Secret` to be used within the Test App

### Create a Platform Event
1. Setup -> Quick Find -> Events -> Platform Events -> New Platform Event:

![event](./img/new-platform-event.jpg)

2. Add Custom Field

![event](./img/new-platform-event-field.jpg)

(note: use sandbox custom domain for the login to workbench in order to install this app within your production)

Use workbench to test the Event [workbench](https://workbench.developerforce.com/login.php?startUrl=%2Finsert.php)

## AuthApp

### OAuth Refresh Token Flow

[Use login instead of test](https://github.com/developerforce/Force.com-Toolkit-for-NET/wiki/Web-Server-OAuth-Flow-Sample#am-i-using-the-test-environment)
Simple application that provides with Web Server OAuth Authentication Flow to retrieve
`Access Token` and `Refresh Token` to be used within the application.

### Username/Password Flow

To enable Username/Password flow and grant type, simply omit the auth token and refresh token while providing the username, password and user api token.

## Special thanks to our contributors

* [cwoolum](https://github.com/cwoolum)
* [ts46235](https://github.com/ts46235)
* [cternes](https://github.com/cternes)
* [apaulro](https://github.com/apaulro)

## Related projects

- [Oyatel/CometD.NET](https://github.com/Oyatel/CometD.NET)
- [nthachus/CometD.NET](https://github.com/nthachus/CometD.NET)
- [tdawgy/CometD.NetCore](https://github.com/tdawgy/CometD.NetCore)
- [eShopOnContainers](https://github.com/dotnet-architecture/eShopOnContainers)

