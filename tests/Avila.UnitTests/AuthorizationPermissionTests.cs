using Avila.Platform.Authorization;

namespace Avila.UnitTests;

public sealed class AuthorizationPermissionTests
{
    [Fact]
    public void Owner_and_admin_can_manage_users_and_approvals()
    {
        Assert.True(RolePermissions.Allows("owner", Permissions.AdministrationUserManage));
        Assert.True(RolePermissions.Allows("owner", Permissions.AdministrationApprovalManage));
        Assert.True(RolePermissions.Allows("admin", Permissions.AdministrationUserManage));
        Assert.True(RolePermissions.Allows("admin", Permissions.AdministrationApprovalManage));
    }

    [Fact]
    public void Member_cannot_manage_users_or_approvals_but_can_quote()
    {
        Assert.False(RolePermissions.Allows("member", Permissions.AdministrationUserManage));
        Assert.False(RolePermissions.Allows("member", Permissions.AdministrationApprovalManage));
        Assert.True(RolePermissions.Allows("member", Permissions.SalesQuoteCreate));
        Assert.True(RolePermissions.Allows("member", Permissions.SalesQuoteRead));
    }
}
