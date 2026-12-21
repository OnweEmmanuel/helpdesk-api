using Helpdesk.Api.Domain;

namespace Helpdesk.Api.Tests.Domain;

public sealed class TicketTests
{
    private static readonly DateTimeOffset Now = new(2026, 12, 21, 12, 0, 0, TimeSpan.Zero);

    [Fact]
    public void Create_SetsExpectedDefaults()
    {
        var ticket = Ticket.Create("Printer is broken", "The office printer is not responding.", "user-1", Now);

        Assert.NotEqual(Guid.Empty, ticket.Id);
        Assert.Equal("Printer is broken", ticket.Title);
        Assert.Equal("The office printer is not responding.", ticket.Description);
        Assert.Equal(TicketStatus.Open, ticket.Status);
        Assert.Equal(TicketPriority.Medium, ticket.Priority);
        Assert.Equal("user-1", ticket.CreatedByUserId);
        Assert.Equal(Now, ticket.CreatedAtUtc);
        Assert.Equal(Now, ticket.UpdatedAtUtc);
        Assert.Empty(ticket.Comments);
    }

    [Fact]
    public void Update_ChangesStatusAndPriorityAndTimestamp()
    {
        var ticket = Ticket.Create("Printer is broken", "The office printer is not responding.", "user-1", Now);
        var later = Now.AddMinutes(5);

        ticket.Update(TicketStatus.InProgress, TicketPriority.High, later);

        Assert.Equal(TicketStatus.InProgress, ticket.Status);
        Assert.Equal(TicketPriority.High, ticket.Priority);
        Assert.Equal(later, ticket.UpdatedAtUtc);
        Assert.Equal(Now, ticket.CreatedAtUtc);
    }

    [Fact]
    public void Update_WithNullValues_PreservesExistingValues()
    {
        var ticket = Ticket.Create("Printer is broken", "The office printer is not responding.", "user-1", Now);
        var later = Now.AddMinutes(5);

        ticket.Update(null, TicketPriority.Urgent, later);

        Assert.Equal(TicketStatus.Open, ticket.Status);
        Assert.Equal(TicketPriority.Urgent, ticket.Priority);
        Assert.Equal(later, ticket.UpdatedAtUtc);
    }

    [Fact]
    public void AddComment_AddsCommentAndUpdatesTicketTimestamp()
    {
        var ticket = Ticket.Create("Printer is broken", "The office printer is not responding.", "user-1", Now);
        var later = Now.AddMinutes(10);

        var comment = ticket.AddComment("Looking into this now.", "agent-1", later);

        Assert.Single(ticket.Comments);
        Assert.Same(comment, ticket.Comments[0]);
        Assert.NotEqual(Guid.Empty, comment.Id);
        Assert.Equal(ticket.Id, comment.TicketId);
        Assert.Equal("agent-1", comment.AuthorId);
        Assert.Equal("Looking into this now.", comment.Body);
        Assert.Equal(later, comment.CreatedAtUtc);
        Assert.Equal(later, ticket.UpdatedAtUtc);
    }

    [Fact]
    public void ClosedTicket_RejectsUpdatesAndComments()
    {
        var ticket = Ticket.Create("Printer is broken", "The office printer is not responding.", "user-1", Now);
        ticket.Update(TicketStatus.Closed, null, Now.AddMinutes(1));

        Assert.Throws<TicketClosedException>(() =>
            ticket.Update(null, TicketPriority.Low, Now.AddMinutes(2)));
        Assert.Throws<TicketClosedException>(() =>
            ticket.AddComment("One more thing.", "user-1", Now.AddMinutes(2)));

        Assert.Equal(TicketStatus.Closed, ticket.Status);
        Assert.Equal(TicketPriority.Medium, ticket.Priority);
        Assert.Empty(ticket.Comments);
    }
}
