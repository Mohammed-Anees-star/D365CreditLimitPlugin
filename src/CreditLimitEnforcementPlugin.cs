// =============================================================================
//  CreditLimitEnforcementPlugin.cs
//  Halyse Technologies — D365 Credit Limit Plugin
//
//  PLUGIN REGISTRATION (Plugin Registration Tool / spkl):
//  ┌─────────────────────────────────────────────────────────────────────┐
//  │  Entity    : opportunity                                            │
//  │  Message   : Update                                                 │
//  │  Stage     : PreOperation  (20) — synchronous, can throw to block  │
//  │  Mode      : Synchronous                                            │
//  │  Rank      : 1                                                      │
//  │  Filtering Attributes: estimatedvalue                              │
//  │  Pre-Image : "PreImage" — all columns (estimatedvalue, customerid, │
//  │              name, ownerid)                                         │
//  └─────────────────────────────────────────────────────────────────────┘
//
//  WHY PLUGIN INSTEAD OF POWER AUTOMATE?
//  ──────────────────────────────────────
//  Power Automate (cloud flow) runs ASYNCHRONOUSLY — the record saves first,
//  then the flow kicks off seconds later. There is no way to roll back a save
//  or show an inline error to the user from a PA cloud flow.
//
//  A Pre-Operation synchronous plugin runs INSIDE the platform transaction.
//  Throwing InvalidPluginExecutionException rolls back the entire save and
//  surfaces a user-readable error on the form — exactly what credit enforcement
//  requires. PA is a great fit for notifications/emails AFTER the fact, but
//  cannot enforce data integrity at the point of save.
// =============================================================================

using System;
using Microsoft.Xrm.Sdk;
using Halyse.D365.CreditLimitPlugin.Services;

namespace Halyse.D365.CreditLimitPlugin
{
    /// <summary>
    /// Synchronous Pre-Operation plugin that enforces account credit limits
    /// whenever an Opportunity's estimated value is updated.
    ///
    /// Flow:
    ///   1. Extract new estimated value from Target (or pre-image if unchanged)
    ///   2. Resolve the associated Account from Target / pre-image
    ///   3. Evaluate credit limit via CreditEvaluationService
    ///   4. If PASS  → stamp hly_creditcheckpassed = true, continue save
    ///   5. If BLOCK → stamp fields, create audit note + approval task (SYSTEM),
    ///                 throw InvalidPluginExecutionException to roll back save
    /// </summary>
    public sealed class CreditLimitEnforcementPlugin : PluginBase
    {
        // ------------------------------------------------------------------ //
        //  Registration contract                                              //
        // ------------------------------------------------------------------ //

        protected override string EntityLogicalName => EntityNames.Opportunity;
        protected override string MessageName       => "Update";

        // ------------------------------------------------------------------ //
        //  Business logic                                                     //
        // ------------------------------------------------------------------ //

        protected override void ExecuteBusinessLogic(LocalPluginContext ctx)
        {
            ctx.Tracing.Trace("[CreditLimitEnforcementPlugin] Starting credit limit check.");

            // ── Step 1: Only run when estimatedvalue is in the changeset ──────
            if (!ctx.Target.Contains(OpportunityFields.EstimatedValue))
            {
                ctx.Tracing.Trace("estimatedvalue not in Target — skipping.");
                return;
            }

            // ── Step 2: Resolve values ────────────────────────────────────────
            decimal newValue = GetEstimatedValue(ctx);
            ctx.Tracing.Trace($"New estimated value: {newValue:C}");

            var customerId = ctx.GetMergedValue<EntityReference>(OpportunityFields.CustomerId);
            if (customerId == null || customerId.LogicalName != EntityNames.Account)
            {
                // Contact-based or empty opportunities — skip (no account credit limit to check)
                ctx.Tracing.Trace("No Account-type customer on opportunity — skipping.");
                StampResult(ctx.Target, passed: true, "Credit check skipped: no account customer.");
                return;
            }

            string opportunityName = ctx.GetMergedValue<string>(OpportunityFields.Name)
                                     ?? "Unknown Opportunity";
            var ownerRef = ctx.GetMergedValue<EntityReference>(OpportunityFields.OwnerId);

            // ── Step 3: Evaluate credit ───────────────────────────────────────
            var evalService = new CreditEvaluationService(ctx.SystemService, ctx.Tracing);
            var result      = evalService.Evaluate(customerId, newValue);

            // ── Step 4: Stamp result onto Target (in-memory, part of the save) ─
            StampResult(ctx.Target, result.Passed, result.Message);

            // ── Step 5: Handle outcome ────────────────────────────────────────
            if (result.Passed)
            {
                ctx.Tracing.Trace("Credit check PASSED — allowing save.");
                return;
            }

            // BLOCKED path — create side-effects BEFORE throwing, using SYSTEM service
            var notifService = new NotificationService(ctx.SystemService, ctx.Tracing);

            try
            {
                // Audit note (always)
                notifService.CreateAuditNote(
                    ctx.ExecutionContext.PrimaryEntityId,
                    opportunityName,
                    result);

                // Approval task (only when there's an owner to assign to)
                if (ownerRef != null)
                {
                    notifService.CreateApprovalTask(
                        ctx.ExecutionContext.PrimaryEntityId,
                        opportunityName,
                        ownerRef,
                        result);
                }
            }
            catch (Exception ex)
            {
                // Side-effect failures should NOT swallow the main enforcement block.
                // Log and continue to the throw below.
                ctx.Tracing.Trace($"Warning: side-effect creation failed: {ex.Message}");
            }

            // Throw to roll back the save and display user-facing error
            ctx.Tracing.Trace("Throwing InvalidPluginExecutionException to block save.");
            throw new InvalidPluginExecutionException(
                PluginErrors.CreditLimitExceeded,
                result.Message);
        }

        // ------------------------------------------------------------------ //
        //  Private helpers                                                    //
        // ------------------------------------------------------------------ //

        /// <summary>
        /// Gets the estimated value from Target.
        /// If the field is present but null, returns 0 (explicit clear).
        /// </summary>
        private static decimal GetEstimatedValue(LocalPluginContext ctx)
        {
            var money = ctx.Target.GetAttributeValue<Money>(OpportunityFields.EstimatedValue);
            return money?.Value ?? 0m;
        }

        /// <summary>
        /// Stamps credit check outcome fields onto the Target entity so they
        /// are persisted alongside the opportunity update (same transaction).
        /// </summary>
        private static void StampResult(Entity target, bool passed, string message)
        {
            target[OpportunityFields.CreditCheckPassed]  = passed;
            target[OpportunityFields.CreditCheckMessage] = message?.Length > 2000
                ? message.Substring(0, 2000)
                : message;
        }
    }
}
