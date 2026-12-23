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
    public void Primary_admin_can_manage_every_ticket(long? ticketAdminId)
    {
        Assert.True(TicketAccessRules.CanManageTicket(true, ticketAdminId, 7));
    }

    [Fact]
    public void Ordinary_admin_can_manage_only_their_own_assignment()
    {
        Assert.True(TicketAccessRules.CanManageTicket(false, 7, 7));
        Assert.False(TicketAccessRules.CanManageTicket(false, 99, 7));
    }

    [Fact]
    public void Ordinary_admin_cannot_manage_an_unassigned_ticket()
    {
        Assert.False(TicketAccessRules.CanManageTicket(false, null, 7));
    }

    [Fact]
    public void Unknown_current_user_cannot_manage_an_assignment()
    {
        Assert.False(TicketAccessRules.CanManageTicket(false, 7, null));
        Assert.False(TicketAccessRules.CanManageTicket(false, null, null));
    }

    [Fact]
    public void List_and_reply_grants_do_not_allow_picking_up_tickets()
    {
        var permissions = new[]
        {
            new Permission { Area = "Admin", Controller = "Ticket", Action = "Get" },
            new Permission { Area = "Admin", Controller = "TicketMessage", Action = "Post" }
        };

        Assert.False(TicketAccessRules.CanClaimQueue(permissions));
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
