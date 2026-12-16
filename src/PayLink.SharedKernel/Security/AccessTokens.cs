using System.Text;
using Microsoft.Extensions.Options;
using Microsoft.IdentityModel.JsonWebTokens;
using Microsoft.IdentityModel.Tokens;

namespace PayLink.SharedKernel.Security;

/// <summary>Issues the bearer token a user gets at login (D-21: token-based, one role per user).</summary>
public interface IAccessTokenIssuer
{
    AccessToken Issue(Guid userId, string role, string name);
}

public sealed record AccessToken(string Token, DateTimeOffset ExpiresAt);

/// <summary>Signed JWT with the claims sub (user id), role and name.</summary>
internal sealed class JwtAccessTokenIssuer(IOptions<AuthOptions> options, TimeProvider clock) : IAccessTokenIssuer
{
    public AccessToken Issue(Guid userId, string role, string name)
    {
        var settings = options.Value;
        var now = clock.GetUtcNow();
        var expiresAt = now.AddMinutes(settings.TokenLifetimeMinutes);

        var token = new JsonWebTokenHandler().CreateToken(new SecurityTokenDescriptor
        {
            Issuer = settings.Issuer,
            Audience = settings.Audience,
            IssuedAt = now.UtcDateTime,
            NotBefore = now.UtcDateTime,
            Expires = expiresAt.UtcDateTime,
            Claims = new Dictionary<string, object>
            {
                [PayLinkClaims.UserId] = userId.ToString(),
                [PayLinkClaims.Role] = role,
                [PayLinkClaims.Name] = name,
            },
            SigningCredentials = new SigningCredentials(SigningKey(settings), SecurityAlgorithms.HmacSha256),
        });

        return new AccessToken(token, expiresAt);
    }

    internal static SymmetricSecurityKey SigningKey(AuthOptions settings) =>
        new(Encoding.UTF8.GetBytes(settings.SigningKey));
}
