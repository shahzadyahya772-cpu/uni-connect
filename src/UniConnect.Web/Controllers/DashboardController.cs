using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Identity;
using Microsoft.AspNetCore.Mvc;
using UniConnect.Core.Entities;
using UniConnect.Web.Services;

namespace UniConnect.Web.Controllers;

[Authorize]
public class DashboardController : Controller
{
    private readonly DashboardService _dashboardService;
    private readonly UserManager<Student> _userManager;
    private readonly SignInManager<Student> _signInManager;

    public DashboardController(
        DashboardService dashboardService,
        UserManager<Student> userManager,
        SignInManager<Student> signInManager)
    {
        _dashboardService = dashboardService;
        _userManager = userManager;
        _signInManager = signInManager;
    }

    [HttpGet]
    public async Task<IActionResult> Index(CancellationToken cancellationToken)
    {
        var studentId = _userManager.GetUserId(User);
        if (string.IsNullOrWhiteSpace(studentId))
        {
            return Challenge();
        }

        var model = await _dashboardService.GetDashboardAsync(studentId, cancellationToken);
        if (model is null)
        {
            await _signInManager.SignOutAsync();
            return RedirectToAction("Login", "Account");
        }

        return View(model);
    }
}
