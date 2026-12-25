using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Identity;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;
using UniConnect.Core.Entities;
using UniConnect.Infrastructure.Data;
using UniConnect.Infrastructure.Services;
using UniConnect.Web.ViewModels.Account;

namespace UniConnect.Web.Controllers;

[AllowAnonymous]
public class AccountController : Controller
{
    private readonly UserManager<Student> _userManager;
    private readonly SignInManager<Student> _signInManager;
    private readonly IEmailService _emailService;

    public AccountController(UserManager<Student> userManager, SignInManager<Student> signInManager, IEmailService emailService)
    {
        _userManager = userManager;
        _signInManager = signInManager;
        _emailService = emailService;
    }

    [HttpGet]
    public IActionResult Login(string? returnUrl = null)
    {
        if (User.Identity?.IsAuthenticated == true)
        {
            return RedirectToAction("Index", "Home");
        }

        ViewData["ReturnUrl"] = returnUrl;
        return View(new LoginViewModel());
    }

    [HttpPost]
    public async Task<IActionResult> Login(LoginViewModel model, string? returnUrl = null)
    {
        ViewData["ReturnUrl"] = returnUrl;

        if (!ModelState.IsValid)
        {
            return View(model);
        }

        var email = model.Email.Trim();
        var student = await _userManager.FindByEmailAsync(email);
        if (student is null)
        {
            ModelState.AddModelError(string.Empty, "Invalid email or password.");
            return View(model);
        }

        var result = await _signInManager.CheckPasswordSignInAsync(student, model.Password, lockoutOnFailure: true);
        if (!result.Succeeded)
        {
            if (result.IsLockedOut)
            {
                ModelState.AddModelError(string.Empty, "This account is temporarily locked after too many failed attempts. Please try again in a few minutes.");
            }
            else
            {
                ModelState.AddModelError(string.Empty, "Invalid email or password.");
            }

            return View(model);
        }

        await _signInManager.SignInAsync(student, model.RememberMe);
        TempData["Success"] = $"Welcome back, {student.FirstName}!";

        if (!string.IsNullOrWhiteSpace(returnUrl) && Url.IsLocalUrl(returnUrl))
        {
            return Redirect(returnUrl);
        }

        if (await _userManager.IsInRoleAsync(student, DbSeeder.AdminRole))
        {
            return RedirectToAction("Index", "Admin");
        }

        return RedirectToAction("Index", "Dashboard");
    }

    [HttpGet]
    public IActionResult Register()
    {
        if (User.Identity?.IsAuthenticated == true)
        {
            return RedirectToAction("Index", "Home");
        }

        return View(new RegisterViewModel());
    }

    [HttpPost]
    public async Task<IActionResult> Register(RegisterViewModel model)
    {
        if (!ModelState.IsValid)
        {
            return View(model);
        }

        var email = model.Email.Trim();
        var registrationNo = model.RegistrationNo.Trim().ToUpperInvariant();

        if (await _userManager.FindByEmailAsync(email) is not null)
        {
            ModelState.AddModelError(nameof(RegisterViewModel.Email), "An account with this email already exists. Try signing in instead.");
            return View(model);
        }

        if (await _userManager.Users.AnyAsync(s => s.RegistrationNo == registrationNo))
        {
            ModelState.AddModelError(nameof(RegisterViewModel.RegistrationNo), "This registration number is already linked to another account.");
            return View(model);
        }

        var student = new Student
        {
            UserName = email,
            Email = email,
            EmailConfirmed = false,
            FullName = model.FullName.Trim(),
            RegistrationNo = registrationNo,
            Semester = model.Semester
        };

        var createResult = await _userManager.CreateAsync(student, model.Password);
        if (!createResult.Succeeded)
        {
            foreach (var error in createResult.Errors)
            {
                var target = error.Code.Contains("Email", StringComparison.OrdinalIgnoreCase) ||
                             error.Code.Contains("UserName", StringComparison.OrdinalIgnoreCase)
                    ? nameof(RegisterViewModel.Email)
                    : string.Empty;
                ModelState.AddModelError(target, error.Description);
            }

            return View(model);
        }

        await _userManager.AddToRoleAsync(student, DbSeeder.StudentRole);
        // Generate email confirmation token
        var token = await _userManager.GenerateEmailConfirmationTokenAsync(student);
        // Generate confirmation link
        var confirmationLink = Url.Action(
            "ConfirmEmail",
            "Account",
            new { userId = student.Id, token = token },
            Request.Scheme);
        // Create email message
        var emailMessage = $"""
    <h2>Welcome to UniConnect!</h2>
    <p>Please confirm your email address by clicking the link below:</p>
    <a href="{confirmationLink}">Confirm Email</a>
    """;
        // Send email using Brevo
        await _emailService.SendEmailAsync(
            student.Email!,
            "Confirm your UniConnect account",
            emailMessage);

        TempData["Success"] = "Please check your email and click confirmation link to successfully register your account .";

        return RedirectToAction("Login");

    }

    [HttpPost]
    [Authorize]
    public async Task<IActionResult> Logout()
    {
        await _signInManager.SignOutAsync();
        TempData["Info"] = "You have been signed out safely.";
        return RedirectToAction("Index", "Home");
    }
    [HttpGet]
    public async Task<IActionResult> ConfirmEmail(string userId, string token)
    {
        var student = await _userManager.FindByIdAsync(userId);

        if (student == null)
        {
            return NotFound();
        }

        var result = await _userManager.ConfirmEmailAsync(student, token);

        if (result.Succeeded)
        {
            TempData["Success"] = "Your email has been confirmed successfully!";
            return RedirectToAction("Login");
        }

        TempData["Error"] = "Email confirmation failed.";
        return RedirectToAction("Login");
    }

    [HttpGet]
    public IActionResult AccessDenied()
    {
        return View();
    }
}
