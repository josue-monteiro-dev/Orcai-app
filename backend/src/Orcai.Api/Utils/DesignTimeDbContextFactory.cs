using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Design;
using Orcai.Infrastructure;

namespace Orcai.Api.Utils;

public sealed class DesignTimeDbContextFactory : IDesignTimeDbContextFactory<OrcaiDbContext>
{
    public OrcaiDbContext CreateDbContext(string[] args)
    {
        var connection = Environment.GetEnvironmentVariable("ConnectionStrings__Database") ??
            "Host=localhost;Port=5433;Database=orcai;Username=orcai";
        return new OrcaiDbContext(new DbContextOptionsBuilder<OrcaiDbContext>().UseNpgsql(connection).Options, new CurrentTenant());
    }
}
