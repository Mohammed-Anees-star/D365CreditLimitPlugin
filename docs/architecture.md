# Architecture — Credit Limit Enforcement Plugin

## Business Problem

Sales reps were updating Opportunity estimated values above the customer's approved credit limit without any enforcement gate. Finance only caught breaches in weekly reports, by which point the deal was already in negotiation. The cost of unwinding over-limit commitments was significant.

## Why a Plugin (not Power Automate)

| Capability                           | Power Automate (Cloud Flow) | D365 Plugin (Pre-Op Sync) |
|--------------------------------------|-----------------------------|---------------------------|
| Runs before record saves             | ❌ No (async, record saves first) | ✅ Yes                  |
| Can block / roll back a save         | ❌ No                        | ✅ Yes (throw = rollback) |
| Shows inline error on D365 form      | ❌ No                        | ✅ Yes                    |
| Access to pre-image (before values)  | Limited                     | ✅ Full pre-image          |
| Works inside the same DB transaction | ❌ No                        | ✅ Yes                    |
| Runs on API updates (not just UI)    | ❌ Sometimes missed          | ✅ Always (every pathway)  |

**Verdict:** Power Automate is ideal for post-save notifications, emails, and approvals. It cannot enforce data integrity at the point of save. A synchronous Pre-Operation plugin is the only reliable approach.

## Execution Flow

```
User updates Opportunity estimatedvalue
        │
        ▼
[Pre-Operation Stage 20 — SYNCHRONOUS]
CreditLimitEnforcementPlugin.Execute()
        │
        ├─ estimatedvalue not changed? ──► EXIT (no-op)
        │
        ├─ No Account customer? ──────────► PASS (stamp fields, exit)
        │
        ▼
CreditEvaluationService.Evaluate()
        │
        ├─ Account on credit hold? ───────► BLOCK (see below)
        │
        ├─ Value > Credit Limit? ─────────► BLOCK (see below)
        │
        └─ Within limit / no limit ───────► PASS (stamp fields, exit)

[BLOCK path]
        │
        ├─ Stamp hly_creditcheckpassed = false on Target
        ├─ Stamp hly_creditcheckmessage = reason
        ├─ Create Annotation (audit note) on Opportunity
        ├─ Create high-priority Task for Account Manager
        └─ throw InvalidPluginExecutionException
               │
               ▼
        D365 platform rolls back entire transaction
        User sees error message on form
```

## Project Structure

```
D365CreditLimitPlugin/
├── src/
│   ├── D365CreditLimitPlugin.csproj         # .NET 4.6.2 class library
│   ├── Constants.cs                          # All magic strings / option-set values
│   ├── PluginBase.cs                         # Abstract base: context validation, tracing
│   ├── CreditLimitEnforcementPlugin.cs       # Main plugin entry point
│   └── Services/
│       ├── CreditEvaluationService.cs        # Pure business logic (unit-testable)
│       └── NotificationService.cs           # Side-effects: note + approval task
├── tests/
│   └── CreditEvaluationServiceTests.cs      # MSTest unit tests
├── deploy/
│   ├── plugin-registration.json             # spkl deployment descriptor
│   └── custom-fields.md                     # Field creation guide
└── docs/
    └── architecture.md                      # This file
```

## Key Design Decisions

1. **PluginBase pattern** — all plugins inherit a base class that handles depth guard, entity/message guard, and exception wrapping. Concrete plugins implement `ExecuteBusinessLogic` only.

2. **Service layer separation** — `CreditEvaluationService` has zero plugin dependencies. It takes `IOrganizationService` + `ITracingService` and returns a plain result object. This makes it fully unit-testable without spinning up a D365 instance.

3. **Pre-image + Target merge** — `GetMergedValue<T>()` in `LocalPluginContext` ensures correct values whether the field is in the changeset or not.

4. **SYSTEM service for side-effects** — the approval task and audit note are created using the SYSTEM service so they succeed even if the triggering user lacks create permissions on Task/Annotation.

5. **Side-effect failures don't swallow the block** — if note/task creation fails, we log and continue to the throw. The enforcement block always wins.

6. **Filtering attribute: `estimatedvalue`** — the plugin only fires when this field changes, reducing unnecessary executions on every opportunity update.

## Interview Talking Points

- "I used a Pre-Operation synchronous plugin because Power Automate runs asynchronously — the record already saves before the flow runs, so you can't block or roll back a save from PA."
- "The PluginBase pattern with depth guard prevents infinite recursion — a common production issue."
- "I separated business logic into a CreditEvaluationService so it can be unit-tested without a live D365 environment."
- "I used a Pre-Image to get the full entity state — the Target only contains changed fields."
- "I used the SYSTEM service for privileged writes so side-effects don't fail due to user permission issues."
- "Filtering attributes reduce unnecessary plugin executions, which matters at scale."
