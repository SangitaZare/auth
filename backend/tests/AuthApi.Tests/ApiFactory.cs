using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.Data.Sqlite;

namespace AuthApi.Tests;

/// <summary>
/// Starts the real API (Program.cs) against a throwaway SQLite file, in the Development environment, so the
/// migrations and the seeder run exactly as they do on a developer's machine: admin@example.com / Admin@12345,
/// plus the sample Manager (priya@example.com) and User (sam@example.com), both with Pass@12345.
/// </summary>
public class ApiFactory : WebApplicationFactory<Program>
{
    private readonly string _dbFile = Path.Combine(Path.GetTempPath(), $"authapi-tests-{Guid.NewGuid():N}.db");

    protected override void ConfigureWebHost(IWebHostBuilder builder)
    {
        builder.UseEnvironment("Development");
        builder.UseSetting("ConnectionStrings:Default", $"Data Source={_dbFile}");
    }

    protected override void Dispose(bool disposing)
    {
        base.Dispose(disposing);
        SqliteConnection.ClearAllPools();
        try { File.Delete(_dbFile); } catch (IOException) { /* a leftover temp file is harmless */ }
    }
}
