using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Identity;
using Microsoft.AspNetCore.Mvc;
using UniConnect.Core.Entities;
using UniConnect.Web.Services;
using UniConnect.Web.ViewModels.Profile;

namespace UniConnect.Web.Controllers;

[Authorize]
public class ProfileController : Controller
{
    private readonly ProfileService _profileService;
    private readonly UserManager<Student> _userManager;

    public ProfileController(ProfileService profileService, UserManager<Student> userManager)
    {
        _profileService = profileService;
        _userManager = userManager;
    }

    [HttpGet]
    public async Task<IActionResult> Index(string? id, CancellationToken cancellationToken)
    {
        var currentId = _userManager.GetUserId(User);
        if (string.IsNullOrWhiteSpace(currentId))
        {
            return Challenge();
        }

        var targetId = string.IsNullOrWhiteSpace(id) ? currentId : id;
        var model = await _profileService.GetProfileAsync(targetId, currentId, cancellationToken);
        if (model is null)
        {
            return NotFound();
        }

        return View(model);
    }

    /// <summary>Only ever edits the signed-in student (the id comes from claims, never the URL).</summary>
    [HttpGet]
    public async Task<IActionResult> Edit(CancellationToken cancellationToken)
    {
        var currentId = _userManager.GetUserId(User);
        if (string.IsNullOrWhiteSpace(currentId))
        {
            return Challenge();
        }

        var model = await _profileService.GetEditModelAsync(currentId, cancellationToken);
        if (model is null)
        {
            return NotFound();
        }

        return View(model);
    }

    [HttpPost]
    public async Task<IActionResult> Edit(ProfileEditViewModel model, CancellationToken cancellationToken)
    {
        var currentId = _userManager.GetUserId(User);
        if (string.IsNullOrWhiteSpace(currentId))
        {
            return Challenge();
        }

        if (!ModelState.IsValid)
        {
            await _profileService.PrepareForRedisplayAsync(currentId, model, cancellationToken);
            return View(model);
        }

        var result = await _profileService.UpdateProfileAsync(currentId, model, cancellationToken);
        if (!result.Succeeded)
        {
            ModelState.AddModelError(string.Empty, result.Message);
            await _profileService.PrepareForRedisplayAsync(currentId, model, cancellationToken);
            return View(model);
        }

        TempData["Success"] = result.Message;
        return RedirectToAction(nameof(Index));
    }
}
