using System.Security.Claims;
using Helpdesk.Api.Auth;
using Helpdesk.Api.Contracts.Tickets;
using Helpdesk.Api.Data;
using Helpdesk.Api.Domain;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;

namespace Helpdesk.Api.Controllers;

[ApiController]
[Authorize]
[Route("api/tickets")]
public sealed class TicketsController : ControllerBase
{
    private readonly AppDbContext _db;

    public TicketsController(AppDbContext db)
    {
        _db = db;
    }

    [HttpPost]
    [Authorize(Roles = Roles.Customer)]
    [ProducesResponseType(typeof(TicketDetailResponse), StatusCodes.Status201Created)]
    [ProducesResponseType(StatusCodes.Status400BadRequest)]
    [ProducesResponseType(StatusCodes.Status401Unauthorized)]
    [ProducesResponseType(StatusCodes.Status403Forbidden)]
    public async Task<ActionResult<TicketDetailResponse>> CreateTicket([FromBody] CreateTicketRequest request)
    {
        var userId = CurrentUserId();
        if (userId is null)
        {
            return Unauthorized();
        }

        var ticket = Ticket.Create(
            request.Title.Trim(),
            request.Description.Trim(),
            userId,
            DateTimeOffset.UtcNow);

        _db.Tickets.Add(ticket);
        await _db.SaveChangesAsync();

        var response = ToDetail(ticket);
        return CreatedAtAction(nameof(GetTicket), new { id = ticket.Id }, response);
    }

    [HttpGet]
    [Authorize(Roles = Roles.Customer + "," + Roles.Agent)]
    [ProducesResponseType(typeof(PagedResponse<TicketSummaryResponse>), StatusCodes.Status200OK)]
    [ProducesResponseType(StatusCodes.Status400BadRequest)]
    [ProducesResponseType(StatusCodes.Status401Unauthorized)]
    public async Task<ActionResult<PagedResponse<TicketSummaryResponse>>> ListTickets([FromQuery] TicketQuery query)
    {
        var userId = CurrentUserId();
        if (userId is null)
        {
            return Unauthorized();
        }

        var isAgent = User.IsInRole(Roles.Agent);
        var ticketsQuery = _db.Tickets.AsNoTracking().AsQueryable();

        if (!isAgent)
        {
            ticketsQuery = ticketsQuery.Where(ticket => ticket.CreatedByUserId == userId);
        }

        if (query.Status is not null)
        {
            ticketsQuery = ticketsQuery.Where(ticket => ticket.Status == query.Status.Value);
        }

        if (query.Priority is not null)
        {
            ticketsQuery = ticketsQuery.Where(ticket => ticket.Priority == query.Priority.Value);
        }

        var totalCount = await ticketsQuery.CountAsync();
        var items = await ticketsQuery
            .OrderByDescending(ticket => ticket.CreatedAtUtc)
            .ThenByDescending(ticket => ticket.Id)
            .Skip((query.Page - 1) * query.PageSize)
            .Take(query.PageSize)
            .Select(ticket => new TicketSummaryResponse(
                ticket.Id,
                ticket.Title,
                ticket.Status,
                ticket.Priority,
                ticket.CreatedByUserId,
                ticket.CreatedAtUtc,
                ticket.UpdatedAtUtc))
            .ToListAsync();

        var totalPages = totalCount == 0
            ? 0
            : (int)Math.Ceiling(totalCount / (double)query.PageSize);

        return Ok(new PagedResponse<TicketSummaryResponse>(
            items,
            query.Page,
            query.PageSize,
            totalCount,
            totalPages));
    }

    [HttpGet("{id:guid}")]
    [Authorize(Roles = Roles.Customer + "," + Roles.Agent)]
    [ProducesResponseType(typeof(TicketDetailResponse), StatusCodes.Status200OK)]
    [ProducesResponseType(StatusCodes.Status401Unauthorized)]
    [ProducesResponseType(StatusCodes.Status404NotFound)]
    public async Task<ActionResult<TicketDetailResponse>> GetTicket(Guid id)
    {
        var userId = CurrentUserId();
        if (userId is null)
        {
            return Unauthorized();
        }

        var ticket = await _db.Tickets
            .AsNoTracking()
            .Include(ticket => ticket.Comments)
            .SingleOrDefaultAsync(ticket => ticket.Id == id);

        if (ticket is null || (!User.IsInRole(Roles.Agent) && ticket.CreatedByUserId != userId))
        {
            return TicketNotFound();
        }

        return Ok(ToDetail(ticket));
    }

