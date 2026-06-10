# Dynamics 365 — Credit Limit Enforcement Plugin

> **Enterprise-grade synchronous plugin** that enforces account credit limits on Opportunity updates in real time — blocking the save, stamping audit fields, and routing an approval task to the Account Manager.

Built by **Halyse Technologies**.

---

## Business Problem Solved

Sales reps were updating Opportunity estimated values above the customer's approved credit limit without any enforcement gate. Finance only caught breaches in weekly reports. This plugin enforces limits **at the point of save** — synchronously, on every update path (UI, API, integration).

---

## Why a Plugin, Not Power Automate?

| Requirement                             | Power Automate | Plugin (Pre-Op Sync) |
|-----------------------------------------|----------------|----------------------|
| Block a record from saving              | ❌              | ✅                    |
| Show inline error on D365 form          | ❌              | ✅                    |
| Roll back the transaction on failure    | ❌              | ✅                    |
| Runs before the record hits the DB      | ❌              | ✅                    |
| Triggered on API updates (not just UI)  | Sometimes ❌    | ✅ Always             |

Power Automate is asynchronous — the record saves **first**, then the flow runs. It can't block or roll back a save. A synchronous Pre-Operation plugin is the only reliable enforcement mechanism.

---

## What It Does

1. **Fires** on `Update` of `opportunity` when `estimatedvalue` changes
2. **Loads** the associated account's credit profile (limit + hold flag)
3. **Evaluates** the new value against the limit:
   - Account on **credit hold** → blocked regardless of amount
   - New value **> credit limit** → blocked
   - Within limit or no limit configured → allowed
4. **On block:**
   - Stamps `hly_creditcheckpassed = false` + reason message on the opportunity
   - Creates an **Annotation (audit note)** on the opportunity for Finance trail
   - Creates a **high-priority Task** for the Account Manager
   - Throws `InvalidPluginExecutionException` → rolls back the save → user sees error
5. **On pass:** stamps `hly_creditcheckpassed = true` and allows the save

---

## Project Structure

```
D365CreditLimitPlugin/
├── src/
│   ├── D365CreditLimitPlugin.csproj
│   ├── Constants.cs                     ← All entity/field/optionset names
│   ├── PluginBase.cs                    ← Base class: depth guard, tracing, error handling
│   ├── CreditLimitEnforcementPlugin.cs  ← Main plugin entry point
│   └── Services/
│       ├── CreditEvaluationService.cs   ← Pure business logic (unit-testable)
│       └── NotificationService.cs      ← Audit note + approval task creation
├── tests/
│   └── CreditEvaluationServiceTests.cs  ← MSTest unit tests
├── deploy/
│   ├── plugin-registration.json         ← spkl deployment descriptor
│   └── custom-fields.md                 ← Fields to create in D365 before deploying
└── docs/
    └── architecture.md                  ← Full architecture + interview talking points
```

---

## Plugin Registration

| Property            | Value                              |
|---------------------|------------------------------------|
| Entity              | `opportunity`                      |
| Message             | `Update`                           |
| Stage               | `20` (Pre-Operation)               |
| Mode                | Synchronous                        |
| Filtering Attribute | `estimatedvalue`                   |
| Pre-Image           | `PreImage` → all relevant columns  |

---

## Prerequisites

1. **.NET Framework 4.6.2** — D365 plugins must target net462
2. **NuGet:** `Microsoft.CrmSdk.CoreAssemblies` v9.0.2.52+
3. **Custom fields** — see [deploy/custom-fields.md](deploy/custom-fields.md)
4. **Plugin Registration Tool** (PRT) or **spkl** for deployment

---

## Build

```bash
# In Visual Studio or via dotnet CLI:
dotnet restore src/D365CreditLimitPlugin.csproj
dotnet build   src/D365CreditLimitPlugin.csproj -c Release

# The output DLL (net462) must be registered in D365 via the
# Plugin Registration Tool (PRT) or spkl.
```

---

## Deploy

```bash
# Using spkl:
dotnet tool install -g spkl
spkl plugins deploy ./deploy/plugin-registration.json "AuthType=OAuth;Url=https://yourorg.crm.dynamics.com;..."
```

---

## Run Tests

```bash
dotnet test tests/
```

---

## Interview / Client Talking Points

- **Pre-Operation plugin** — only reliable way to block a D365 save synchronously
- **PluginBase pattern** — depth guard prevents infinite recursion; entity/message guard prevents wrong registration
- **Service layer** — `CreditEvaluationService` is pure C#, no plugin interfaces, fully testable
- **Pre-image merge** — `GetMergedValue<T>()` correctly handles partial update changesets
- **SYSTEM service** — used for privileged writes (note, task) so side-effects never fail due to user permissions
- **Filtering attributes** — plugin only fires when `estimatedvalue` changes, minimising unnecessary executions
- **Graceful side-effect handling** — note/task creation failure is logged but never swallows the enforcement block

---

*Halyse Technologies — Azure, Microsoft Power Platform, D365 Enterprise Solutions*
