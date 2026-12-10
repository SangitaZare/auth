using System.Net;
using System.Net.Http.Json;
using AuthApi.Models;

namespace AuthApi.Tests;

public class AuthFlowTests(ApiFactory factory) : ApiTestBase(factory)
{
    // ---------- register ----------

    [Fact]
    public async Task Registering_creates_an_account_that_can_sign_in_as_a_plain_User()
    {
        var email = await RegisterAsync();

        var session = await LoginAsync(NewClient(), email, StrongPassword);

        Assert.Equal(["User"], session.User.Roles);
        Assert.Contains("tasks.view", session.User.Permissions);
        Assert.DoesNotContain("roles.manage", session.User.Permissions);
    }

    [Fact]
    public async Task A_password_that_is_too_short_or_missing_a_character_class_is_refused()
    {
        foreach (var weak in new[] { "Sh0rt!", "alllowercase1!", "ALLUPPERCASE1!", "NoDigitsHere!", "NoSymbol1234" })
        {
            var response = await NewClient().PostAsJsonAsync("/api/auth/register",
                new RegisterRequest($"weak-{Guid.NewGuid():N}@example.com", "Weak", weak));
            Assert.Equal(HttpStatusCode.BadRequest, response.StatusCode);
        }
    }

    [Fact]
    public async Task Registering_the_same_email_twice_is_a_conflict_even_in_different_letter_case()
    {
        var email = await RegisterAsync();

        var response = await NewClient().PostAsJsonAsync("/api/auth/register",
            new RegisterRequest(email.ToUpperInvariant(), "Copy", StrongPassword));

        Assert.Equal(HttpStatusCode.Conflict, response.StatusCode);
    }

    // ---------- login ----------

    [Fact]
    public async Task An_unknown_email_and_a_wrong_password_get_the_same_answer()
    {
        var email = await RegisterAsync();

        var unknown = await NewClient().PostAsJsonAsync("/api/auth/login", new LoginRequest("nobody@example.com", StrongPassword));
        var wrong = await NewClient().PostAsJsonAsync("/api/auth/login", new LoginRequest(email, "Wr0ng!Password"));

        Assert.Equal(HttpStatusCode.Unauthorized, unknown.StatusCode);
        Assert.Equal(HttpStatusCode.Unauthorized, wrong.StatusCode);
        Assert.Equal(await unknown.Content.ReadAsStringAsync(), await wrong.Content.ReadAsStringAsync());
    }

    [Fact]
    public async Task Five_wrong_passwords_lock_the_account_even_for_the_right_password()
    {
        var email = await RegisterAsync();
        var client = NewClient();

        for (var i = 0; i < 5; i++)
        {
            var wrong = await client.PostAsJsonAsync("/api/auth/login", new LoginRequest(email, "Wr0ng!Password"));
            Assert.Equal(HttpStatusCode.Unauthorized, wrong.StatusCode);
        }

        var locked = await client.PostAsJsonAsync("/api/auth/login", new LoginRequest(email, StrongPassword));
        Assert.Equal(HttpStatusCode.TooManyRequests, locked.StatusCode);
    }

    [Fact]
    public async Task A_correct_login_resets_the_failed_attempt_counter()
    {
        var email = await RegisterAsync();
        var client = NewClient();

        for (var i = 0; i < 4; i++)
            await client.PostAsJsonAsync("/api/auth/login", new LoginRequest(email, "Wr0ng!Password"));
        await LoginAsync(client, email, StrongPassword);                       // success on the 5th try
        for (var i = 0; i < 4; i++)
            await client.PostAsJsonAsync("/api/auth/login", new LoginRequest(email, "Wr0ng!Password"));

        // 4 + 4 wrong in total, but never 5 in a row: still not locked
        await LoginAsync(client, email, StrongPassword);
    }

    // ---------- refresh tokens ----------

    [Fact]
    public async Task Refreshing_gives_a_new_pair_and_the_old_refresh_token_stops_working()
    {
        var client = NewClient();
        var first = await LoginAsync(client, "sam@example.com", SamplePassword);

        var refreshed = await client.PostAsJsonAsync("/api/auth/refresh", new RefreshRequest(first.RefreshToken));
        var second = (await refreshed.Content.ReadFromJsonAsync<AuthResponse>())!;

        Assert.Equal(HttpStatusCode.OK, refreshed.StatusCode);
        Assert.NotEqual(first.RefreshToken, second.RefreshToken);
        Assert.NotEqual(first.AccessToken, second.AccessToken);
    }

    [Fact]
    public async Task Replaying_a_used_refresh_token_revokes_every_session_of_that_user()
    {
        var client = NewClient();
        var first = await LoginAsync(client, "priya@example.com", SamplePassword);
        var second = (await (await client.PostAsJsonAsync("/api/auth/refresh", new RefreshRequest(first.RefreshToken)))
            .Content.ReadFromJsonAsync<AuthResponse>())!;

        var replay = await client.PostAsJsonAsync("/api/auth/refresh", new RefreshRequest(first.RefreshToken));
        Assert.Equal(HttpStatusCode.Unauthorized, replay.StatusCode);
        Assert.Contains("reuse", await replay.Content.ReadAsStringAsync(), StringComparison.OrdinalIgnoreCase);

        // the legitimate newest token was revoked as part of the response to the suspected theft
        var afterTheft = await client.PostAsJsonAsync("/api/auth/refresh", new RefreshRequest(second.RefreshToken));
        Assert.Equal(HttpStatusCode.Unauthorized, afterTheft.StatusCode);
    }

    [Fact]
    public async Task Logging_out_revokes_the_refresh_token()
    {
        var client = NewClient();
        var session = await LoginAsync(client, "sam@example.com", SamplePassword);

        var logout = await client.PostAsJsonAsync("/api/auth/logout", new RefreshRequest(session.RefreshToken));
        var refresh = await client.PostAsJsonAsync("/api/auth/refresh", new RefreshRequest(session.RefreshToken));

        Assert.Equal(HttpStatusCode.NoContent, logout.StatusCode);
        Assert.Equal(HttpStatusCode.Unauthorized, refresh.StatusCode);
    }

    [Fact]
    public async Task An_unknown_refresh_token_is_refused()
    {
        var response = await NewClient().PostAsJsonAsync("/api/auth/refresh", new RefreshRequest("not-a-real-token"));

        Assert.Equal(HttpStatusCode.Unauthorized, response.StatusCode);
    }

    [Fact]
    public async Task Deactivating_a_user_signs_them_out_everywhere_and_blocks_new_logins()
    {
        var email = await RegisterAsync();
        var victim = await LoginAsync(NewClient(), email, StrongPassword);
        var (admin, _) = await AdminAsync();
        var users = (await admin.GetFromJsonAsync<UserListItem[]>("/api/users"))!;
        var id = users.Single(u => u.Email == email).Id;

        var deactivate = await admin.PutAsJsonAsync($"/api/users/{id}/active", new SetActiveRequest(false));

        Assert.Equal(HttpStatusCode.NoContent, deactivate.StatusCode);
        var refresh = await NewClient().PostAsJsonAsync("/api/auth/refresh", new RefreshRequest(victim.RefreshToken));
        Assert.Equal(HttpStatusCode.Unauthorized, refresh.StatusCode);
        var login = await NewClient().PostAsJsonAsync("/api/auth/login", new LoginRequest(email, StrongPassword));
        Assert.Equal(HttpStatusCode.Unauthorized, login.StatusCode);
    }
}
