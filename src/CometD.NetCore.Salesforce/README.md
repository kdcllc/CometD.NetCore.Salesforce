# CometD.NetCore.Salesforce

[![PR CI](https://github.com/kdcllc/CometD.NetCore.Salesforce/actions/workflows/pr.yml/badge.svg)](https://github.com/kdcllc/CometD.NetCore.Salesforce/actions/workflows/pr.yml)
[![Publish CI/CD](https://github.com/kdcllc/CometD.NetCore.Salesforce/actions/workflows/publish.yml/badge.svg)](https://github.com/kdcllc/CometD.NetCore.Salesforce/actions/workflows/publish.yml)
[![NuGet](https://img.shields.io/nuget/v/CometD.NetCore.Salesforce.svg)](https://www.nuget.org/packages/CometD.NetCore.Salesforce)

Add the following to the project

```csharp
    dotnet add package CometD.NetCore.Salesforce
```

This library includes:

- `ResilientStreamingClient` class to create an event bus for Salesforce
- `IResilientForceClient` wrapper class with Resilience for `NetCoreForce.Client`
- `ISalesforceAuthenticator` (default `SalesforceAuthenticator`) is registered with `TryAdd`; register your own implementation before `AddResilientStreamingClient` to replace how tokens are obtained
- `InvalidReplayIdStrategy` (on `ResilientStreamingClient`) defaults to logging a warning; set it to handle invalid replay ids

Complete Sample App using this library can be found at [Bet.BuildingBlocks.SalesforceEventBus](https://github.com/kdcllc/Bet.BuildingBlocks.SalesforceEventBus)
