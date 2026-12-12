using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Design;

namespace HarvestLink.Core.Data;

/// <summary>Used only by "dotnet ef" to create migrations.</summary>
public class DesignTimeFactory : IDesignTimeDbContextFactory<HarvestLinkDbContext>
{
    public HarvestLinkDbContext CreateDbContext(string[] args)
    {
        var options = new DbContextOptionsBuilder<HarvestLinkDbContext>()
            .UseSqlite("Data Source=design-time.db")
            .Options;
        return new HarvestLinkDbContext(options);
    }
}
