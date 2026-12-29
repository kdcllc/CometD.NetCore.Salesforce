# `salesforce` CLI authentication tool

[![GitHub license](https://img.shields.io/badge/license-MIT-blue.svg?style=flat-square)](https://raw.githubusercontent.com/kdcllc/cometd-netcore-salesforce/master/LICENSE)
[![PR CI](https://github.com/kdcllc/CometD.NetCore.Salesforce/actions/workflows/pr.yml/badge.svg)](https://github.com/kdcllc/CometD.NetCore.Salesforce/actions/workflows/pr.yml)
[![Publish CI/CD](https://github.com/kdcllc/CometD.NetCore.Salesforce/actions/workflows/publish.yml/badge.svg)](https://github.com/kdcllc/CometD.NetCore.Salesforce/actions/workflows/publish.yml)
[![NuGet](https://img.shields.io/nuget/v/salesforce.svg)](https://www.nuget.org/packages/salesforce)

_Note: Prerelease packages are published to NuGet.org on demand from feature/fix branches._

## Summary

This is a dotnet cli Saleforce Refresh and Access Tokens Generation tool.

[![buymeacoffee](https://www.buymeacoffee.com/assets/img/custom_images/orange_img.png)](https://www.buymeacoffee.com/vyve0og)

## Paid help

Do you need help moving to 4.0.0, setting up the Salesforce OAuth token flow with the `salesforce` tool, or running this library in production? The maintainer, an engineer with more than 25 years of experience, does this work at King David Consulting LLC. [Use the contact form](https://kingdavidconsulting.com/contact?utm_source=nuget&utm_medium=readme&utm_campaign=cometd.netcore.salesforce) or read [SUPPORT.md](https://github.com/kdcllc/CometD.NetCore.Salesforce/blob/master/SUPPORT.md).

## Give a Star! :star:

If you like or are using this project to learn or start your solution, please give it a star. Thanks!

## Install DotNetCore Cli `salesforce` tool

```bash
    dotnet tool install salesforce -g
```

To verify the installation run:

```bash
     dotnet tool list -g
```

## Usage of Salesforce dotnet cli tool

There are several ways to run this cli tool.

This tool will open web browser and will require you to log in with your credentials to Salesforce portal in order to retrieve the tokens.

1. From any location with Consumer Key and Secret provided

```bash
    # specify the custom login url
    salesforce get-tokens --key:{key} --secret:{secret} --login:https://login.salesforce.com --verbose:information

    # use default login url
    salesforce get-tokens --key:{key} --secret:{secret} --verbose
```

2. Running the tool in the directory that contains `appsettings.json` file with configurations

```bash
    salesforce get-tokens --section:Salesforce
```

Note: required configurations are as follows:

```json
  "Salesforce": {
    "ClientId": "",
    "ClientSecret": "",
    "LoginUrl": ""
  }
````

3. Running with Azure Vault

a.) Location with `appsettings.json` file

```json
    "AzureVault": {
     "BaseUrl": "https://{name}.vault.azure.net/"
    },
```

```bash
    salesforce get-tokens --verbose:debug
```
b.) From any location

Or specify url within the dotnet cli tool like so:

```cmd
    salesforce get-tokens --azure https://{name}.vault.azure.net/"
```

## Tools possible switches

- `--key` or `-k` (Salesforce `Consumer Key`)
- `--secret` or `-s` (Salesforce `Consumer Secret`)
- `--login` or `-l` (Salesforce login url)
- `--azure` or `-a` (Azure Vault Url)
- `--azureprefix` or `-ax` ([Use Environment prefix for Azure vault](https://github.com/kdcllc/Bet.AspNetCore/blob/d8ff3b7bfb13817bc2b6b768d91ea19a2bc865a5/src/Bet.Extensions.AzureVault/AzureVaultKeyBuilder.cs#L24))
- `--configfile` or `-c` (Specify configuration file)
- `--verbose:debug` or `--verbose:information` or `--verbose:trace`
- `--usesecrets` or `-us` (Usually a Guid Id of the project that contains the secret)
- `--environment` or `-e` (Production, Development, Stage)
- `--section` or `-sn` (The root for the tools configuration the default is `Salesforce`)

## Build self contained

[rid-catalog](https://docs.microsoft.com/en-us/dotnet/core/rid-catalog)

```bash
    # windows
    dotnet build -r win-x64 -c Release  -p:PackAsTool=false
    dotnet publish -r win-x64 -c Release  -p:PackAsTool=false -p:PublishSingleFile=true -p:PublishTrimmed=true -p:PublishReadyToRun=true -f net10.0 -o ../../packages

    # linux
    dotnet build -r linux-x64 -c Release  -p:PackAsTool=false
    dotnet publish -r linux-x64 -c Release  -p:PackAsTool=false -p:PublishSingleFile=true -p:PublishTrimmed=true -p:PublishReadyToRun=false -f net10.0 -o ../../packages
```
