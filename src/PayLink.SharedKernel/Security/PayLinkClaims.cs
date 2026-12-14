using System.Security.Claims;

namespace PayLink.SharedKernel.Security;

/// <summary>Claim names in PayLink access tokens, and helpers to read them in endpoints.</summary>
public static class PayLinkClaims
{
    public const string UserId = "sub";

    public const string Role = "role";

    public const string Name = "name";

    /// <summary>The logged-in user's id, or <see cref="Guid.Empty"/> for an anonymous caller.</summary>
    public static Guid GetUserId(this ClaimsPrincipal user)
    {
        ArgumentNullException.ThrowIfNull(user);
        return Guid.TryParse(user.FindFirstValue(UserId), out var id) ? id : Guid.Empty;
    }

    /// <summary>Support employee or admin.</summary>
    public static bool IsStaff(this ClaimsPrincipal user)
    {
        ArgumentNullException.ThrowIfNull(user);
        return user.IsInRole(Roles.Support) || user.IsInRole(Roles.Admin);
    }

    /// <summary>The user themselves, or staff: the rule for reading a wallet or history (US-1.03 AC3).</summary>
    public static bool CanSee(this ClaimsPrincipal user, Guid ownerId) => user.GetUserId() == ownerId || user.IsStaff();
}
