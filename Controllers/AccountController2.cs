using System.Security.Claims;
using Microsoft.AspNetCore.Authentication;
using Microsoft.AspNetCore.Identity;
using Microsoft.AspNetCore.Mvc;
using Microsoft.Data.Sqlite;
using Microsoft.EntityFrameworkCore;
using myproject.Data;
using myproject.Models;
using Microsoft.AspNetCore.Authentication.Cookies;
using Microsoft.AspNetCore.Authentication.Google;
using Microsoft.AspNetCore.Authorization;

namespace myproject.Controllers;
/*
Google Login: Kept Google authentication, automatic account creation, profile creation, and external-cookie cleanup.



Claims: Removed duplicate claims declarations and corrected user versus account references.



Role-based authorization: Added the database role claim to both Google and regular login.



Regular Login: Removed the duplicated authentication code and retained password verification and password rehashing.



Registration: Removed duplicate _context.Logins.Add(user) and duplicate database saves.



Database errors: Retained SQLite unique-constraint handling.



Logout: Kept application-cookie sign-out.
*/
[NonController]
public class AccountControllerBackup : Controller
{
    private const string AuthenticationScheme =
    CookieAuthenticationDefaults.AuthenticationScheme;
    //private const string AuthenticationScheme = "ApplicationCookie";
    private readonly ApplicationDbContext _context;
    private readonly IPasswordHasher<LoginAccount> _passwordHasher;

    public AccountControllerBackup(
        ApplicationDbContext context,
        IPasswordHasher<LoginAccount> passwordHasher)
    {
        _context = context;
        _passwordHasher = passwordHasher;
    }

[HttpGet]
[AllowAnonymous]
public async Task<IActionResult> GoogleResponse(string? returnUrl = null)
{
    // Retrieve the temporary external authentication cookie.
    var result = await HttpContext.AuthenticateAsync("External");

    if (!result.Succeeded || result.Principal == null)
    {
        TempData["ErrorMessage"] = "Google authentication failed.";
        return RedirectToAction(nameof(Login));
    }

    var principal = result.Principal;

    string? googleSubject =
        principal.FindFirstValue(ClaimTypes.NameIdentifier);

    string? email =
        principal.FindFirstValue(ClaimTypes.Email);

    string? displayName =
        principal.FindFirstValue(ClaimTypes.Name);

    if (string.IsNullOrWhiteSpace(googleSubject) ||
        string.IsNullOrWhiteSpace(email))
    {
        await HttpContext.SignOutAsync("External");

        TempData["ErrorMessage"] =
            "Google did not provide the required account information.";

        return RedirectToAction(nameof(Login));
    }

    string normalizedEmail = email.Trim().ToUpperInvariant();

    // Find an existing Google account.
    var user = await _context.Logins
        .FirstOrDefaultAsync(u => u.GoogleSubject == googleSubject);

    if (user == null)
    {
        // Do not automatically link accounts based only on email.
        bool emailExists = await _context.Logins
            .AnyAsync(u => u.NormalizedEmail == normalizedEmail);

        if (emailExists)
        {
            await HttpContext.SignOutAsync("External");

            TempData["ErrorMessage"] =
                "An account with this email already exists. " +
                "Please sign in using your existing login method.";

            return RedirectToAction(nameof(Login));
        }

        string username = email.Split('@')[0];

        // Avoid username collisions.
        if (await _context.Logins.AnyAsync(
            u => u.NormalizedUsername == username.ToUpperInvariant()))
        {
            username += "_" + Guid.NewGuid().ToString("N")[..8];
        }

        user = new LoginAccount
        {
            Username = username,
            NormalizedUsername = username.ToUpperInvariant(),

            Email = email.Trim(),
            NormalizedEmail = normalizedEmail,

            PasswordHash = string.Empty,

            Role = "Student",

            GoogleSubject = googleSubject,
            AuthenticationProvider = "Google"
        };

        _context.Logins.Add(user);

        await _context.SaveChangesAsync();

        // Create the user's profile.
        var profile = new UserProfile
        {
            UserAccountId = user.Id,
            FirstName = displayName ?? username,
            LastName = string.Empty
        };

        _context.UserProfiles.Add(profile);

        await _context.SaveChangesAsync();
    }

    // Create application authentication claims using database information.
    var claims = new List<Claim>
    {
        new Claim(ClaimTypes.NameIdentifier, user.Id.ToString()),
        new Claim(ClaimTypes.Name, user.Username),
        new Claim(ClaimTypes.Email, user.Email),
        new Claim(ClaimTypes.Role, user.Role)
    };

    var identity = new ClaimsIdentity(
        claims,
        AuthenticationScheme);

    var appPrincipal = new ClaimsPrincipal(identity);

    // Issue the main application authentication cookie.
    await HttpContext.SignInAsync(
        AuthenticationScheme,
        appPrincipal);

    // Remove temporary external authentication cookie.
    await HttpContext.SignOutAsync("External");

    if (!string.IsNullOrEmpty(returnUrl) &&
        Url.IsLocalUrl(returnUrl))
    {
        return LocalRedirect(returnUrl);
    }

    return RedirectToAction("Index", "Home");
}
    //==========================================
    [HttpGet]
[AllowAnonymous]
public IActionResult GoogleLogin(string? returnUrl = null)
{
    var redirectUrl = Url.Action(
        nameof(GoogleResponse),
        "Account",
        new { returnUrl });

    var properties = new AuthenticationProperties
    {
        RedirectUri = redirectUrl
    };

    return Challenge(
        properties,
        GoogleDefaults.AuthenticationScheme);
}




