# CometD.NetCore.Salesforce

[![PR CI](https://github.com/kdcllc/CometD.NetCore.Salesforce/actions/workflows/pr.yml/badge.svg)](https://github.com/kdcllc/CometD.NetCore.Salesforce/actions/workflows/pr.yml)
[![Publish CI/CD](https://github.com/kdcllc/CometD.NetCore.Salesforce/actions/workflows/publish.yml/badge.svg)](https://github.com/kdcllc/CometD.NetCore.Salesforce/actions/workflows/publish.yml)
[![NuGet](https://img.shields.io/nuget/v/CometD.NetCore.Salesforce.svg)](https://www.nuget.org/packages/CometD.NetCore.Salesforce)

## Paid help

Do you need help moving to 4.0.0, setting up the Salesforce OAuth token flow with the `salesforce` tool, or running this library in production? The maintainer, an engineer with more than 25 years of experience, does this work at King David Consulting LLC. [Use the contact form](https://kingdavidconsulting.com/contact?utm_source=nuget&utm_medium=readme&utm_campaign=cometd.netcore.salesforce) or read [SUPPORT.md](https://github.com/kdcllc/CometD.NetCore.Salesforce/blob/master/SUPPORT.md).

Add the following to the project

```csharp
    dotnet add package CometD.NetCore.Salesforce
```

This library includes:

- `ResilientStreamingClient` class to create an event bus for Salesforce
- `IResilientForceClient` wrapper class with Resilience for `NetCoreForce.Client`
- `ISalesforceAuthenticator` (default `SalesforceAuthenticator`) is registered with `TryAdd`; register your own implementation before `AddResilientStreamingClient` to replace how tokens are obtained
- `InvalidReplayIdStrategy` (on `ResilientStreamingClient`) defaults to logging a warning; set it to handle invalid replay ids
- Automatic resume (`AutoResubscribe`, on by default): the client tracks each topic's last replay id and resubscribes after a reconnect or a server-forced rehandshake
- `IResilientStreamingClient` adds the `Error` event and `TryGetLastReplayId(topic, out replayId)`

Complete Sample App using this library can be found at [Bet.BuildingBlocks.SalesforceEventBus](https://github.com/kdcllc/Bet.BuildingBlocks.SalesforceEventBus)
