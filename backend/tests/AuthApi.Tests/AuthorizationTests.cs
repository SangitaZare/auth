using System.Net;
using System.Net.Http.Json;
using AuthApi.Models;

namespace AuthApi.Tests;

public class AuthorizationTests(ApiFactory factory) : ApiTestBase(factory)
{
    [Theory]
    [InlineData("/api/auth/me")]
    [InlineData("/api/menu")]
    [InlineData("/api/users")]
    [InlineData("/api/roles")]
    [InlineData("/api/reports")]
    public async Task Without_a_token_every_protected_endpoint_is_closed(string url)
    {
        var response = await NewClient().GetAsync(url);

        Assert.Equal(HttpStatusCode.Unauthorized, response.StatusCode);
    }

    [Fact]
    public async Task A_tampered_token_is_refused()
    {
        var (client, session) = await SamAsync();
        var parts = session.AccessToken.Split('.');
        var forged = $"{parts[0]}.{parts[1]}.{new string(parts[2].Reverse().ToArray())}";
        client.DefaultRequestHeaders.Authorization = new("Bearer", forged);

        var response = await client.GetAsync("/api/auth/me");

        Assert.Equal(HttpStatusCode.Unauthorized, response.StatusCode);
    }

    [Fact]
    public async Task A_signed_in_user_without_the_permission_gets_403_and_the_admin_gets_200()
    {
        var (sam, _) = await SamAsync();
        var (admin, _) = await AdminAsync();

        Assert.Equal(HttpStatusCode.Forbidden, (await sam.GetAsync("/api/users")).StatusCode);
        Assert.Equal(HttpStatusCode.OK, (await admin.GetAsync("/api/users")).StatusCode);
    }

    [Fact]
    public async Task A_Manager_can_read_users_but_cannot_manage_roles()
    {
        var (priya, _) = await SignedInAsync("priya@example.com", SamplePassword);

        Assert.Equal(HttpStatusCode.OK, (await priya.GetAsync("/api/users")).StatusCode);
        Assert.Equal(HttpStatusCode.Forbidden,
            (await priya.PostAsJsonAsync("/api/roles", new CreateRoleRequest("Intruder", null))).StatusCode);
    }

    [Fact]
    public async Task The_menu_only_contains_what_the_callers_permissions_allow()
    {
        var (sam, _) = await SamAsync();
        var (admin, _) = await AdminAsync();

        var samMenu = (await sam.GetFromJsonAsync<MenuItemDto[]>("/api/menu"))!.Select(m => m.Title).ToArray();
        var adminMenu = (await admin.GetFromJsonAsync<MenuItemDto[]>("/api/menu"))!.Select(m => m.Title).ToArray();

        Assert.Equal(["Dashboard", "Board"], samMenu);
        Assert.Equal(["Dashboard", "Board", "Reports", "Users", "Roles & permissions"], adminMenu);
    }

    [Fact]
    public async Task Me_returns_the_roles_and_permissions_carried_in_the_token()
    {
        var (admin, _) = await AdminAsync();

        var me = (await admin.GetFromJsonAsync<UserInfo>("/api/auth/me"))!;

        Assert.Equal(AdminEmail, me.Email);
        Assert.Equal(["Admin"], me.Roles);
        Assert.Equal(10, me.Permissions.Length);
    }

    [Fact]
    public async Task Only_users_with_users_manage_can_change_roles_or_deactivate_accounts()
    {
        var email = await RegisterAsync();
        var (admin, _) = await AdminAsync();
        var id = (await admin.GetFromJsonAsync<UserListItem[]>("/api/users"))!.Single(u => u.Email == email).Id;
        var (priya, _) = await SignedInAsync("priya@example.com", SamplePassword);   // Manager: users.read, no users.manage
        var (sam, _) = await SamAsync();

        foreach (var caller in new[] { priya, sam })
        {
            Assert.Equal(HttpStatusCode.Forbidden, (await caller.PutAsJsonAsync($"/api/users/{id}/roles", new SetIdsRequest([1]))).StatusCode);
            Assert.Equal(HttpStatusCode.Forbidden, (await caller.PutAsJsonAsync($"/api/users/{id}/active", new SetActiveRequest(false))).StatusCode);
        }
    }

    [Fact]
    public async Task A_role_change_reaches_the_user_only_after_their_next_refresh()
    {
        // The documented trade-off: permissions travel inside the access token.
        var email = await RegisterAsync();
        var (user, session) = await SignedInAsync(email, StrongPassword);
        var (admin, _) = await AdminAsync();
        var id = (await admin.GetFromJsonAsync<UserListItem[]>("/api/users"))!.Single(u => u.Email == email).Id;
        Assert.Equal(HttpStatusCode.Forbidden, (await user.GetAsync("/api/users")).StatusCode);

        var promote = await admin.PutAsJsonAsync($"/api/users/{id}/roles", new SetIdsRequest([2]));   // Manager
        Assert.Equal(HttpStatusCode.NoContent, promote.StatusCode);

        Assert.Equal(HttpStatusCode.Forbidden, (await user.GetAsync("/api/users")).StatusCode);       // old token, old claims
        var refreshed = (await (await NewClient().PostAsJsonAsync("/api/auth/refresh", new RefreshRequest(session.RefreshToken)))
            .Content.ReadFromJsonAsync<AuthResponse>())!;
        user.DefaultRequestHeaders.Authorization = new("Bearer", refreshed.AccessToken);
        Assert.Equal(HttpStatusCode.OK, (await user.GetAsync("/api/users")).StatusCode);              // new token, new claims
    }

    // ---------- guards against admin mistakes ----------

    [Fact]
    public async Task An_admin_cannot_remove_their_own_Admin_role_or_deactivate_themselves()
    {
        var (admin, session) = await AdminAsync();
        var id = session.User.Id;

        var removeRole = await admin.PutAsJsonAsync($"/api/users/{id}/roles", new SetIdsRequest([3]));
        var deactivate = await admin.PutAsJsonAsync($"/api/users/{id}/active", new SetActiveRequest(false));

        Assert.Equal(HttpStatusCode.BadRequest, removeRole.StatusCode);
        Assert.Equal(HttpStatusCode.BadRequest, deactivate.StatusCode);
    }

    [Fact]
    public async Task The_Admin_role_permissions_cannot_be_changed()
    {
        var (admin, _) = await AdminAsync();

        var response = await admin.PutAsJsonAsync("/api/roles/1/permissions", new SetIdsRequest([1]));

        Assert.Equal(HttpStatusCode.BadRequest, response.StatusCode);
    }

    [Fact]
    public async Task Unknown_permission_ids_are_rejected_instead_of_silently_dropped()
    {
        var (admin, _) = await AdminAsync();

        var response = await admin.PutAsJsonAsync("/api/roles/3/permissions", new SetIdsRequest([1, 9999]));

        Assert.Equal(HttpStatusCode.BadRequest, response.StatusCode);
    }
}
