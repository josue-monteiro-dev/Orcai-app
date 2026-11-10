using System.IdentityModel.Tokens.Jwt;
using System.Security.Claims;
using System.Text;
using Microsoft.IdentityModel.Tokens;
using Orcai.Application;
using Orcai.Domain;
namespace Orcai.Api.Utils;

public sealed class JwtTokenIssuer(IConfiguration configuration) : ITokenIssuer
{
    public AuthResponse Issue(User user)
    {
        var expires = DateTime.UtcNow.AddMinutes(30);
        var token = new JwtSecurityToken(configuration["Jwt:Issuer"] ?? "Orcai", configuration["Jwt:Audience"] ?? "Orcai.Web",
            [new Claim(JwtRegisteredClaimNames.Sub, user.Id.ToString()), new Claim("admin", user.IsAdmin ? "true" : "false"), new Claim(JwtRegisteredClaimNames.Jti, Guid.NewGuid().ToString())],
            expires: expires, signingCredentials: new SigningCredentials(new SymmetricSecurityKey(Encoding.UTF8.GetBytes(configuration["Jwt:Key"]!)), SecurityAlgorithms.HmacSha256));
        return new AuthResponse(new JwtSecurityTokenHandler().WriteToken(token), expires, user.Name, user.IsAdmin);
    }
}
