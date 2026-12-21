using System.ComponentModel.DataAnnotations;
using Helpdesk.Api.Domain;

namespace Helpdesk.Api.Contracts.Tickets;

public sealed class CreateTicketRequest
{
    [Required, StringLength(150, MinimumLength = 5)]
    public string Title { get; init; } = string.Empty;

    [Required, StringLength(4000, MinimumLength = 10)]
    public string Description { get; init; } = string.Empty;
}

public sealed class UpdateTicketRequest : IValidatableObject
{
    public TicketStatus? Status { get; init; }
    public TicketPriority? Priority { get; init; }

    public IEnumerable<ValidationResult> Validate(ValidationContext validationContext)
    {
        if (Status is null && Priority is null)
        {
            yield return new ValidationResult(
                "At least one of status or priority must be provided.",
                [nameof(Status), nameof(Priority)]);
        }
    }
}

public sealed class AddCommentRequest
{
    [Required, StringLength(2000, MinimumLength = 1)]
    public string Body { get; init; } = string.Empty;
}

public sealed class TicketQuery
{
    public TicketStatus? Status { get; init; }
    public TicketPriority? Priority { get; init; }

    [Range(1, int.MaxValue)]
    public int Page { get; init; } = 1;

    [Range(1, 50)]
    public int PageSize { get; init; } = 20;
}
