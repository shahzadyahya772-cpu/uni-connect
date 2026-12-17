using Microsoft.AspNetCore.Identity;
using Microsoft.AspNetCore.Mvc;
using UniConnect.Core.Entities;
using UniConnect.Web.Services;

namespace UniConnect.Web.ViewComponents;

public class NotificationBellViewComponent : ViewComponent
{
    private readonly NotificationService _notificationService;
    private readonly UserManager<Student> _userManager;

    public NotificationBellViewComponent(NotificationService notificationService, UserManager<Student> userManager)
    {
        _notificationService = notificationService;
        _userManager = userManager;
    }

    public async Task<IViewComponentResult> InvokeAsync()
    {
        var studentId = _userManager.GetUserId(UserClaimsPrincipal);
        if (string.IsNullOrWhiteSpace(studentId))
        {
            return View(new NotificationSummary(0, 0));
        }

        var summary = await _notificationService.GetForStudentAsync(studentId);
        return View(summary);
    }
}
