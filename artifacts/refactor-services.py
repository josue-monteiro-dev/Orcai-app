from pathlib import Path
p=Path('backend/src')
a=p/'Orcai.Application'; i=p/'Orcai.Infrastructure'; api=p/'Orcai.Api'
def write(path,s): path.parent.mkdir(parents=True,exist_ok=True); path.write_text(s,encoding='utf-8')
write(a/'IApplicationDbContext.cs','''using Microsoft.EntityFrameworkCore;
using Orcai.Domain;
namespace Orcai.Application;

// Persistence contract. Tenant filters and write guards remain in the EF implementation.
public interface IApplicationDbContext
{
'''+''.join(f'    DbSet<{t}> {n} {{ get; }}\n' for t,n in [('User','Users'),('Business','Businesses'),('Customer','Customers'),('ProductService','Products'),('Quote','Quotes'),('QuoteItem','QuoteItems'),('Charge','Charges')])+'''    Task<int> SaveChangesAsync(CancellationToken cancellationToken = default);
    void ClearTracking();
}
''')
f=a/'Orcai.Application.csproj'; s=f.read_text(); s=s.replace('<PackageReference Include="FluentValidation"', '<PackageReference Include="Microsoft.EntityFrameworkCore" Version="10.0.12" />\n    <PackageReference Include="FluentValidation"'); write(f,s)
f=i/'OrcaiDbContext.cs'; s=f.read_text().replace(': DbContext(options)', ': DbContext(options), IApplicationDbContext').replace('    protected override void OnModelCreating','    public void ClearTracking() => ChangeTracker.Clear();\n\n    protected override void OnModelCreating'); write(f,s)
write(a/'Notifications.cs','''namespace Orcai.Application;

public enum NotificationKind { Validation, Conflict }
public sealed record Notification(string Key, string Message, NotificationKind Kind = NotificationKind.Validation);
public interface INotificationContext
{
    IReadOnlyList<Notification> Items { get; }
    bool HasNotifications { get; }
    void Add(string key, string message, NotificationKind kind = NotificationKind.Validation);
}
public sealed class NotificationContext : INotificationContext
{
    private readonly List<Notification> items = [];
    public IReadOnlyList<Notification> Items => items.AsReadOnly();
    public bool HasNotifications => items.Count != 0;
    public void Add(string key, string message, NotificationKind kind = NotificationKind.Validation)
    {
        var notification = new Notification(key, message, kind);
        if (!items.Contains(notification)) items.Add(notification);
    }
}
public enum ServiceOutcome { Ok, Created, NoContent, NotFound, Forbidden, Unauthorized, Invalid }
public sealed record ServiceResult(ServiceOutcome Outcome, object? Value = null, string? Location = null);
public sealed record DocumentResponse(byte[] Content, string ContentType, string FileName);
''')
write(i/'Services/ServiceBase.cs','''using FluentValidation;
using Microsoft.EntityFrameworkCore;
using Orcai.Application;
using Orcai.Domain;
namespace Orcai.Infrastructure.Services;

public abstract class ServiceBase(INotificationContext notifications)
{
    protected ServiceResult Ok(object? value) => new(ServiceOutcome.Ok, value);
    protected ServiceResult Created(string location, object value) => new(ServiceOutcome.Created, value, location);
    protected ServiceResult NoContent() => new(ServiceOutcome.NoContent);
    protected ServiceResult NotFound() => new(ServiceOutcome.NotFound);
    protected ServiceResult Forbid() => new(ServiceOutcome.Forbidden);
    protected ServiceResult Unauthorized() => new(ServiceOutcome.Unauthorized);
    protected ServiceResult Invalid() => new(ServiceOutcome.Invalid);
    protected ServiceResult Reject(string message, NotificationKind kind = NotificationKind.Validation, string key = "")
    {
        notifications.Add(key, message, kind);
        return Invalid();
    }
    protected async Task<bool> Validate<T>(IValidator<T> validator, T request, CancellationToken ct)
    {
        var result = await validator.ValidateAsync(request, ct);
        foreach (var error in result.Errors) notifications.Add(error.PropertyName, error.ErrorMessage);
        return result.IsValid;
    }
    protected async Task<ServiceResult> Execute(Func<Task<ServiceResult>> action)
    {
        try { return await action(); }
        catch (BusinessRuleException ex) { return Reject(ex.Message, NotificationKind.Conflict); }
        catch (DbUpdateConcurrencyException) { return Reject("Este registro mudou em outra sessão. Atualize a página e tente novamente.", NotificationKind.Conflict); }
    }
}
''')
# Extract each existing route body into an injectable service without changing business logic.
import re
contracts=['using Orcai.Domain;\nnamespace Orcai.Application;\n']
registrations=[]
validators={'Customer':'CustomerRequest','Product':'ProductRequest','Quote':'QuoteRequest','Register':'RegisterRequest','Login':'LoginRequest','Business':'UpdateBusinessRequest'}
def transform(s):
    s=s.replace('OrcaiDbContext','IApplicationDbContext').replace('db.ChangeTracker.Clear()','db.ClearTracking()').replace('IResult','ServiceResult').replace('Results.','').replace('ChargeEndpoints.Status','ChargeService.Status')
    s=re.sub(r'var (v|validation) = await new (\w+)Validator\(\).ValidateAsync\((\w+), ct\);\s*if \(!\1.IsValid\) return ValidationProblem\(\1.ToDictionary\(\)\);',lambda m:f'if (!await Validate({m[2].lower()}Validator, {m[3]}, ct)) return Invalid();',s)
    s=re.sub(r'Conflict\(new \{ detail = ("[^"]*") \}\)',r'Reject(\1, NotificationKind.Conflict)',s)
    s=re.sub(r'BadRequest\(new \{ detail = ("[^"]*") \}\)',r'Reject(\1)',s)
    s=s.replace('private static async Task<ServiceResult>', 'private async Task<ServiceResult>').replace('private static async Task<ServiceResult?>', 'private async Task<ServiceResult?>')
    return s