    //==========================================

    // Displays the login form.
    [HttpGet]
    public IActionResult Login(string? returnUrl = null)
    {
        return View(new LoginViewModel { ReturnUrl = returnUrl });
    }

    // Processes the submitted login form.
    [HttpPost]
    [ValidateAntiForgeryToken]
    public async Task<IActionResult> Login(LoginViewModel model)
    {
        if (!ModelState.IsValid)
        {
            return View(model);
        }

        var normalizedUsername = model.Username.Trim().ToUpperInvariant();
        
        //sync   -one->two->three
        //async f1,f2, f3 ..sameitme f1 second , f2 logn, f3 first
        var account = await _context.Logins
            .SingleOrDefaultAsync(login => login.NormalizedUsername == normalizedUsername);

        //something ? do this : null or do something else
        var passwordVerification = account is null
            ? PasswordVerificationResult.Failed
            : _passwordHasher.VerifyHashedPassword(account, account.PasswordHash, model.Password);

        if (account is null || passwordVerification == PasswordVerificationResult.Failed)
        {
            ModelState.AddModelError(
                string.Empty,
                "Invalid username or password.");

            return View(model);
        }

        if (passwordVerification == PasswordVerificationResult.SuccessRehashNeeded)
        {
            account.PasswordHash = _passwordHasher.HashPassword(account, model.Password);
            await _context.SaveChangesAsync();
        }

        var claims = new List<Claim>
        {
            new Claim(ClaimTypes.NameIdentifier, account.Id.ToString()),
            new Claim(ClaimTypes.Name, account.Username),
            new Claim(ClaimTypes.Email, account.Email),
            new Claim(ClaimTypes.Role, account.Role)
        };

        var identity = new ClaimsIdentity(claims, AuthenticationScheme);

        await HttpContext.SignInAsync(
            AuthenticationScheme,
            new ClaimsPrincipal(identity),
            new AuthenticationProperties { IsPersistent = model.RememberMe });
        if (!string.IsNullOrWhiteSpace(model.ReturnUrl) && Url.IsLocalUrl(model.ReturnUrl))
        {
            return LocalRedirect(model.ReturnUrl);
        }

        return RedirectToAction("Index", "Home");
    }

    [HttpGet]
    public IActionResult Register()
    {
        return View();
    }

    [HttpPost]
    [ValidateAntiForgeryToken]
    public async Task<IActionResult> Register(RegisterViewModel model)
    {
        if (!ModelState.IsValid)
        {
            return View(model);
        }

        var normalizedUsername = model.Username.Trim().ToUpperInvariant();
        var normalizedEmail = model.Email.Trim().ToUpperInvariant();

        if (await _context.Logins.AnyAsync(account =>
                account.NormalizedUsername == normalizedUsername ||
                account.NormalizedEmail == normalizedEmail))
        {
            ModelState.AddModelError(string.Empty, "That username or email is already registered.");
            return View(model);
        }

        // var account = new LoginAccount
        // {
        //     Username = model.Username.Trim(),
        //     NormalizedUsername = normalizedUsername,
        //     Email = model.Email.Trim(),
        //     NormalizedEmail = normalizedEmail
        // };
        
        // account.PasswordHash = _passwordHasher.HashPassword(account, model.Password);
var user = new LoginAccount
{
    Username = model.Username.Trim(),

    Email = model.Email.Trim(),

    NormalizedUsername =
       model.Username.Trim().ToUpperInvariant(),

    NormalizedEmail =
        model.Email.Trim().ToUpperInvariant(),

    Role = "Student",

    AuthenticationProvider = "Local"
};

user.PasswordHash =
    _passwordHasher.HashPassword(
        user,
        model.Password);

_context.Logins.Add(user);

await _context.SaveChangesAsync();
        _context.Logins.Add(user);
        try
        {
            await _context.SaveChangesAsync();
        }
        catch (DbUpdateException exception) when (
            exception.InnerException is SqliteException { SqliteExtendedErrorCode: 2067 })
        {
            ModelState.AddModelError(string.Empty, "That username or email is already registered.");
            return View(model);
        }

        return RedirectToAction(nameof(Login));
    }

//============================================

//============================================
    [HttpPost]
    [ValidateAntiForgeryToken]
    public async Task<IActionResult> Logout()
    {
        await HttpContext.SignOutAsync(AuthenticationScheme);
        return RedirectToAction(nameof(Login));
    }

    
}