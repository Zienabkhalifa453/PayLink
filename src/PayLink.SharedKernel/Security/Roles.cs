namespace PayLink.SharedKernel.Security;

/// <summary>The four roles of D-21. The value is what the access token's "role" claim holds.</summary>
public static class Roles
{
    public const string Customer = "CUSTOMER";

    public const string Agent = "AGENT";

    public const string Support = "SUPPORT";

    public const string Admin = "ADMIN";

    /// <summary>Support employees and admins (staff screens, searches, blocks).</summary>
    public static readonly string[] Staff = [Support, Admin];

    public static bool IsKnown(string role) => role is Customer or Agent or Support or Admin;
}
