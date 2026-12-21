namespace Helpdesk.Api.Domain;

public sealed class TicketClosedException : Exception
{
    public TicketClosedException() : base("Closed tickets cannot be modified.")
    {
    }
}
