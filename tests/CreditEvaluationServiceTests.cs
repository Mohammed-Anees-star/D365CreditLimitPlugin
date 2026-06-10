// =============================================================================
//  CreditEvaluationServiceTests.cs
//  Halyse Technologies — D365 Credit Limit Plugin
//  Unit tests using MSTest + FakeXrmEasy (or plain stubs)
// =============================================================================
//
//  To run: Visual Studio Test Explorer  OR  dotnet test (after installing
//  Microsoft.CrmSdk.CoreAssemblies + FakeXrmEasy.9 NuGet packages)
// =============================================================================

using Microsoft.VisualStudio.TestTools.UnitTesting;
using Microsoft.Xrm.Sdk;
using System;
using Halyse.D365.CreditLimitPlugin;
using Halyse.D365.CreditLimitPlugin.Services;

namespace Halyse.D365.CreditLimitPlugin.Tests
{
    [TestClass]
    public class CreditEvaluationServiceTests
    {
        // ------------------------------------------------------------------ //
        //  Stubs / helpers                                                    //
        // ------------------------------------------------------------------ //

        private static ITracingService BuildTracer() => new StubTracer();

        // ------------------------------------------------------------------ //
        //  Test: value within limit → PASS                                    //
        // ------------------------------------------------------------------ //

        [TestMethod]
        public void Evaluate_ValueWithinLimit_ReturnsPass()
        {
            var accountId = Guid.NewGuid();
            var account   = BuildAccount(accountId, creditLimit: 100_000m, onHold: false);
            var svc       = new StubOrgService(account);

            var evaluator = new CreditEvaluationService(svc, BuildTracer());
            var result    = evaluator.Evaluate(
                new EntityReference(EntityNames.Account, accountId),
                opportunityValue: 50_000m);

            Assert.IsTrue(result.Passed);
            Assert.IsFalse(result.IsOnCreditHold);
        }

        // ------------------------------------------------------------------ //
        //  Test: value exceeds limit → BLOCK                                  //
        // ------------------------------------------------------------------ //

        [TestMethod]
        public void Evaluate_ValueExceedsLimit_ReturnsBlock()
        {
            var accountId = Guid.NewGuid();
            var account   = BuildAccount(accountId, creditLimit: 50_000m, onHold: false);
            var svc       = new StubOrgService(account);

            var evaluator = new CreditEvaluationService(svc, BuildTracer());
            var result    = evaluator.Evaluate(
                new EntityReference(EntityNames.Account, accountId),
                opportunityValue: 75_000m);

            Assert.IsFalse(result.Passed);
            Assert.IsFalse(result.IsOnCreditHold);
            Assert.AreEqual(50_000m, result.AccountCreditLimit);
            Assert.AreEqual(75_000m, result.OpportunityValue);
        }

        // ------------------------------------------------------------------ //
        //  Test: account on credit hold → BLOCK regardless of amount          //
        // ------------------------------------------------------------------ //

        [TestMethod]
        public void Evaluate_AccountOnCreditHold_ReturnsBlock()
        {
            var accountId = Guid.NewGuid();
            var account   = BuildAccount(accountId, creditLimit: 500_000m, onHold: true);
            var svc       = new StubOrgService(account);

            var evaluator = new CreditEvaluationService(svc, BuildTracer());
            var result    = evaluator.Evaluate(
                new EntityReference(EntityNames.Account, accountId),
                opportunityValue: 1m);   // tiny amount — still blocked

            Assert.IsFalse(result.Passed);
            Assert.IsTrue(result.IsOnCreditHold);
        }

        // ------------------------------------------------------------------ //
        //  Test: no credit limit configured (0) → PASS (no limit = unlimited) //
        // ------------------------------------------------------------------ //

        [TestMethod]
        public void Evaluate_NoCreditLimitConfigured_ReturnsPass()
        {
            var accountId = Guid.NewGuid();
            var account   = BuildAccount(accountId, creditLimit: 0m, onHold: false);
            var svc       = new StubOrgService(account);

            var evaluator = new CreditEvaluationService(svc, BuildTracer());
            var result    = evaluator.Evaluate(
                new EntityReference(EntityNames.Account, accountId),
                opportunityValue: 999_999m);

            Assert.IsTrue(result.Passed);
        }

        // ------------------------------------------------------------------ //
        //  Helpers                                                            //
        // ------------------------------------------------------------------ //

        private static Entity BuildAccount(Guid id, decimal creditLimit, bool onHold)
        {
            var a = new Entity(EntityNames.Account) { Id = id };
            a[AccountFields.Id]          = id;
            a[AccountFields.Name]        = "Contoso Ltd";
            a[AccountFields.CreditLimit] = new Money(creditLimit);
            a[AccountFields.CreditHold]  = onHold;
            a[AccountFields.OwnerId]     = new EntityReference("systemuser", Guid.NewGuid());
            return a;
        }
    }

    // ======================================================================= //
    //  Minimal stubs — replace with FakeXrmEasy for full integration tests    //
    // ======================================================================= //

    internal sealed class StubOrgService : IOrganizationService
    {
        private readonly Entity _account;
        public StubOrgService(Entity account) => _account = account;

        public Entity Retrieve(string entityName, Guid id, Microsoft.Xrm.Sdk.Query.ColumnSet cs)
            => _account;

        public Guid Create(Entity entity) => Guid.NewGuid();
        public void Update(Entity entity) { }
        public void Delete(string entityName, Guid id) { }
        public void Associate(string entityName, Guid entityId, Relationship relationship,
                              EntityReferenceCollection relatedEntities) { }
        public void Disassociate(string entityName, Guid entityId, Relationship relationship,
                                 EntityReferenceCollection relatedEntities) { }
        public OrganizationResponse Execute(OrganizationRequest request) => new OrganizationResponse();
        public EntityCollection RetrieveMultiple(Microsoft.Xrm.Sdk.Query.QueryBase query)
            => new EntityCollection();
    }

    internal sealed class StubTracer : ITracingService
    {
        public void Trace(string format, params object[] args)
        {
            // In a real test run you can wire this to Console.WriteLine for debugging
            Console.WriteLine(string.Format(format, args));
        }
    }
}
