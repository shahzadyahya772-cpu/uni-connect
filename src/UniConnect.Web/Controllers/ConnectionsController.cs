using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Identity;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;
using UniConnect.Core.Entities;
using UniConnect.Core.Enums;
using UniConnect.Infrastructure.Data;
using UniConnect.Infrastructure.Services;
using UniConnect.Web.Helpers;
using UniConnect.Web.ViewModels.Connections;

namespace UniConnect.Web.Controllers;

[Authorize]
public class ConnectionsController : Controller
{
    private readonly ApplicationDbContext _db;
    private readonly ConnectionService _connectionService;
    private readonly UserManager<Student> _userManager;

    public ConnectionsController(
        ApplicationDbContext db,
        ConnectionService connectionService,
        UserManager<Student> userManager)
    {
        _db = db;
        _connectionService = connectionService;
        _userManager = userManager;
    }

    [HttpGet]
    public async Task<IActionResult> Index(CancellationToken cancellationToken)
    {
        var currentId = _userManager.GetUserId(User);
        if (string.IsNullOrWhiteSpace(currentId))
        {
            return Challenge();
        }

        var requests = await _db.ConnectionRequests
            .AsNoTracking()
            .Include(c => c.FromStudent)
            .Include(c => c.ToStudent)
            .Where(c => c.FromStudentId == currentId || c.ToStudentId == currentId)
            .OrderByDescending(c => c.CreatedAtUtc)
            .ToListAsync(cancellationToken);

        var model = new ConnectionsViewModel();

        foreach (var request in requests)
        {
            var isIncoming = request.ToStudentId == currentId;
            var other = isIncoming ? request.FromStudent : request.ToStudent;
            var card = new ConnectionCardViewModel
            {
                RequestId = request.Id,
                OtherStudentId = other?.Id ?? string.Empty,
                OtherName = other?.FullName ?? "Student",
                Initials = other?.Initials ?? "?",
                AvatarTone = UiConstants.Tone(other?.Id),
                Type = request.Type,
                TypeLabel = UiConstants.ConnectionTypeLabel(request.Type),
                Reason = request.MatchReason,
                CreatedAtUtc = request.CreatedAtUtc,
                CreatedAgo = UiConstants.TimeAgo(request.CreatedAtUtc),
                RespondedAgo = request.RespondedAtUtc.HasValue ? UiConstants.TimeAgo(request.RespondedAtUtc.Value) : null,
                IsIncoming = isIncoming,
                IsOutgoing = !isIncoming,
                CanRespond = isIncoming && request.Status == ConnectionStatus.Pending,
                // NFR-04: only accepted connections ever receive contact details.
                ContactEmail = request.Status == ConnectionStatus.Accepted ? other?.Email : null
            };

            switch (request.Status)
            {
                case ConnectionStatus.Pending when isIncoming:
                    model.Incoming.Add(card);
                    break;
                case ConnectionStatus.Pending:
                    model.Outgoing.Add(card);
                    break;
                case ConnectionStatus.Accepted:
                    model.Accepted.Add(card);
                    break;
                default:
                    model.Declined.Add(card);
                    break;
            }
        }

        return View(model);
    }

    [HttpPost]
    public async Task<IActionResult> Create(
        string toStudentId,
        ConnectionType type,
        string matchReason,
        string? returnUrl,
        CancellationToken cancellationToken)
    {
        var currentId = _userManager.GetUserId(User);
        if (string.IsNullOrWhiteSpace(currentId))
        {
            return Challenge();
        }

        var result = await _connectionService.SendRequestAsync(currentId, toStudentId, type, matchReason, cancellationToken);
        TempData[result.Succeeded ? "Success" : "Error"] = result.Message;

        if (!string.IsNullOrWhiteSpace(returnUrl) && Url.IsLocalUrl(returnUrl))
        {
            return Redirect(returnUrl);
        }

        return RedirectToAction("Index", "Dashboard");
    }

    [HttpPost]
    public async Task<IActionResult> Respond(int requestId, bool accept, string? returnUrl, CancellationToken cancellationToken)
    {
        var currentId = _userManager.GetUserId(User);
        if (string.IsNullOrWhiteSpace(currentId))
        {
            return Challenge();
        }

        var result = await _connectionService.RespondToRequestAsync(requestId, currentId, accept, cancellationToken);
        TempData[result.Succeeded ? "Success" : "Error"] = result.Message;

        if (!string.IsNullOrWhiteSpace(returnUrl) && Url.IsLocalUrl(returnUrl))
        {
            return Redirect(returnUrl);
        }

        return RedirectToAction(nameof(Index));
    }

    [HttpPost]
    public async Task<IActionResult> Cancel(int requestId, string? returnUrl, CancellationToken cancellationToken)
    {
        var currentId = _userManager.GetUserId(User);
        if (string.IsNullOrWhiteSpace(currentId))
        {
            return Challenge();
        }

        var result = await _connectionService.CancelRequestAsync(requestId, currentId, cancellationToken);
        TempData[result.Succeeded ? "Success" : "Error"] = result.Message;

        if (!string.IsNullOrWhiteSpace(returnUrl) && Url.IsLocalUrl(returnUrl))
        {
            return Redirect(returnUrl);
        }

        return RedirectToAction(nameof(Index));
    }
}
