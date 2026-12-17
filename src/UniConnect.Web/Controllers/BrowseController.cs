using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Identity;
using Microsoft.AspNetCore.Mvc;
using UniConnect.Core.Entities;
using UniConnect.Web.Services;
using UniConnect.Web.ViewModels.Browse;

namespace UniConnect.Web.Controllers;

[Authorize]
public class BrowseController : Controller
{
    private readonly BrowseService _browseService;
    private readonly UserManager<Student> _userManager;

    public BrowseController(BrowseService browseService, UserManager<Student> userManager)
    {
        _browseService = browseService;
        _userManager = userManager;
    }

    [HttpGet]
    public async Task<IActionResult> Index([FromQuery] BrowseQuery query, CancellationToken cancellationToken)
    {
        var studentId = _userManager.GetUserId(User);
        if (string.IsNullOrWhiteSpace(studentId))
        {
            return Challenge();
        }

        var model = await _browseService.GetBrowseAsync(query, studentId, cancellationToken);
        return View(model);
    }

    /// <summary>Partial endpoint used by the vanilla-JS dynamic search/filter on Browse.</summary>
    [HttpGet]
    public async Task<IActionResult> Results([FromQuery] BrowseQuery query, CancellationToken cancellationToken)
    {
        var studentId = _userManager.GetUserId(User);
        if (string.IsNullOrWhiteSpace(studentId))
        {
            return Challenge();
        }

        var results = await _browseService.GetResultsAsync(query, studentId, cancellationToken);
        return PartialView("_BrowseResults", results);
    }
}
