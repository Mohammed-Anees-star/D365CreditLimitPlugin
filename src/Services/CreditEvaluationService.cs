// =============================================================================
//  Services/CreditEvaluationService.cs
//  Halyse Technologies — D365 Credit Limit Plugin
//
//  Pure business logic: evaluates whether an opportunity's estimated value
//  breaches the associated account's credit limit or credit-hold flag.
//  Fully unit-testable — no IPlugin dependencies.
// =============================================================================

using System;
using Microsoft.Xrm.Sdk;
using Microsoft.Xrm.Sdk.Query;

namespace Halyse.D365.CreditLimitPlugin.Services
{
    /// <summary>Result of a credit limit evaluation.</summary>
    public sealed class CreditEvaluationResult
    {
        public bool   Passed           { get; }
        public string Message          { get; }
        public bool   IsOnCreditHold   { get; }
        public decimal AccountCreditLimit  { get; }
        public decimal OpportunityValue    { get; }

        public CreditEvaluationResult(
            bool passed,
            string message,
            bool isOnCreditHold,
            decimal accountCreditLimit,
            decimal opportunityValue)
        {
            Passed             = passed;
            Message            = message;
            IsOnCreditHold     = isOnCreditHold;
            AccountCreditLimit = accountCreditLimit;
            OpportunityValue   = opportunityValue;
        }
    }

    /// <summary>
    /// Encapsulates credit limit evaluation logic.
    /// Separated from IPlugin so it can be tested with mock IOrganizationService.
    /// </summary>
    public sealed class CreditEvaluationService
    {
        private readonly IOrganizationService _service;
        private readonly ITracingService      _tracing;

        public CreditEvaluationService(IOrganizationService service, ITracingService tracing)
        {
            _service = service ?? throw new ArgumentNullException(nameof(service));
            _tracing = tracing ?? throw new ArgumentNullException(nameof(tracing));
        }

        // ------------------------------------------------------------------ //
        //  Public evaluation method                                           //
        // ------------------------------------------------------------------ //

        /// <summary>
        /// Loads the account referenced by <paramref name="accountRef"/> and checks
        /// whether <paramref name="opportunityValue"/> is within the credit limit.
        /// </summary>
        public CreditEvaluationResult Evaluate(
            EntityReference accountRef,
            decimal opportunityValue)
        {
            if (accountRef == null)
                throw new ArgumentNullException(nameof(accountRef));

            _tracing.Trace(
                $"[CreditEvaluationService] Evaluating account {accountRef.Id} " +
                $"for opportunity value {opportunityValue:C}");

            var account = RetrieveAccount(accountRef.Id);

            if (account == null)
            {
                _tracing.Trace("Account not found — treating as pass (no data = no block).");
                return new CreditEvaluationResult(
                    passed: true,
                    message: "Credit check skipped: account record not found.",
                    isOnCreditHold: false,
                    accountCreditLimit: 0m,
                    opportunityValue: opportunityValue);
            }

            // 1. Hard block: account on credit hold
            bool isOnCreditHold = account.GetAttributeValue<bool>(AccountFields.CreditHold);
            if (isOnCreditHold)
            {
                string msg = $"Account '{account.GetAttributeValue<string>(AccountFields.Name)}' " +
                             "is on a credit hold. This opportunity cannot be progressed until " +
                             "the hold is released by the Finance team.";
                _tracing.Trace($"[BLOCK] Credit hold active. {msg}");
                return new CreditEvaluationResult(
                    passed: false,
                    message: msg,
                    isOnCreditHold: true,
                    accountCreditLimit: GetMoney(account, AccountFields.CreditLimit),
                    opportunityValue: opportunityValue);
            }

            // 2. Limit check
            decimal creditLimit = GetMoney(account, AccountFields.CreditLimit);

            _tracing.Trace($"Account credit limit: {creditLimit:C}, Opportunity value: {opportunityValue:C}");

            if (creditLimit > 0m && opportunityValue > creditLimit)
            {
                string msg =
                    $"Opportunity estimated value {opportunityValue:C} exceeds the account " +
                    $"credit limit of {creditLimit:C} for '{account.GetAttributeValue<string>(AccountFields.Name)}'. " +
                    "An approval task has been created for the Account Manager.";
                _tracing.Trace($"[BLOCK] Credit limit exceeded. {msg}");
                return new CreditEvaluationResult(
                    passed: false,
                    message: msg,
                    isOnCreditHold: false,
                    accountCreditLimit: creditLimit,
                    opportunityValue: opportunityValue);
            }

            // 3. Pass
            string passMsg = creditLimit > 0m
                ? $"Opportunity value {opportunityValue:C} is within the credit limit of {creditLimit:C}."
                : "No credit limit configured for this account — check passed.";

            _tracing.Trace($"[PASS] {passMsg}");
            return new CreditEvaluationResult(
                passed: true,
                message: passMsg,
                isOnCreditHold: false,
                accountCreditLimit: creditLimit,
                opportunityValue: opportunityValue);
        }

        // ------------------------------------------------------------------ //
        //  Private helpers                                                    //
        // ------------------------------------------------------------------ //

        private Entity? RetrieveAccount(Guid accountId)
        {
            try
            {
                return _service.Retrieve(
                    EntityNames.Account,
                    accountId,
                    new ColumnSet(
                        AccountFields.Id,
                        AccountFields.Name,
                        AccountFields.CreditLimit,
                        AccountFields.CreditHold,
                        AccountFields.OwnerId));
            }
            catch (Exception ex)
            {
                _tracing.Trace($"Failed to retrieve account {accountId}: {ex.Message}");
                return null;
            }
        }

        private static decimal GetMoney(Entity entity, string attribute)
        {
            var money = entity.GetAttributeValue<Money>(attribute);
            return money?.Value ?? 0m;
        }
    }
}
