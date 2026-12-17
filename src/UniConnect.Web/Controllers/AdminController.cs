using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Identity;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;
using UniConnect.Core.Entities;
using UniConnect.Core.Enums;
using UniConnect.Infrastructure.Data;
using UniConnect.Web.Helpers;
using UniConnect.Web.ViewModels.Admin;

namespace UniConnect.Web.Controllers;

[Authorize(Roles = DbSeeder.AdminRole)]
public class AdminController : Controller
{
    private readonly ApplicationDbContext _db;
    private readonly UserManager<Student> _userManager;

    public AdminController(ApplicationDbContext db, UserManager<Student> userManager)
    {
        _db = db;
        _userManager = userManager;
    }

    [HttpGet]
    public async Task<IActionResult> Index(string status = "Pending", CancellationToken cancellationToken = default)
    {
        var filter = NormalizeFilter(status);

        var all = await _db.AdminReviewItems
            .AsNoTracking()
            .Include(a => a.ReportedByStudent)
            .OrderByDescending(a => a.CreatedAtUtc)
            .ToListAsync(cancellationToken);

        var filtered = filter switch
        {
            "Approved" => all.Where(a => a.Status == ReviewStatus.Approved).ToList(),
            "Rejected" => all.Where(a => a.Status == ReviewStatus.Rejected).ToList(),
            "All" => all,
            _ => all.Where(a => a.Status == ReviewStatus.Pending).ToList()
        };

        var groupIds = filtered
            .Where(a => a.TargetType == ReviewTargetType.Group && int.TryParse(a.TargetId, out _))
            .Select(a => int.Parse(a.TargetId))
            .Distinct()
            .ToList();
        var studentIds = filtered
            .Where(a => a.TargetType == ReviewTargetType.Student)
            .Select(a => a.TargetId)
            .Distinct()
            .ToList();
        var requestIds = filtered
            .Where(a => a.TargetType == ReviewTargetType.ConnectionRequest && int.TryParse(a.TargetId, out _))
            .Select(a => int.Parse(a.TargetId))
            .Distinct()
            .ToList();

        var groupNames = await _db.Groups.AsNoTracking()
            .Where(g => groupIds.Contains(g.Id))
            .Select(g => new { g.Id, g.Name })
            .ToDictionaryAsync(g => g.Id, g => g.Name, cancellationToken);

        var studentNames = await _db.Users.AsNoTracking()
            .Where(s => studentIds.Contains(s.Id))
            .Select(s => new { s.Id, s.FullName })
            .ToDictionaryAsync(s => s.Id, s => s.FullName, cancellationToken);

        var requestLabels = await _db.ConnectionRequests.AsNoTracking()
            .Where(c => requestIds.Contains(c.Id))
            .Select(c => new
            {
                c.Id,
                Label = (c.FromStudent != null ? c.FromStudent.FullName : "Student") + " → " +
                        (c.ToStudent != null ? c.ToStudent.FullName : "Student")
            })
            .ToDictionaryAsync(c => c.Id, c => c.Label, cancellationToken);

        var model = new AdminIndexViewModel
        {
            CurrentFilter = filter,
            PendingCount = all.Count(a => a.Status == ReviewStatus.Pending),
            ApprovedCount = all.Count(a => a.Status == ReviewStatus.Approved),
            RejectedCount = all.Count(a => a.Status == ReviewStatus.Rejected),
            AllCount = all.Count,
            Items = filtered.Select(item =>
            {
                var (label, exists, url) = ResolveTarget(item, groupNames, studentNames, requestLabels);
                return new AdminReviewItemViewModel
                {
                    Id = item.Id,
                    TargetKind = item.TargetType,
                    TargetTypeLabel = UiConstants.ReviewTargetLabel(item.TargetType),
                    TargetId = item.TargetId,
                    TargetLabel = label,
                    TargetExists = exists,
                    TargetUrl = url,
                    Reason = item.Reason,
                    Status = item.Status,
                    StatusLabel = UiConstants.StatusLabel(item.Status),
                    ReporterName = item.ReportedByStudent?.FullName ?? "Student",
                    CreatedAtUtc = item.CreatedAtUtc,
                    CreatedAgo = UiConstants.TimeAgo(item.CreatedAtUtc),
                    ReviewedAgo = item.ReviewedAtUtc.HasValue ? UiConstants.TimeAgo(item.ReviewedAtUtc.Value) : null
                };
            }).ToList()
        };

        model.ReturnUrl = Url.Action(nameof(Index), "Admin", new { status = filter }) ?? "/Admin";
        return View(model);
    }

    [HttpPost]
    public async Task<IActionResult> Review(int id, string decision, string? returnUrl, CancellationToken cancellationToken)
    {
        var reviewerId = _userManager.GetUserId(User);
        if (string.IsNullOrWhiteSpace(reviewerId))
        {
            return Challenge();
        }

        var item = await _db.AdminReviewItems.FirstOrDefaultAsync(a => a.Id == id, cancellationToken);
        if (item is null)
        {
            TempData["Error"] = "That review item no longer exists.";
        }
        else if (item.Status != ReviewStatus.Pending)
        {
            TempData["Info"] = "That item has already been reviewed.";
        }
        else if (string.Equals(decision, "approve", StringComparison.OrdinalIgnoreCase))
        {
            item.Status = ReviewStatus.Approved;
            item.ReviewedAtUtc = DateTime.UtcNow;
            item.ReviewedByStudentId = reviewerId;
            await _db.SaveChangesAsync(cancellationToken);
            TempData["Success"] = "Report approved and marked as actioned.";
        }
        else if (string.Equals(decision, "reject", StringComparison.OrdinalIgnoreCase))
        {
            item.Status = ReviewStatus.Rejected;
            item.ReviewedAtUtc = DateTime.UtcNow;
            item.ReviewedByStudentId = reviewerId;
            await _db.SaveChangesAsync(cancellationToken);
            TempData["Success"] = "Report rejected and closed.";
        }
        else
        {
            TempData["Error"] = "Unknown review decision.";
        }

        if (!string.IsNullOrWhiteSpace(returnUrl) && Url.IsLocalUrl(returnUrl))
        {
            return Redirect(returnUrl);
        }

        return RedirectToAction(nameof(Index));
    }

    private (string Label, bool Exists, string? Url) ResolveTarget(
        AdminReviewItem item,
        IReadOnlyDictionary<int, string> groupNames,
        IReadOnlyDictionary<string, string> studentNames,
        IReadOnlyDictionary<int, string> requestLabels)
    {
        switch (item.TargetType)
        {
            case ReviewTargetType.Group when int.TryParse(item.TargetId, out var groupId) && groupNames.TryGetValue(groupId, out var groupName):
                return ($"Group: {groupName}", true, Url.Action("Details", "Groups", new { id = groupId }));
            case ReviewTargetType.Student when studentNames.TryGetValue(item.TargetId, out var studentName):
                return ($"Student: {studentName}", true, Url.Action("Index", "Profile", new { id = item.TargetId }));
            case ReviewTargetType.ConnectionRequest when int.TryParse(item.TargetId, out var requestId) && requestLabels.TryGetValue(requestId, out var requestLabel):
                return ($"Connection: {requestLabel}", true, Url.Action("Index", "Connections"));
            default:
                return ($"Deleted or unavailable {UiConstants.ReviewTargetLabel(item.TargetType).ToLowerInvariant()}", false, null);
        }
    }

    private static string NormalizeFilter(string? status) => status?.Trim().ToLowerInvariant() switch
    {
        "approved" => "Approved",
        "rejected" => "Rejected",
        "all" => "All",
        _ => "Pending"
    };
}
