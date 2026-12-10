using System.Net.Http.Headers;
using System.Net.Http.Json;
using AuthApi.Models;

namespace AuthApi.Tests;

public abstract class ApiTestBase(ApiFactory factory) : IClassFixture<ApiFactory>
{
    protected const string AdminEmail = "admin@example.com";
    protected const string AdminPassword = "Admin@12345";
    protected const string SamplePassword = "Pass@12345";
    protected const string StrongPassword = "Str0ng!Passw0rd";

    protected HttpClient NewClient() => factory.CreateClient();

    protected static async Task<AuthResponse> LoginAsync(HttpClient client, string email, string password)
    {
        var response = await client.PostAsJsonAsync("/api/auth/login", new LoginRequest(email, password));
        Assert.Equal(System.Net.HttpStatusCode.OK, response.StatusCode);
        return (await response.Content.ReadFromJsonAsync<AuthResponse>())!;
    }

    /// <summary>A client already signed in as the given user, plus the tokens it received.</summary>
    protected async Task<(HttpClient Client, AuthResponse Session)> SignedInAsync(string email, string password)
    {
        var client = NewClient();
        var session = await LoginAsync(client, email, password);
        client.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", session.AccessToken);
        return (client, session);
    }

    protected Task<(HttpClient Client, AuthResponse Session)> AdminAsync() => SignedInAsync(AdminEmail, AdminPassword);
    protected Task<(HttpClient Client, AuthResponse Session)> SamAsync() => SignedInAsync("sam@example.com", SamplePassword);

    /// <summary>Registers a brand-new account (so tests never share or damage each other's users).</summary>
    protected async Task<string> RegisterAsync(string? password = null)
    {
        var email = $"user-{Guid.NewGuid():N}@example.com";
        var response = await NewClient().PostAsJsonAsync("/api/auth/register",
            new RegisterRequest(email, "Test User", password ?? StrongPassword));
        Assert.Equal(System.Net.HttpStatusCode.Created, response.StatusCode);
        return email;
    }
}
