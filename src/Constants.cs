// =============================================================================
//  Constants.cs
//  Halyse Technologies — D365 Credit Limit Plugin
//  All magic strings in one place: entity logical names, field names, option-set
//  values, and error codes. Never scatter string literals across business logic.
// =============================================================================

namespace Halyse.D365.CreditLimitPlugin
{
    internal static class EntityNames
    {
        public const string Opportunity = "opportunity";
        public const string Account     = "account";
        public const string Task        = "task";
        public const string Annotation  = "annotation";
    }

    internal static class OpportunityFields
    {
        public const string Id                  = "opportunityid";
        public const string Name                = "name";
        public const string EstimatedValue      = "estimatedvalue";
        public const string CustomerId          = "customerid";           // EntityReference
        public const string OwnerId             = "ownerid";             // EntityReference
        public const string StatusCode          = "statuscode";
        public const string CreditCheckPassed   = "hly_creditcheckpassed"; // custom bool
        public const string CreditCheckMessage  = "hly_creditcheckmessage"; // custom text
    }

    internal static class AccountFields
    {
        public const string Id                  = "accountid";
        public const string Name                = "name";
        public const string CreditLimit         = "creditlimit";          // Money
        public const string OpenRevenue         = "revenue";              // Money (open AR proxy)
        public const string CreditHold          = "hly_credithold";      // custom bool
        public const string OwnerId             = "ownerid";
    }

    internal static class TaskFields
    {
        public const string Subject             = "subject";
        public const string Description         = "description";
        public const string RegardingObjectId   = "regardingobjectid";
        public const string OwnerId             = "ownerid";
        public const string ScheduledEnd        = "scheduledend";
        public const string PriorityCode        = "prioritycode";         // OptionSet
    }

    internal static class TaskPriority
    {
        public const int Low    = 0;
        public const int Normal = 1;
        public const int High   = 2;
    }

    internal static class PluginErrors
    {
        // Custom error codes surfaced to users — must be in the 80040000 range.
        public const int CreditLimitExceeded = 0x80040220;   // 2147747360
        public const int AccountOnCreditHold = 0x80040221;
        public const int MissingCustomer     = 0x80040222;
    }
}
