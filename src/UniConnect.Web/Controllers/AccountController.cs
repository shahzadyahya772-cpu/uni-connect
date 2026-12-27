using System.Text;
using System.Text.Encodings.Web;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Identity;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.WebUtilities;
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
    private readonly ILogger<AccountController> _logger;

    public AccountController(
        UserManager<Student> userManager,
        SignInManager<Student> signInManager,
        IEmailService emailService,
        ILogger<AccountController> logger)
    {
        _userManager = userManager;
        _signInManager = signInManager;
        _emailService = emailService;
        _logger = logger;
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
    public IActionResult ForgotPassword()
    {
        return View(new ForgotPasswordViewModel());
    }

    [HttpPost]
    public async Task<IActionResult> ForgotPassword(ForgotPasswordViewModel model)
    {
        if (!ModelState.IsValid)
        {
            return View(model);
        }

        const string safeMessage = "If an account exists for that email address, we've sent a password reset link. Please check your inbox and spam folder.";

        var email = model.Email.Trim();
        var student = await _userManager.FindByEmailAsync(email);
        if (student is null)
        {
            TempData["Success"] = safeMessage;
            return RedirectToAction(nameof(Login));
        }

        try
        {
            var rawToken = await _userManager.GeneratePasswordResetTokenAsync(student);
            var encodedToken = WebEncoders.Base64UrlEncode(Encoding.UTF8.GetBytes(rawToken));
            var resetLink = Url.Action(
                nameof(ResetPassword),
                "Account",
                new { email = student.Email, token = encodedToken },
                Request.Scheme);

            var safeLink = HtmlEncoder.Default.Encode(resetLink ?? string.Empty);
            var htmlMessage = $"""
                <h2>Reset your UniConnect password</h2>
                <p>Hi {HtmlEncoder.Default.Encode(student.FirstName)},</p>
                <p>We received a request to reset your password. Click the link below to choose a new password:</p>
                <p><a href="{safeLink}">Reset Password</a></p>
                <p>If you did not request this, you can safely ignore this email.</p>
                """;

            await _emailService.SendEmailAsync(
                student.Email!,
                "Reset your UniConnect password",
                htmlMessage);
        }
        catch (Exception ex)
        {
            _logger.LogError(ex, "Failed to send password reset email.");
            TempData["Error"] = "Could not send the reset email right now. Please make sure SMTP email settings are configured in user secrets or appsettings.";
            return View(model);
        }

        TempData["Success"] = safeMessage;
        return RedirectToAction(nameof(Login));
    }

    [HttpGet]
    public IActionResult ResetPassword(string? email, string? token)
    {
        if (string.IsNullOrWhiteSpace(email) || string.IsNullOrWhiteSpace(token))
        {
            TempData["Error"] = "The password reset link is invalid or incomplete. Please request a new one.";
            return RedirectToAction(nameof(ForgotPassword));
        }

        return View(new ResetPasswordViewModel
        {
            Email = email.Trim(),
            Token = token
        });
    }

    [HttpPost]
    public async Task<IActionResult> ResetPassword(ResetPasswordViewModel model)
    {
        if (!ModelState.IsValid)
        {
            return View(model);
        }

        var student = await _userManager.FindByEmailAsync(model.Email.Trim());
        if (student is null)
        {
            TempData["Success"] = "Your password has been reset. You can now sign in with your new password.";
            return RedirectToAction(nameof(Login));
        }

        string decodedToken;
        try
        {
            decodedToken = Encoding.UTF8.GetString(WebEncoders.Base64UrlDecode(model.Token));
        }
        catch (FormatException)
        {
            ModelState.AddModelError(string.Empty, "This password reset link is invalid or corrupted. Please request a new one.");
            return View(model);
        }

        var result = await _userManager.ResetPasswordAsync(student, decodedToken, model.Password);
        if (result.Succeeded)
        {
            TempData["Success"] = "Your password has been reset successfully. You can now sign in!";
            return RedirectToAction(nameof(Login));
        }

        foreach (var error in result.Errors)
        {
            ModelState.AddModelError(string.Empty, error.Description);
        }

        return View(model);
    }

    [HttpGet]
    public IActionResult AccessDenied()
    {
        return View();
    }
}