    [HttpPatch("{id:guid}")]
    [Authorize(Roles = Roles.Agent)]
    [ProducesResponseType(typeof(TicketDetailResponse), StatusCodes.Status200OK)]
    [ProducesResponseType(StatusCodes.Status400BadRequest)]
    [ProducesResponseType(StatusCodes.Status401Unauthorized)]
    [ProducesResponseType(StatusCodes.Status403Forbidden)]
    [ProducesResponseType(StatusCodes.Status404NotFound)]
    [ProducesResponseType(StatusCodes.Status409Conflict)]
    public async Task<ActionResult<TicketDetailResponse>> UpdateTicket(
        Guid id,
        [FromBody] UpdateTicketRequest request)
    {
        var ticket = await _db.Tickets
            .Include(ticket => ticket.Comments)
            .SingleOrDefaultAsync(ticket => ticket.Id == id);

        if (ticket is null)
        {
            return TicketNotFound();
        }

        try
        {
            ticket.Update(request.Status, request.Priority, DateTimeOffset.UtcNow);
        }
        catch (TicketClosedException exception)
        {
            return TicketClosedProblem(exception.Message);
        }

        await _db.SaveChangesAsync();
        return Ok(ToDetail(ticket));
    }

    [HttpPost("{id:guid}/comments")]
    [Authorize(Roles = Roles.Customer + "," + Roles.Agent)]
    [ProducesResponseType(typeof(CommentResponse), StatusCodes.Status201Created)]
    [ProducesResponseType(StatusCodes.Status400BadRequest)]
    [ProducesResponseType(StatusCodes.Status401Unauthorized)]
    [ProducesResponseType(StatusCodes.Status404NotFound)]
    [ProducesResponseType(StatusCodes.Status409Conflict)]
    public async Task<ActionResult<CommentResponse>> AddComment(
        Guid id,
        [FromBody] AddCommentRequest request)
    {
        var userId = CurrentUserId();
        if (userId is null)
        {
            return Unauthorized();
        }

        var ticket = await _db.Tickets
            .Include(ticket => ticket.Comments)
            .SingleOrDefaultAsync(ticket => ticket.Id == id);

        if (ticket is null || (!User.IsInRole(Roles.Agent) && ticket.CreatedByUserId != userId))
        {
            return TicketNotFound();
        }

        Comment comment;
        try
        {
            comment = ticket.AddComment(request.Body.Trim(), userId, DateTimeOffset.UtcNow);
        }
        catch (TicketClosedException exception)
        {
            return TicketClosedProblem(exception.Message);
        }

        _db.Comments.Add(comment);
        await _db.SaveChangesAsync();

        var response = ToComment(comment);
        return CreatedAtAction(nameof(GetTicket), new { id = ticket.Id }, response);
    }

    private string? CurrentUserId()
    {
        return User.FindFirstValue(ClaimTypes.NameIdentifier);
    }

    private ActionResult TicketNotFound()
    {
        return Problem(
            statusCode: StatusCodes.Status404NotFound,
            title: "Ticket not found",
            detail: "The ticket was not found.");
    }

    private ActionResult TicketClosedProblem(string detail)
    {
        return Problem(
            statusCode: StatusCodes.Status409Conflict,
            title: "Ticket is closed",
            detail: detail);
    }

    private static CommentResponse ToComment(Comment comment)
    {
        return new CommentResponse(
            comment.Id,
            comment.AuthorId,
            comment.Body,
            comment.CreatedAtUtc);
    }

    private static TicketDetailResponse ToDetail(Ticket ticket)
    {
        var comments = ticket.Comments
            .OrderBy(comment => comment.CreatedAtUtc)
            .ThenBy(comment => comment.Id)
            .Select(ToComment)
            .ToArray();

        return new TicketDetailResponse(
            ticket.Id,
            ticket.Title,
            ticket.Description,
            ticket.Status,
            ticket.Priority,
            ticket.CreatedByUserId,
            ticket.CreatedAtUtc,
            ticket.UpdatedAtUtc,
            comments);
    }
}