def extract(text,cls,methodnames,extra='',tail='',prefix=''):
    # Match lambda bodies through the route terminator; nested lambdas do not contain route endings.
    pattern=r'(\w+)\.Map(Get|Post|Put|Delete)\("([^"]*)", (?:async )?\((.*?)\) =>\s*(.*?)(\);|\)\.Require(?:Authorization|RateLimiting)\([^;]*;)'
    matches=list(re.finditer(pattern,text,re.S))
    assert len(matches)==len(methodnames),(cls,len(matches),len(methodnames))
    services=[]; signatures=[]
    for m,name in reversed(list(zip(matches,methodnames))):
        params=m[4].split(', ') if m[4] else []
        external=[x for x in params if not any(t in x for t in ['OrcaiDbContext','ICurrentTenant','CurrentTenant','HttpContext','IPasswordHasher'])]
        args=', '.join(x.split(' ')[-1] for x in external)
        signatures.insert(0,f'    Task<ServiceResult> {name}({", ".join(external)});')
        body=m[5].strip()
        body=body.replace('context.Response.Headers.CacheControl = "no-store";','')
        if not body.startswith('{'): body='{ return '+body+'; }'
        body=transform(body)
        services.insert(0,f'    public Task<ServiceResult> {name}({", ".join(external)}) => Execute(async () =>\n        {body});\n')
        endpointparams=external[:-1]+[f'I{cls} service']+external[-1:]
        call=f'(await service.{name}({args})).ToHttpResult(notifications)'
        endpointparams.insert(-1,'INotificationContext notifications')
        if cls=='PublicQuoteService' and name=='Get':
            endpointparams.insert(-1,'HttpContext context')
            call='{ context.Response.Headers.CacheControl = "no-store"; return '+call+'; }'
        text=text[:m.start()]+f'{m[1]}.Map{m[2]}("{m[3]}", async ({", ".join(endpointparams)}) => {call}'+m[6]+text[m.end():]
    used=[(v,t) for v,t in validators.items() if f'{v.lower()}Validator' in ''.join(services)+transform(tail)]
    deps='IApplicationDbContext db, ICurrentTenant tenant, INotificationContext notifications'+''.join(f', IValidator<{t}> {v.lower()}Validator' for v,t in used)+extra
    write(i/f'Services/{cls}.cs',f'''using FluentValidation;
using Microsoft.EntityFrameworkCore;
using Microsoft.AspNetCore.Identity;
using Npgsql;
using System.Text.RegularExpressions;
using Orcai.Application;
using Orcai.Domain;
namespace Orcai.Infrastructure.Services;

public sealed class {cls}({deps}) : ServiceBase(notifications), I{cls}
{{
'''+prefix+'\n'.join(services)+transform(tail)+'\n}\n')
    contracts.append(f'public interface I{cls}\n{{\n'+'\n'.join(signatures)+'\n}\n')
    registrations.append(f'        services.AddScoped<I{cls}, {cls}>();')
    return text

