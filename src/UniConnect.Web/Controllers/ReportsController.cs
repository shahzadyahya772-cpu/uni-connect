using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Identity;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;
using UniConnect.Core.Entities;
using UniConnect.Core.Enums;
using UniConnect.Infrastructure.Data;

namespace UniConnect.Web.Controllers;

[Authorize]
public class ReportsController : Controller
{
    private readonly ApplicationDbContext _db;
    private readonly UserManager<Student> _userManager;

    public ReportsController(ApplicationDbContext db, UserManager<Student> userManager)
    {
        _db = db;
        _userManager = userManager;
    }

    [HttpPost]
    public async Task<IActionResult> Submit(
        ReviewTargetType targetType,
        string targetId,
        string? reason,
        string? returnUrl,
        CancellationToken cancellationToken)
    {
        var currentId = _userManager.GetUserId(User);
        if (string.IsNullOrWhiteSpace(currentId))
        {
            return Challenge();
        }

        targetId = (targetId ?? string.Empty).Trim();
        reason = (reason ?? string.Empty).Trim();

        if (reason.Length < 5)
        {
            TempData["Error"] = "Please describe the problem in at least 5 characters.";
            return RedirectBack(returnUrl);
        }

        if (reason.Length > 500)
        {
            TempData["Error"] = "Report reason cannot exceed 500 characters.";
            return RedirectBack(returnUrl);
        }

        var targetExists = targetType switch
        {
            ReviewTargetType.Student => await _db.Users.AnyAsync(s => s.Id == targetId, cancellationToken),
            ReviewTargetType.Group => int.TryParse(targetId, out var groupId) && await _db.Groups.AnyAsync(g => g.Id == groupId, cancellationToken),
            ReviewTargetType.ConnectionRequest => int.TryParse(targetId, out var requestId) && await _db.ConnectionRequests.AnyAsync(c => c.Id == requestId, cancellationToken),
            _ => false
        };

        if (!targetExists)
        {
            TempData["Error"] = "The content you tried to report could not be found.";
            return RedirectBack(returnUrl);
        }

        if (targetType == ReviewTargetType.Student && string.Equals(targetId, currentId, StringComparison.Ordinal))
        {
            TempData["Error"] = "You cannot report your own profile.";
            return RedirectBack(returnUrl);
        }

        var duplicate = await _db.AdminReviewItems.AnyAsync(
            a => a.ReportedByStudentId == currentId &&
                 a.TargetType == targetType &&
                 a.TargetId == targetId &&
                 a.Status == ReviewStatus.Pending,
            cancellationToken);

        if (duplicate)
        {
            TempData["Info"] = "You already have a pending report for this content. An administrator will review it.";
            return RedirectBack(returnUrl);
        }

        _db.AdminReviewItems.Add(new AdminReviewItem
        {
            ReportedByStudentId = currentId,
            TargetType = targetType,
            TargetId = targetId,
            Reason = reason,
            Status = ReviewStatus.Pending,
            CreatedAtUtc = DateTime.UtcNow
        });
        await _db.SaveChangesAsync(cancellationToken);

        TempData["Success"] = "Thanks — your report was sent to the admin review queue.";
        return RedirectBack(returnUrl);
    }

    private IActionResult RedirectBack(string? returnUrl)
    {
        if (!string.IsNullOrWhiteSpace(returnUrl) && Url.IsLocalUrl(returnUrl))
        {
            return Redirect(returnUrl);
        }

        return RedirectToAction("Index", "Dashboard");
    }
}
