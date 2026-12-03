using Microsoft.EntityFrameworkCore.Design;

namespace Journey.Data;

/// <summary>Used only by <c>dotnet ef</c> to create migrations.</summary>
public sealed class DesignTimeFactory : IDesignTimeDbContextFactory<JourneyDbContext>
{
    public JourneyDbContext CreateDbContext(string[] args) =>
        new(JourneyDbContext.OptionsFor(Path.Combine(Path.GetTempPath(), "journey-design.db")));
}
