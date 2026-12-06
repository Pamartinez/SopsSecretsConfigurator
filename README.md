# SopsSecretsConfigurator

**What it does, in one sentence:** you keep your app's secrets in a JSON file encrypted with [SOPS](https://github.com/getsops/sops) and AWS KMS, and this library decrypts it at startup and loads the values like any other settings.

**Works with:** .NET Framework 4.6.1 or newer, and every .NET Core / .NET 5+ version (8, 9, 10…).

---

## Contents

1. [Why would I use this?](#1-why-would-i-use-this)
2. [Words used in this guide](#2-words-used-in-this-guide)
3. [Set it up in 5 steps](#3-set-it-up-in-5-steps)
4. [Which file gets loaded?](#4-which-file-gets-loaded)
5. [How decryption works](#5-how-decryption-works)
6. [Code examples for different kinds of apps](#6-code-examples-for-different-kinds-of-apps)
7. [All options](#7-all-options)
8. [Something isn't working](#8-something-isnt-working)
9. [FAQ](#9-faq)
10. [For contributors: build and test](#10-for-contributors-build-and-test)

---

## 1. Why would I use this?

Secrets like passwords and API keys can't go in plain settings files, because those get committed to git. With SOPS you **can** commit them: only the values are encrypted, the keys stay readable, so diffs and reviews still make sense.

```json
{
  "Database": {
    "Password": "ENC[AES256_GCM,data:ebmFILmGnyeR/w==,iv:...,tag:...,type:str]"
  },
  "sops": { "kms": [ { "arn": "arn:aws:kms:us-east-1:...", "enc": "..." } ] }
}
```

This library reads that file, asks AWS KMS to unlock it, and gives your app `Database:Password` in plain text. No SOPS install is needed on the machine running the app.

---

## 2. Words used in this guide

| Word | What it means |
|---|---|
| **SOPS** | A command-line tool that encrypts the values in a JSON (or YAML) file. You use it on your machine to create and edit the secrets file. |
| **KMS key** | An AWS key that protects the file. Whoever can use the key can decrypt the file. |
| **Data key** | The key that actually encrypts the values. SOPS stores it inside the file, locked with each KMS key. |
| **Environment** | *Where* the app runs, for example `Development` or `Production`. It picks which secrets file is loaded. |
| **Host** | The object that starts your app in ASP.NET Core or worker services: `WebApplication.CreateBuilder(...)` or `Host.CreateApplicationBuilder(...)`. |

---

## 3. Set it up in 5 steps

### Step 1: Add the library to your app

Add this line inside an `<ItemGroup>` in your app's `.csproj` file. Change the path to wherever this repo is on your machine:

```xml
<ProjectReference Include="..\SopsSecretsConfigurator\src\SopsSecretsConfigurator\SopsSecretsConfigurator.csproj" />
```

### Step 2: Create a folder called `Secrets`

Create it in your app's project folder, next to your `.csproj`.

### Step 3: Create and encrypt the secrets file

Write a plain JSON file named `sops.{environment}.json`, for example `Secrets/sops.Production.json`:

```json
{
  "Database": { "Password": "my-real-password" }
}
```

Then encrypt it in place with SOPS and your KMS key:

```bash
sops --encrypt --in-place --kms "arn:aws:kms:us-east-1:111122223333:key/your-key-id" Secrets/sops.Production.json
```

To change a value later, run `sops Secrets/sops.Production.json`. It opens the decrypted file in your editor and re-encrypts it when you save.

> ⚠️ **Never commit the file before encrypting it.** Check that every value starts with `ENC[AES256_GCM,` first.

### Step 4: Make sure the file is copied when you build

Add this to your app's `.csproj` file:

```xml
<ItemGroup>
  <None Update="Secrets\**\*.json" CopyToOutputDirectory="PreserveNewest" />
</ItemGroup>
```

> ⚠️ **Don't skip this step.** Without it, the app can't find the file and fails with "file not found".

### Step 5: Add one line of code

Open `Program.cs`:

```csharp
using SopsSecretsConfigurator;                       // 1. add this at the top

var builder = WebApplication.CreateBuilder(args);

builder.Configuration.AddSopsSecrets(o =>            // 2. add this line
    o.Environment = builder.Environment.EnvironmentName);

var app = builder.Build();
```

Then read a secret anywhere you normally would:

```csharp
string? password = builder.Configuration["Database:Password"];
```

✅ **Done.**

---

## 4. Which file gets loaded?

Exactly one file: `{basePath}/sops.{environment}.json`. With the defaults and environment `Production`, that's `Secrets/sops.Production.json`.

If you don't pass an environment, the library reads the `ASPNETCORE_ENVIRONMENT` environment variable. **Values you pass in code always win.**

**Tips:**
- The environment name must match the file name exactly, including upper and lower case: `Production` → `sops.Production.json`. Linux is case-sensitive.
- The file is **required** by default. If it's missing, the app stops at startup instead of running without its secrets. Set `Optional = true` for environments that have no secrets file.
- Add `AddSopsSecrets` **after** your other settings, so secrets override any placeholder values loaded before them.
- A plain, unencrypted JSON file also loads fine. That's handy for local development, but don't commit real secrets that way.

---

## 5. How decryption works

At startup, the library:

1. Reads the file and the list of KMS keys in its `sops.kms` section.
2. Tries each KMS key in order until one unlocks the data key. For each key it tries:
   - the app's **default AWS credentials** first (an ECS task role, an EC2 instance profile, or your local `default` profile);
   - then the `aws_profile` saved in the file, if there is one.

   If the entry has a `role`, that IAM role is assumed first.
3. Decrypts every `ENC[...]` value, and removes the `sops` section so it never shows up in your configuration.

If no KMS key works, startup fails with an error that lists why each attempt failed.

> 💡 **Multiple KMS keys** let one file work in several accounts or regions. Add a key with `sops --rotate --in-place --add-kms <arn> <file>`; the app only needs access to one of them.

The app needs permission to call `kms:Decrypt` on at least one of the keys in the file.

---

## 6. Code examples for different kinds of apps

First, add `using SopsSecretsConfigurator;` at the top of the file.

### A. ASP.NET Core website or API, or a worker service (has a host)

```csharp
var builder = WebApplication.CreateBuilder(args);       // worker service: Host.CreateApplicationBuilder(args)

builder.Configuration.AddSopsSecrets(o =>
{
    o.Environment = builder.Environment.EnvironmentName;
    o.ReloadOnChange = false;
});
```

> **Why pass `builder.Environment.EnvironmentName`?** It's the environment the host is really running in. Without it, the library only checks `ASPNETCORE_ENVIRONMENT`, which may not be set (for example with `DOTNET_ENVIRONMENT` or `--environment`).

### B. Console app or .NET Framework app (no host)

```csharp
IConfiguration config = new ConfigurationBuilder()
    .SetBasePath(AppContext.BaseDirectory)   // the folder your .exe is in
    .AddSopsSecrets(o => o.Environment = "Production")
    .Build();
```

### C. Same thing, without the `o => { }` style

```csharp
configBuilder.AddSopsSecrets(
    basePath: "Secrets",
    environment: "Production",
    optional: false,
    reloadOnChange: false);
```

---

## 7. All options

| Option | If you don't set it | What it does |
|---|---|---|
| `BasePath` | `"Secrets"` | The folder the secrets file is in, relative to your app's folder. |
| `Environment` | `ASPNETCORE_ENVIRONMENT` environment variable | Picks the file: `sops.{Environment}.json`. |
| `Optional` | `false` | If `true`, a missing file is skipped instead of stopping the app. |
| `ReloadOnChange` | `true` | If `true`, a changed file is decrypted again while the app is running. Every reload calls KMS again; set it to `false` if the file never changes, for example in a container. |

---

## 8. Something isn't working

| Problem | Most likely cause | Fix |
|---|---|---|
| **`FileNotFoundException`** mentioning `sops.Production.json` | The file isn't in the build output | Do [Step 4](#step-4-make-sure-the-file-is-copied-when-you-build). Then check that `bin/Debug/<framework>/Secrets/` contains the file. |
| **`FileNotFoundException`** mentioning `sops..json` (two dots) | No environment was found | Pass `o.Environment`, or set `ASPNETCORE_ENVIRONMENT`. |
| **`InvalidDataException`** "Failed to load configuration from file", with an inner error **"Unable to decrypt the data key for any KMS key"** | The app can't use any KMS key in the file | Check the app's AWS credentials, that it has `kms:Decrypt` on one of the keys, and that the key's region is reachable. The inner errors say why each key failed. |
| Works on my machine, **fails in AWS** | Locally your `aws_profile` works, but the task or instance role has no KMS access | Grant `kms:Decrypt` to the role, or add a key it can use (see [Section 5](#5-how-decryption-works)). |
| A value is still **`ENC[...]`** | It was encrypted with something other than `AES256_GCM` | Re-encrypt the file with a current SOPS version. |
| Works on Windows, **not on Linux or Docker** | File names are case-sensitive on Linux | `sops.Production.json` ≠ `sops.production.json`. |
| Crash with an error about **JSON** or **format** | The file was edited by hand and broken | Edit it with `sops <file>`, never directly. |

---

## 9. FAQ

**Is it safe to commit the encrypted file to git?**
Yes, that's the point of SOPS. Only people and apps with access to a KMS key in the file can read the values.

**Do I need SOPS installed on the server?**
No. Only the machine where you create or edit the file needs SOPS. The app decrypts with the AWS SDK.

**Does it work with age, PGP, GCP or Azure keys?**
No. Only AWS KMS keys are supported.

**Can I see the `sops` section in my configuration?**
No, it's removed after decryption, so metadata like the encrypted data key never reaches your settings.

**Are keys case-sensitive?**
No. As with all .NET configuration, `Database:Password` and `database:password` are the same setting.

---

## 10. For contributors: build and test

You need the .NET 10 SDK, plus the .NET 8 and .NET 9 runtimes to run every test.

```bash
dotnet build -warnaserror
dotnet test
```

Tests run on .NET Framework 4.8, .NET 8, .NET 9 and .NET 10, and don't need AWS access: KMS is replaced with a fake key source. Package versions live in `Directory.Packages.props`.
