using Helpdesk.Api.Domain;

namespace Helpdesk.Api.Contracts.Tickets;

public sealed record TicketSummaryResponse(
    Guid Id,
    string Title,
    TicketStatus Status,
    TicketPriority Priority,
    string CreatedByUserId,
    DateTimeOffset CreatedAtUtc,
    DateTimeOffset UpdatedAtUtc);

public sealed record TicketDetailResponse(
    Guid Id,
    string Title,
    string Description,
    TicketStatus Status,
    TicketPriority Priority,
    string CreatedByUserId,
    DateTimeOffset CreatedAtUtc,
    DateTimeOffset UpdatedAtUtc,
    IReadOnlyList<CommentResponse> Comments);

public sealed record CommentResponse(
    Guid Id,
    string AuthorId,
    string Body,
    DateTimeOffset CreatedAtUtc);

public sealed record PagedResponse<T>(
    IReadOnlyList<T> Items,
    int Page,
    int PageSize,
    int TotalCount,
    int TotalPages);
