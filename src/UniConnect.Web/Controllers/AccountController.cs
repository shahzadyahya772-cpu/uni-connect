using System.Text;
using System.Text.Encodings.Web;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Identity;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.WebUtilities;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Options;
using UniConnect.Core.Entities;
using UniConnect.Infrastructure.Data;
using UniConnect.Infrastructure.Services;
using UniConnect.Web.Services;
using UniConnect.Web.ViewModels.Account;

namespace UniConnect.Web.Controllers;

[AllowAnonymous]
public class AccountController : Controller
{
    private readonly UserManager<Student> _userManager;
    private readonly SignInManager<Student> _signInManager;
    private readonly IEmailService _emailService;
    private readonly TimeSpan _resetLinkLifespan;
    private readonly ILogger<AccountController> _logger;

    public AccountController(
        UserManager<Student> userManager,
        SignInManager<Student> signInManager,
        IEmailService emailService,
        IOptions<PasswordResetTokenProviderOptions> resetLinkOptions,
        ILogger<AccountController> logger)
    {
        _userManager = userManager;
        _signInManager = signInManager;
        _emailService = emailService;
        _resetLinkLifespan = resetLinkOptions.Value.TokenLifespan;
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
            else if (result.IsNotAllowed && await IsCorrectPasswordAsync(student, model.Password))
            {
                ModelState.AddModelError(string.Empty, "Please confirm your email before signing in. Open the link we emailed you, or request a new one below.");
                ViewData["ShowResendConfirmation"] = true;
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

    /// <summary>
    /// Identity refuses an unconfirmed account before it looks at the password. The password
    /// is checked here so that only its owner is told to confirm the email, and wrong
    /// attempts still count towards the lockout.
    /// </summary>
    private async Task<bool> IsCorrectPasswordAsync(Student student, string password)
    {
        if (await _userManager.IsLockedOutAsync(student))
        {
            return false;
        }

        if (await _userManager.CheckPasswordAsync(student, password))
        {
            return true;
        }

        await _userManager.AccessFailedAsync(student);
        return false;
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

        if (!await TrySendConfirmationEmailAsync(student))
        {
            // The account is saved, so the student only needs a new link.
            TempData["Error"] = "Your account was created, but we could not send the confirmation email. Please request a new link in a few minutes.";
            TempData["ConfirmEmailAddress"] = student.Email;
            return RedirectToAction(nameof(ResendConfirmation));
        }

        TempData["Success"] = "Your account was created. Please open the link we emailed you to confirm it, then sign in.";
        return RedirectToAction(nameof(Login));
    }

    [HttpGet]
    public IActionResult ResendConfirmation()
    {
        return View(new ForgotPasswordViewModel { Email = TempData["ConfirmEmailAddress"] as string ?? string.Empty });
    }

    [HttpPost]
    public async Task<IActionResult> ResendConfirmation(ForgotPasswordViewModel model)
    {
        if (!ModelState.IsValid)
        {
            return View(model);
        }

        var student = await _userManager.FindByEmailAsync(model.Email.Trim());
        if (student is not null && !student.EmailConfirmed && !await TrySendConfirmationEmailAsync(student))
        {
            TempData["Error"] = "Could not send the confirmation email right now. Please try again in a few minutes.";
            return View(model);
        }

        // Same message whether or not the account exists.
        TempData["Success"] = "If this email belongs to an unconfirmed account, we've sent a new confirmation link. Please check your inbox and spam folder.";
        return RedirectToAction(nameof(Login));
    }

    private async Task<bool> TrySendConfirmationEmailAsync(Student student)
    {
        try
        {
            var token = await _userManager.GenerateEmailConfirmationTokenAsync(student);
            var confirmationLink = Url.Action(
                nameof(ConfirmEmail),
                "Account",
                new { userId = student.Id, token },
                Request.Scheme);

            var safeLink = HtmlEncoder.Default.Encode(confirmationLink ?? string.Empty);
            var htmlMessage = $"""
                <h2>Welcome to UniConnect!</h2>
                <p>Please confirm your email address by clicking the link below:</p>
                <p><a href="{safeLink}">Confirm Email</a></p>
                """;

            await _emailService.SendEmailAsync(
                student.Email!,
                "Confirm your UniConnect account",
                htmlMessage);
            return true;
        }
        catch (Exception ex)
        {
            _logger.LogError(ex, "Failed to send confirmation email.");
            return false;
        }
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
    public async Task<IActionResult> ConfirmEmail(string? userId, string? token)
    {
        if (string.IsNullOrWhiteSpace(userId) || string.IsNullOrWhiteSpace(token))
        {
            TempData["Error"] = "The confirmation link is incomplete. Please request a new one.";
            return RedirectToAction(nameof(ResendConfirmation));
        }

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

        TempData["Error"] = "This confirmation link has expired or is not valid. Please request a new one.";
        return RedirectToAction(nameof(ResendConfirmation));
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
                <p>This link works once and expires in {_resetLinkLifespan.TotalMinutes:0} minutes.</p>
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
    public async Task<IActionResult> ResetPassword(string? email, string? token)
    {
        if (string.IsNullOrWhiteSpace(email) || string.IsNullOrWhiteSpace(token))
        {
            TempData["Error"] = "The password reset link is invalid or incomplete. Please request a new one.";
            return RedirectToAction(nameof(ForgotPassword));
        }

        // Check the link before showing the form, so an old link never opens the password page.
        var student = await _userManager.FindByEmailAsync(email.Trim());
        var rawToken = DecodeResetToken(token);
        if (student is null || rawToken is null || !await _userManager.VerifyUserTokenAsync(
                student,
                _userManager.Options.Tokens.PasswordResetTokenProvider,
                UserManager<Student>.ResetPasswordTokenPurpose,
                rawToken))
        {
            return ResetLinkNoLongerValid();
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
        var rawToken = DecodeResetToken(model.Token);
        if (student is null || rawToken is null)
        {
            // Same answer for an unknown e-mail and a bad link, so accounts cannot be guessed.
            return ResetLinkNoLongerValid();
        }

        var result = await _userManager.ResetPasswordAsync(student, rawToken, model.Password);
        if (result.Succeeded)
        {
            TempData["Success"] = "Your password has been reset successfully. You can now sign in!";
            return RedirectToAction(nameof(Login));
        }

        // The link can also expire while the form is open.
        if (result.Errors.Any(e => e.Code == nameof(IdentityErrorDescriber.InvalidToken)))
        {
            return ResetLinkNoLongerValid();
        }

        foreach (var error in result.Errors)
        {
            ModelState.AddModelError(string.Empty, error.Description);
        }

        return View(model);
    }

    private IActionResult ResetLinkNoLongerValid()
    {
        TempData["Error"] = "This password reset link has expired or was already used. Please request a new one.";
        return RedirectToAction(nameof(ForgotPassword));
    }

    private static string? DecodeResetToken(string token)
    {
        try
        {
            return Encoding.UTF8.GetString(WebEncoders.Base64UrlDecode(token));
        }
        catch (FormatException)
        {
            return null;
        }
    }

    [HttpGet]
    public IActionResult AccessDenied()
    {
        return View();
    }
}
