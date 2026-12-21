namespace Helpdesk.Api.Domain;

public sealed class Ticket
{
    public Guid Id { get; set; }
    public string Title { get; set; } = string.Empty;
    public string Description { get; set; } = string.Empty;
    public TicketStatus Status { get; set; } = TicketStatus.Open;
    public TicketPriority Priority { get; set; } = TicketPriority.Medium;
    public string CreatedByUserId { get; set; } = string.Empty;
    public DateTimeOffset CreatedAtUtc { get; set; }
    public DateTimeOffset UpdatedAtUtc { get; set; }
    public List<Comment> Comments { get; set; } = [];

    public static Ticket Create(string title, string description, string createdByUserId, DateTimeOffset now)
    {
        return new Ticket
        {
            Id = Guid.NewGuid(),
            Title = title,
            Description = description,
            Status = TicketStatus.Open,
            Priority = TicketPriority.Medium,
            CreatedByUserId = createdByUserId,
            CreatedAtUtc = now,
            UpdatedAtUtc = now
        };
    }

    public void Update(TicketStatus? status, TicketPriority? priority, DateTimeOffset now)
    {
        EnsureNotClosed();

        if (status is not null)
        {
            Status = status.Value;
        }

        if (priority is not null)
        {
            Priority = priority.Value;
        }

        UpdatedAtUtc = now;
    }

    public Comment AddComment(string body, string authorId, DateTimeOffset now)
    {
        EnsureNotClosed();

        var comment = new Comment
        {
            Id = Guid.NewGuid(),
            TicketId = Id,
            AuthorId = authorId,
            Body = body,
            CreatedAtUtc = now
        };

        Comments.Add(comment);
        UpdatedAtUtc = now;
        return comment;
    }

    private void EnsureNotClosed()
    {
        if (Status == TicketStatus.Closed)
        {
            throw new TicketClosedException();
        }
    }
}
