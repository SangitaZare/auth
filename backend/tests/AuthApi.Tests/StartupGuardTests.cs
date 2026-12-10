using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Mvc.Testing;

namespace AuthApi.Tests;

public class StartupGuardTests
{
    [Fact]
    public void Outside_Development_the_API_refuses_to_start_with_the_placeholder_signing_key()
    {
        using var factory = new WebApplicationFactory<Program>().WithWebHostBuilder(b => b.UseEnvironment("Production"));

        var ex = Assert.ThrowsAny<Exception>(() => factory.CreateClient());

        Assert.Contains("Jwt:Key", ex.ToString());
    }
}