for filename,cls,names in [
 ('CatalogEndpoints','CatalogService',['ListCustomers','GetCustomer','CreateCustomer','UpdateCustomer','DeleteCustomer','ListProducts','CreateProduct','UpdateProduct','DeleteProduct']),
 ('QuoteEndpoints','QuoteService',['List','Get','CreateQuote','Update','Delete','Send','Duplicate']),
 ('PublicQuoteEndpoints','PublicQuoteService',['Get','Approve','RejectQuote']),
 ('ChargeEndpoints','ChargeService',['List','Get','Create','MarkPaid']),
 ('DashboardEndpoints','DashboardService',['Summary'])]:
    f=api/(filename+'.cs'); text=f.read_text(); start=text.index('    public static void Map'); end=text.find('\n    private ',start)
    if end==-1: end=text.find('\n    public static ChargeStatus',start)
    if end==-1: end=text.rfind('\n}')
    tail=text[end:text.rfind('\n}')]; route=text[start:end]
    route=extract(route,cls,names,tail=tail)
    write(f,'using Orcai.Application;\nusing Orcai.Domain;\nnamespace Orcai.Api;\n\npublic static class '+filename+'\n{\n'+route+'\n}\n')
# Auth/business moved out of composition root.
f=api/'Program.cs'; s=f.read_text(); start=s.index('app.MapPost("/api/auth/register"'); end=s.index('if (args.Contains("--migrate"))')
routes=s[start:end]
# token creation becomes a dedicated provider
routes=routes.replace('IssueToken(user)','tokens.Issue(user)')
routes=extract(routes,'AccountService',['Register','Login','GetBusiness','UpdateBusiness'],extra=', IPasswordHasher<User> hasher, ITokenIssuer tokens',tail='    private static BusinessResponse ToResponse(Business b) => new(b.Id, b.Name, b.Document, b.Email, b.Phone, b.WhatsApp, b.LogoUrl, b.Address);',prefix='    private static readonly string DummyHash = new PasswordHasher<User>(Microsoft.Extensions.Options.Options.Create(new PasswordHasherOptions { IterationCount = 210_000 })).HashPassword(new User(), Guid.NewGuid().ToString());\n')
af=i/'Services/AccountService.cs'; write(af,af.read_text().replace('DummyPassword.Hash','DummyHash'))
write(api/'AccountEndpoints.cs','using Orcai.Application;\nnamespace Orcai.Api;\npublic static class AccountEndpoints\n{\n public static void MapAccounts(this WebApplication app)\n {\n'+routes+'\n }\n}\n')
s=s[:start]+'app.MapAccounts();\n'+s[end:]; s=s[:s.index('\nAuthResponse IssueToken')]+ '\npublic partial class Program { }\n'
s=s.replace('builder.Services.AddScoped<CurrentTenant>();\nbuilder.Services.AddScoped<ICurrentTenant>(sp => sp.GetRequiredService<CurrentTenant>());','builder.Services.AddOrcaiServices();\nbuilder.Services.AddScoped<ITokenIssuer, JwtTokenIssuer>();\nbuilder.Services.AddScoped<IQuoteDocumentRenderer, QuoteDocumentRenderer>();')
s=s.replace('var db = context.RequestServices.GetRequiredService<OrcaiDbContext>();\n        var id = await db.Businesses.IgnoreQueryFilters().Where(x => x.OwnerId == owner)\n            .Select(x => (Guid?)x.Id).SingleOrDefaultAsync(context.RequestAborted);','var id = await context.RequestServices.GetRequiredService<ITenantService>().FindBusiness(owner, context.RequestAborted);')
write(f,s)
# Mutable tenant is abstracted for capability lookup, registration remains scoped.
f=a/'Contracts.cs'; write(f,f.read_text().replace('Guid? BusinessId { get; }','Guid? BusinessId { get; set; }'))
write(i/'CurrentTenant.cs','using Orcai.Application;\nnamespace Orcai.Infrastructure;\npublic sealed class CurrentTenant : ICurrentTenant { public Guid? BusinessId { get; set; } }\n')
f=i/'Services/PublicQuoteService.cs'; write(f,f.read_text().replace('CurrentTenant tenant','ICurrentTenant tenant').replace('IICurrentTenant','ICurrentTenant'))
write(api/'JwtTokenIssuer.cs','''using System.IdentityModel.Tokens.Jwt;
using System.Security.Claims;
using System.Text;
using Microsoft.IdentityModel.Tokens;
using Orcai.Application;
using Orcai.Domain;
namespace Orcai.Api;
public sealed class JwtTokenIssuer(IConfiguration configuration) : ITokenIssuer
{
    public AuthResponse Issue(User user)
    {
        var expires = DateTime.UtcNow.AddMinutes(30);
        var token = new JwtSecurityToken(configuration["Jwt:Issuer"] ?? "Orcai", configuration["Jwt:Audience"] ?? "Orcai.Web",
            [new Claim(JwtRegisteredClaimNames.Sub, user.Id.ToString()), new Claim(JwtRegisteredClaimNames.Jti, Guid.NewGuid().ToString())],
            expires: expires, signingCredentials: new SigningCredentials(new SymmetricSecurityKey(Encoding.UTF8.GetBytes(configuration["Jwt:Key"]!)), SecurityAlgorithms.HmacSha256));
        return new AuthResponse(new JwtSecurityTokenHandler().WriteToken(token), expires, user.Name);
    }
}
''')
contracts.append('public interface ITokenIssuer { AuthResponse Issue(User user); }\npublic interface ITenantService { Task<Guid?> FindBusiness(Guid owner, CancellationToken ct); }\npublic interface IQuoteDocumentRenderer { Task<byte[]> Render(Quote quote, Business business, Customer customer, CancellationToken ct); }\n')
write(i/'Services/TenantService.cs','''using Microsoft.EntityFrameworkCore;
using Orcai.Application;
namespace Orcai.Infrastructure.Services;
public sealed class TenantService(IApplicationDbContext db) : ITenantService
{
    public Task<Guid?> FindBusiness(Guid owner, CancellationToken ct) => db.Businesses.IgnoreQueryFilters().Where(x => x.OwnerId == owner).Select(x => (Guid?)x.Id).SingleOrDefaultAsync(ct);
}
''')
f=api/'QuotePdf.cs'; s=f.read_text(); start=s.index('    public static void MapQuotePdf'); end=s.index('    public static byte[] Render'); route=s[start:end]; route=route.replace('var logo = await SafeLogo.Download(business.LogoUrl, ct);','var content = await renderer.Render(q, business, customer, ct);').replace('Results.File(Render(q, business, customer, logo), "application/pdf", q.Number + ".pdf")','Results.Ok(new DocumentResponse(content, "application/pdf", q.Number + ".pdf"))'); route=extract(route,'QuoteDocumentService',['Get'],extra=', IQuoteDocumentRenderer renderer'); write(f,s[:start]+route+s[end:]);
write(api/'QuoteDocumentRenderer.cs','''using Orcai.Application;
using Orcai.Domain;
namespace Orcai.Api;
public sealed class QuoteDocumentRenderer : IQuoteDocumentRenderer
{
    public async Task<byte[]> Render(Quote quote, Business business, Customer customer, CancellationToken ct) =>
        QuotePdf.Render(quote, business, customer, await SafeLogo.Download(business.LogoUrl, ct));
}
''')
write(a/'Services.cs','\n'.join(contracts))
write(i/'DependencyInjection.cs','''using FluentValidation;
using Microsoft.Extensions.DependencyInjection;
using Orcai.Application;
using Orcai.Infrastructure.Services;
namespace Orcai.Infrastructure;
public static class DependencyInjection
{
    public static IServiceCollection AddOrcaiServices(this IServiceCollection services)
    {
        services.AddScoped<CurrentTenant>();
        services.AddScoped<ICurrentTenant>(sp => sp.GetRequiredService<CurrentTenant>());
        services.AddScoped<IApplicationDbContext>(sp => sp.GetRequiredService<OrcaiDbContext>());
        services.AddScoped<INotificationContext, NotificationContext>();
        services.AddScoped<ITenantService, TenantService>();
'''+ '\n'.join(registrations)+'\n'+''.join(f'        services.AddScoped<IValidator<{t}>, {v}Validator>();\n' for v,t in validators.items())+'''        return services;
    }
}
''')
f=i/'Orcai.Infrastructure.csproj'; write(f,f.read_text().replace('<ItemGroup>','<ItemGroup>\n    <FrameworkReference Include="Microsoft.AspNetCore.App" />',1))
write(api/'ServiceResultExtensions.cs','''using Orcai.Application;
namespace Orcai.Api;

public static class ServiceResultExtensions
{
    public static IResult ToHttpResult(this ServiceResult result, INotificationContext notifications)
    {
        if (notifications.HasNotifications)
        {
            var errors = notifications.Items.GroupBy(x => x.Key).ToDictionary(x => x.Key, x => x.Select(n => n.Message).Distinct().ToArray());
            var status = notifications.Items.Any(x => x.Kind == NotificationKind.Conflict) ? 409 : 400;
            return Results.ValidationProblem(errors, statusCode: status, detail: string.Join(" ", notifications.Items.Select(x => x.Message)));
        }
        return result.Outcome switch
        {
            ServiceOutcome.Ok when result.Value is DocumentResponse document => Results.File(document.Content, document.ContentType, document.FileName),
            ServiceOutcome.Ok => Results.Ok(result.Value),
            ServiceOutcome.Created => Results.Created(result.Location!, result.Value),
            ServiceOutcome.NoContent => Results.NoContent(),
            ServiceOutcome.NotFound => Results.NotFound(),
            ServiceOutcome.Forbidden => Results.Forbid(),
            ServiceOutcome.Unauthorized => Results.Unauthorized(),
            _ => throw new InvalidOperationException("Invalid service outcome without notifications.")
        };
    }
}
''')
f=api/'QuotePdf.cs'; write(f,'using Orcai.Application;\n'+f.read_text())
