// =============================================================================
//  PluginBase.cs
//  Halyse Technologies — D365 Credit Limit Plugin
//
//  Enterprise base class that every plugin in this assembly inherits.
//  Responsibilities:
//    • Validate execution context (depth, stage, entity)
//    • Provide a strongly-typed LocalPluginContext helper
//    • Centralise tracing and exception handling
//    • Guard against infinite recursion (depth > 1)
// =============================================================================

using System;
using Microsoft.Xrm.Sdk;

namespace Halyse.D365.CreditLimitPlugin
{
    /// <summary>
    /// Abstract base plugin. Concrete plugins implement
    /// <see cref="ExecuteBusinessLogic(LocalPluginContext)"/> only.
    /// </summary>
    public abstract class PluginBase : IPlugin
    {
        // ------------------------------------------------------------------ //
        //  Registration contract                                              //
        // ------------------------------------------------------------------ //

        /// <summary>Entity logical name this plugin is registered for.</summary>
        protected abstract string EntityLogicalName { get; }

        /// <summary>Expected message name, e.g. "Update", "Create".</summary>
        protected abstract string MessageName { get; }

        // ------------------------------------------------------------------ //
        //  IPlugin entry point                                                //
        // ------------------------------------------------------------------ //

        public void Execute(IServiceProvider serviceProvider)
        {
            if (serviceProvider == null)
                throw new ArgumentNullException(nameof(serviceProvider));

            var context = (IPluginExecutionContext)serviceProvider
                .GetService(typeof(IPluginExecutionContext));

            var tracingService = (ITracingService)serviceProvider
                .GetService(typeof(ITracingService));

            tracingService.Trace(
                $"[{GetType().Name}] Entering. Entity={context.PrimaryEntityName} " +
                $"Message={context.MessageName} Stage={context.Stage} Depth={context.Depth}");

            // Guard: skip if called from another plugin (depth > 1 = infinite loop risk)
            if (context.Depth > 1)
            {
                tracingService.Trace("Depth > 1 — skipping to avoid recursion.");
                return;
            }

            // Guard: verify entity and message match registration
            if (!context.PrimaryEntityName.Equals(EntityLogicalName, StringComparison.OrdinalIgnoreCase))
            {
                tracingService.Trace($"Entity mismatch: expected {EntityLogicalName}. Exiting.");
                return;
            }

            if (!context.MessageName.Equals(MessageName, StringComparison.OrdinalIgnoreCase))
            {
                tracingService.Trace($"Message mismatch: expected {MessageName}. Exiting.");
                return;
            }

            var serviceFactory = (IOrganizationServiceFactory)serviceProvider
                .GetService(typeof(IOrganizationServiceFactory));

            // Use the initiating user's context for auditing; use SYSTEM for
            // privileged operations performed later in business logic.
            var userService   = serviceFactory.CreateOrganizationService(context.UserId);
            var systemService = serviceFactory.CreateOrganizationService(null);  // SYSTEM

            var localContext = new LocalPluginContext(
                context, tracingService, userService, systemService);

            try
            {
                ExecuteBusinessLogic(localContext);
            }
            catch (InvalidPluginExecutionException)
            {
                // Already a user-facing error — re-throw as-is
                throw;
            }
            catch (Exception ex)
            {
                tracingService.Trace($"Unhandled exception: {ex}");
                throw new InvalidPluginExecutionException(
                    $"An unexpected error occurred in {GetType().Name}. " +
                    "Please contact your system administrator. " +
                    $"Details: {ex.Message}", ex);
            }
            finally
            {
                tracingService.Trace($"[{GetType().Name}] Exiting.");
            }
        }

        // ------------------------------------------------------------------ //
        //  Abstract hook for concrete plugin logic                           //
        // ------------------------------------------------------------------ //

        protected abstract void ExecuteBusinessLogic(LocalPluginContext context);
    }

    // ======================================================================= //
    //  LocalPluginContext — strongly-typed wrapper                            //
    // ======================================================================= //

    /// <summary>
    /// Bundles all plugin context objects into a single parameter.
    /// Provides typed helpers for pre-image and target entity access.
    /// </summary>
    public sealed class LocalPluginContext
    {
        public IPluginExecutionContext ExecutionContext  { get; }
        public ITracingService         Tracing          { get; }
        /// <summary>Service running as the triggering user (for audited writes).</summary>
        public IOrganizationService    UserService      { get; }
        /// <summary>Service running as SYSTEM (for privileged background reads).</summary>
        public IOrganizationService    SystemService    { get; }

        public LocalPluginContext(
            IPluginExecutionContext executionContext,
            ITracingService tracingService,
            IOrganizationService userService,
            IOrganizationService systemService)
        {
            ExecutionContext = executionContext;
            Tracing         = tracingService;
            UserService     = userService;
            SystemService   = systemService;
        }

        // ------------------------------------------------------------------ //
        //  Convenience accessors                                              //
        // ------------------------------------------------------------------ //

        /// <summary>Target entity (what was created/updated).</summary>
        public Entity Target =>
            ExecutionContext.InputParameters.Contains("Target") &&
            ExecutionContext.InputParameters["Target"] is Entity e ? e : null!;

        /// <summary>Pre-image snapshot (values before the update).</summary>
        public Entity? PreImage =>
            ExecutionContext.PreEntityImages.Contains("PreImage")
                ? ExecutionContext.PreEntityImages["PreImage"]
                : null;

        /// <summary>Post-image snapshot (values after the update, if registered).</summary>
        public Entity? PostImage =>
            ExecutionContext.PostEntityImages.Contains("PostImage")
                ? ExecutionContext.PostEntityImages["PostImage"]
                : null;

        /// <summary>
        /// Merge Target + PreImage to get the "full" entity state at time of update.
        /// Target only contains changed fields; PreImage has everything else.
        /// </summary>
        public T? GetMergedValue<T>(string attributeName)
        {
            // Changed value wins
            if (Target?.Contains(attributeName) == true)
                return Target.GetAttributeValue<T>(attributeName);

            // Fall back to pre-image
            if (PreImage?.Contains(attributeName) == true)
                return PreImage.GetAttributeValue<T>(attributeName);

            return default;
        }
    }
}
