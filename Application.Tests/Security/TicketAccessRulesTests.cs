using Application.Services.Accounting.TicketSrv;
using Entities.Entities.Security;
using Xunit;

namespace Application.Tests.Security;

public class TicketAccessRulesTests
{
    [Theory]
    [InlineData(null)]
    [InlineData(7L)]
    [InlineData(99L)]
    public void Super_admin_sees_every_ticket_assigned_or_not(long? ticketAdminId)
    {
        Assert.True(TicketAccessRules.CanAdminAccess(true, ticketAdminId, 7));
    }

    [Fact]
    public void Other_admin_sees_only_the_ticket_assigned_to_them()
    {
        Assert.True(TicketAccessRules.CanAdminAccess(false, 7, 7));
        Assert.False(TicketAccessRules.CanAdminAccess(false, 99, 7));
    }

    [Fact]
    public void Other_admin_cannot_open_an_unassigned_conversation()
    {
        Assert.False(TicketAccessRules.CanAdminAccess(false, null, 7));
    }

    [Fact]
    public void Unknown_current_user_sees_nothing_unless_super_admin()
    {
        Assert.False(TicketAccessRules.CanAdminAccess(false, 7, null));
        Assert.False(TicketAccessRules.CanAdminAccess(false, null, null));
    }

    [Theory]
    [InlineData("Ticket", "Admin", false, true)]
    [InlineData("TicketAdmin", "Admin", false, true)]
    [InlineData("Ticket", "Admin", true, false)]
    [InlineData("Ticket", "User", false, false)]
    [InlineData("Other", "Admin", false, false)]
    public void Queue_claim_via_support_permissions_requires_active_admin_list_and_reply_grants(
        string listController, string replyArea, bool replyGrantDeleted, bool expected)
    {
        var permissions = new[]
        {
            new Permission { Area = "Admin", Controller = listController, Action = "Get" },
            new Permission
            {
                Area = replyArea,
                Controller = "TicketMessage",
                Action = "Post",
                Deleted = replyGrantDeleted
            }
        };

        Assert.Equal(expected, TicketAccessRules.CanClaimQueue(permissions));
    }

    [Fact]
    public void Explicit_take_permission_allows_queue_claim()
    {
        var permissions = new[]
        {
            new Permission { Area = "Admin", Controller = "TicketAdmin", Action = "Take" }
        };

        Assert.True(TicketAccessRules.CanClaimQueue(permissions));
    }
}
