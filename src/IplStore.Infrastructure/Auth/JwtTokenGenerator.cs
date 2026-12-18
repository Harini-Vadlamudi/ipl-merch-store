using System.IdentityModel.Tokens.Jwt;
using System.Security.Claims;
using System.Text;
using IplStore.Application.Abstractions;
using IplStore.Domain.Entities;
using Microsoft.Extensions.Configuration;
using Microsoft.IdentityModel.Tokens;

namespace IplStore.Infrastructure.Auth;

public sealed class JwtTokenGenerator(IConfiguration config) : IJwtTokenGenerator
{
    public string GenerateToken(UserAccount user, IReadOnlyList<Role> roles, IReadOnlyList<string> permissions)
    {
        var secret = config["Jwt:SecretKey"] ?? throw new InvalidOperationException("Jwt:SecretKey missing.");
        var key = new SymmetricSecurityKey(Encoding.UTF8.GetBytes(secret));
        var creds = new SigningCredentials(key, SecurityAlgorithms.HmacSha256);

        var claims = new List<Claim>
        {
            new(JwtRegisteredClaimNames.Sub, user.Id),
            new(JwtRegisteredClaimNames.Email, user.Email),
            new("name", user.FullName)
        };

        claims.AddRange(roles.Select(r => new Claim(ClaimTypes.Role, r.Name)));
        claims.AddRange(permissions.Select(p => new Claim("permission", p)));

        var token = new JwtSecurityToken(
            issuer: config["Jwt:Issuer"] ?? "IplStore.Api",
            audience: config["Jwt:Audience"] ?? "IplStore.Frontend",
            claims: claims,
            expires: DateTime.UtcNow.AddHours(4),
            signingCredentials: creds);

        return new JwtSecurityTokenHandler().WriteToken(token);
    }
}