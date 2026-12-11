using System.Security.Claims;
using MedFlow.Core;
using MedFlow.Core.Interfaces;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Authorization.Policy;
using Microsoft.AspNetCore.Mvc;

namespace MedFlow.Api.Authorization;

/// <summary>
/// Requires the signed-in staff member's clinic role to hold the permission (see <see cref="PermissionMatrix"/>).
/// This is the only way a staff endpoint is authorized; the check happens in <see cref="PermissionAuthorizationHandler"/>.
/// </summary>
[AttributeUsage(AttributeTargets.Class | AttributeTargets.Method, AllowMultiple = true)]
public sealed class HasPermissionAttribute : AuthorizeAttribute
{
    public const string PolicyPrefix = "Permission:";
    public Permission Permission { get; }

    public HasPermissionAttribute(Permission permission)
    {
        Permission = permission;
        Policy = PolicyPrefix + permission;
    }
}

/// <summary>
/// Marks an endpoint that stays reachable for a staff member whose clinic requires two-step verification but who has
/// not turned it on yet: just what is needed to learn that and to set it up.
/// </summary>
[AttributeUsage(AttributeTargets.Class | AttributeTargets.Method)]
public sealed class AllowWithoutTwoFactorAttribute : Attribute { }

public sealed class PermissionRequirement : IAuthorizationRequirement
{
    public Permission Permission { get; }
    public PermissionRequirement(Permission permission) => Permission = permission;
}

/// <summary>
/// Central staff authorization. Resolves the caller's clinic scope from the database on every request (so a
/// deactivation or role change applies immediately), denies patient tokens, users without an active membership and
/// roles lacking the permission, and exposes the scope to the action through <see cref="ClinicScopeExtensions"/>.
/// </summary>
public sealed class PermissionAuthorizationHandler : AuthorizationHandler<PermissionRequirement>
{
    public const string TwoFactorRequiredReason = "two_factor_required";

    private readonly IClinicService _clinics;
    private readonly ITwoFactorService _twoFactor;
    public PermissionAuthorizationHandler(IClinicService clinics, ITwoFactorService twoFactor) { _clinics = clinics; _twoFactor = twoFactor; }

    protected override async Task HandleRequirementAsync(AuthorizationHandlerContext context, PermissionRequirement requirement)
    {
        if (context.User.Identity?.IsAuthenticated != true) return;
        // Portal tokens never satisfy a staff permission
        if (context.User.IsInRole(Roles.Patient)) return;
        var userId = context.User.FindFirstValue(ClaimTypes.NameIdentifier);
        if (string.IsNullOrEmpty(userId)) return;

        var http = context.Resource as HttpContext;
        var scope = http?.Items[ClinicScopeExtensions.ItemKey] as ClinicScope ?? await _clinics.ResolveScopeAsync(userId);
        if (scope == null || scope.UserId != userId) return; // no active membership: fail closed
        if (!scope.Has(requirement.Permission)) return;

        // The clinic requires two-step verification: staff without it can only reach the setup endpoints
        if (scope.RequireTwoFactor
            && http?.GetEndpoint()?.Metadata.GetMetadata<AllowWithoutTwoFactorAttribute>() == null
            && !await _twoFactor.IsEnabledAsync(userId))
        {
            context.Fail(new AuthorizationFailureReason(this, TwoFactorRequiredReason));
            return;
        }

        if (http != null) http.Items[ClinicScopeExtensions.ItemKey] = scope;
        context.Succeed(requirement);
    }
}

/// <summary>Turns the "clinic requires two-step verification" refusal into a 403 the client can recognize.</summary>
public sealed class TwoFactorRequiredResultHandler : IAuthorizationMiddlewareResultHandler
{
    private readonly AuthorizationMiddlewareResultHandler _default = new();

    public async Task HandleAsync(RequestDelegate next, HttpContext context, AuthorizationPolicy policy, PolicyAuthorizationResult authorizeResult)
    {
        if (authorizeResult.Forbidden &&
            authorizeResult.AuthorizationFailure?.FailureReasons.Any(r => r.Message == PermissionAuthorizationHandler.TwoFactorRequiredReason) == true)
        {
            context.Response.StatusCode = StatusCodes.Status403Forbidden;
            await context.Response.WriteAsJsonAsync(new
            {
                code = PermissionAuthorizationHandler.TwoFactorRequiredReason,
                error = Localization.Localizer.Get(context, "Auth.TwoFactorRequired")
            });
            return;
        }
        await _default.HandleAsync(next, context, policy, authorizeResult);
    }
}

public static class ClinicScopeExtensions
{
    public const string ItemKey = "MedFlow.ClinicScope";

    /// <summary>The scope the authorization handler resolved. Throws (-> 403) when an action was reached without one.</summary>
    public static ClinicScope GetScope(this HttpContext http) =>
        http.Items[ItemKey] as ClinicScope ?? throw new UnauthorizedAccessException("No clinic scope for this request.");

    public static ClinicScope GetScope(this ControllerBase controller) => controller.HttpContext.GetScope();
}
