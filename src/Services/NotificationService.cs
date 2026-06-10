// =============================================================================
//  Services/NotificationService.cs
//  Halyse Technologies — D365 Credit Limit Plugin
//
//  Handles all side-effects triggered by a credit check failure:
//    1. Creates an Annotation (note) on the Opportunity for full audit trail
//    2. Creates a high-priority Task assigned to the Account Manager for approval
// =============================================================================

using System;
using Microsoft.Xrm.Sdk;

namespace Halyse.D365.CreditLimitPlugin.Services
{
    public sealed class NotificationService
    {
        private readonly IOrganizationService _service;
        private readonly ITracingService      _tracing;

        public NotificationService(IOrganizationService service, ITracingService tracing)
        {
            _service = service ?? throw new ArgumentNullException(nameof(service));
            _tracing = tracing ?? throw new ArgumentNullException(nameof(tracing));
        }

        // ------------------------------------------------------------------ //
        //  Audit note on the opportunity                                      //
        // ------------------------------------------------------------------ //

        /// <summary>
        /// Appends an audit annotation to the Opportunity so Finance / AM can see
        /// exactly when and why the credit check fired. Returns the annotation ID.
        /// </summary>
        public Guid CreateAuditNote(
            Guid opportunityId,
            string opportunityName,
            CreditEvaluationResult result)
        {
            _tracing.Trace($"[NotificationService] Creating audit note on opportunity {opportunityId}");

            string noteBody =
                $"🔴 Credit Check Result: {(result.Passed ? "PASSED" : "BLOCKED")}\n\n" +
                $"Timestamp       : {DateTime.UtcNow:yyyy-MM-dd HH:mm:ss} UTC\n" +
                $"Opportunity     : {opportunityName}\n" +
                $"Estimated Value : {result.OpportunityValue:C}\n" +
                $"Credit Limit    : {result.AccountCreditLimit:C}\n" +
                $"Credit Hold     : {(result.IsOnCreditHold ? "YES" : "No")}\n\n" +
                $"Reason:\n{result.Message}";

            var annotation = new Entity(EntityNames.Annotation)
            {
                [AnnotationFields.ObjectId]     = new EntityReference(EntityNames.Opportunity, opportunityId),
                [AnnotationFields.Subject]      = $"[Credit Check] {(result.Passed ? "✅ Passed" : "🚫 Blocked")} — {DateTime.UtcNow:yyyy-MM-dd}",
                [AnnotationFields.NoteText]     = noteBody,
                [AnnotationFields.IsDocument]   = false
            };

            var noteId = _service.Create(annotation);
            _tracing.Trace($"Audit note created: {noteId}");
            return noteId;
        }

        // ------------------------------------------------------------------ //
        //  Approval task to Account Manager                                   //
        // ------------------------------------------------------------------ //

        /// <summary>
        /// Creates a high-priority Task assigned to the Account Manager
        /// requesting manual approval of the opportunity.
        /// </summary>
        public Guid CreateApprovalTask(
            Guid opportunityId,
            string opportunityName,
            EntityReference accountManagerRef,
            CreditEvaluationResult result)
        {
            _tracing.Trace(
                $"[NotificationService] Creating approval task for owner {accountManagerRef?.Id}");

            string description =
                $"A credit limit check has blocked the progression of opportunity '{opportunityName}'.\n\n" +
                $"Estimated Value : {result.OpportunityValue:C}\n" +
                $"Credit Limit    : {result.AccountCreditLimit:C}\n" +
                $"Credit Hold     : {(result.IsOnCreditHold ? "YES" : "No")}\n\n" +
                "Please review and either:\n" +
                "  (a) Adjust the opportunity value to within the credit limit, OR\n" +
                "  (b) Submit a credit limit increase request to Finance, OR\n" +
                "  (c) Request that the credit hold be lifted.\n\n" +
                $"Checked at: {DateTime.UtcNow:yyyy-MM-dd HH:mm:ss} UTC";

            var task = new Entity(EntityNames.Task)
            {
                [TaskFields.Subject]           = $"⚠️ Credit Approval Required: {opportunityName}",
                [TaskFields.Description]       = description,
                [TaskFields.RegardingObjectId] = new EntityReference(EntityNames.Opportunity, opportunityId),
                [TaskFields.OwnerId]           = accountManagerRef,
                [TaskFields.PriorityCode]      = new OptionSetValue(TaskPriority.High),
                [TaskFields.ScheduledEnd]      = DateTime.UtcNow.AddBusinessDays(2)  // due in 2 business days
            };

            var taskId = _service.Create(task);
            _tracing.Trace($"Approval task created: {taskId}");
            return taskId;
        }
    }

    // ======================================================================= //
    //  Annotation field constants (internal only, not in main Constants.cs)   //
    // ======================================================================= //

    internal static class AnnotationFields
    {
        public const string ObjectId   = "objectid";
        public const string Subject    = "subject";
        public const string NoteText   = "notetext";
        public const string IsDocument = "isdocument";
    }

    // ======================================================================= //
    //  Extension: AddBusinessDays (needed because DateTime has no built-in)   //
    // ======================================================================= //

    internal static class DateTimeExtensions
    {
        public static DateTime AddBusinessDays(this DateTime date, int days)
        {
            int sign = Math.Sign(days);
            int remaining = Math.Abs(days);
            while (remaining > 0)
            {
                date = date.AddDays(sign);
                if (date.DayOfWeek != DayOfWeek.Saturday &&
                    date.DayOfWeek != DayOfWeek.Sunday)
                    remaining--;
            }
            return date;
        }
    }
}
