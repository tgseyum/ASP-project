
using System.Security.Claims;
using Microsoft.AspNetCore.Authentication;
using Microsoft.AspNetCore.Authentication.Cookies;
using Microsoft.AspNetCore.Authentication.Google;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Identity;
using Microsoft.AspNetCore.Mvc;
using Microsoft.Data.Sqlite;
using Microsoft.EntityFrameworkCore;
using myproject.Data;
using myproject.Models;

//namespace myproject.Controllers;

public class AccountController : Controller
{
    //========== 1. AUTHENTICATION CONFIGURATION AND DEPENDENCIES ==========
    // Defines the authentication cookie scheme and injects the database
    // context and password hasher required by this controller.

    private const string AuthenticationScheme =
        CookieAuthenticationDefaults.AuthenticationScheme;

    private readonly ApplicationDbContext _context;
    private readonly IPasswordHasher<LoginAccount> _passwordHasher;

    public AccountController(
        ApplicationDbContext context,
        IPasswordHasher<LoginAccount> passwordHasher)
    {
        _context = context;
        _passwordHasher = passwordHasher;
    }


    //========== 2. GOOGLE LOGIN ==========
    // Starts Google authentication and redirects the user to Google's
    // sign-in page. Google returns the user to GoogleResponse.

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


    //========== 3. GOOGLE AUTHENTICATION RESPONSE ==========
    // Processes the information returned by Google, finds or creates
    // a local account, creates application claims, and signs in the user.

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

        // Extract Google account information from the external claims.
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

        // Find an existing Google account using Google's unique subject ID.
        var user = await _context.Logins
            .FirstOrDefaultAsync(u => u.GoogleSubject == googleSubject);

        //========== 3.1 CREATE NEW GOOGLE ACCOUNT ==========
        // If the Google account does not exist, create a local database account.

        if (user == null)
        {
            // Do not automatically link an existing local account using email alone.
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

            //========== 3.2 CREATE USER PROFILE ==========
            // Create the profile and connect it to the newly created account.

            var profile = new UserProfile
            {
                UserAccountId = user.Id,
                FirstName = displayName ?? username,
                LastName = string.Empty
            };

            _context.UserProfiles.Add(profile);
            await _context.SaveChangesAsync();
        }

        //========== 3.3 CREATE APPLICATION CLAIMS ==========
        // Claims identify the authenticated user inside the application.
        // NameIdentifier = database user ID.
        // Name = username.
        // Email = email address.
        // Role = authorization role.

        var claims = new List<Claim>
        {
            new Claim(ClaimTypes.NameIdentifier, user.Id.ToString()),
            new Claim(ClaimTypes.Name, user.Username),
            new Claim(ClaimTypes.Email, user.Email),
            new Claim(ClaimTypes.Role, user.Role)
        };

        var googleIdentity  = new ClaimsIdentity(
            claims,
            AuthenticationScheme);

        var appPrincipal = new ClaimsPrincipal(googleIdentity );

        // Issue the main application authentication cookie.
        await HttpContext.SignInAsync(
            AuthenticationScheme,
            appPrincipal);

        // Remove the temporary external authentication cookie.
        await HttpContext.SignOutAsync("External");

        // Redirect to the requested local page or the Home page.
        if (!string.IsNullOrEmpty(returnUrl) &&
            Url.IsLocalUrl(returnUrl))
        {
            return LocalRedirect(returnUrl);
        }

        return RedirectToAction("Index", "Home");
    }


    //========== 4. DISPLAY LOGIN PAGE ==========
    // Displays the login form and preserves the return URL.

    [HttpGet]
    public IActionResult Login(string? returnUrl = null)
    {
        return View(new LoginViewModel { ReturnUrl = returnUrl });
    }


    //========== 5. PROCESS REGULAR LOGIN ==========
    // Finds the account, verifies the password, creates claims,
    // and issues the application authentication cookie.

    [HttpPost]
    [ValidateAntiForgeryToken]
    public async Task<IActionResult> Login(LoginViewModel model)
    {
        if (!ModelState.IsValid)
        {
            return View(model);
        }

        // Normalize username for case-insensitive database lookup.
        var normalizedUsername = model.Username.Trim().ToUpperInvariant();

        var account = await _context.Logins
            .SingleOrDefaultAsync(
                login => login.NormalizedUsername == normalizedUsername);

        // Verify the submitted password against the stored password hash.
        // If the account does not exist, authentication automatically fails.

        var passwordVerification = account is null
            ? PasswordVerificationResult.Failed
            : _passwordHasher.VerifyHashedPassword(
                account,
                account.PasswordHash,
                model.Password);

        if (account is null ||
            passwordVerification == PasswordVerificationResult.Failed)
        {
            ModelState.AddModelError(
                string.Empty,
                "Invalid username or password.");

            return View(model);
        }

        // Update the password hash if a newer hashing format is required.
        if (passwordVerification == PasswordVerificationResult.SuccessRehashNeeded)
        {
            account.PasswordHash =
                _passwordHasher.HashPassword(account, model.Password);

            await _context.SaveChangesAsync();
        }

        //========== 5.1 CREATE AUTHENTICATION CLAIMS ==========
        // Claims identify the logged-in database account.
        // The Role claim supports role-based authorization.

        var claims = new List<Claim>
        {
            new Claim(ClaimTypes.NameIdentifier, account.Id.ToString()),
            new Claim(ClaimTypes.Name, account.Username),
            new Claim(ClaimTypes.Email, account.Email),
            new Claim(ClaimTypes.Role, account.Role)
        };

     var localIdentity = new ClaimsIdentity(
    claims,
    AuthenticationScheme);

var principal = new ClaimsPrincipal(localIdentity);
        //========== 5.2 SIGN IN USER ==========
        // Creates the application authentication cookie.
        // RememberMe determines whether the cookie persists.

        await HttpContext.SignInAsync(
            AuthenticationScheme,
            principal,
            new AuthenticationProperties
            {
                IsPersistent = model.RememberMe
            });

        // Redirect to the requested local page or the Home page.
        if (!string.IsNullOrWhiteSpace(model.ReturnUrl) &&
            Url.IsLocalUrl(model.ReturnUrl))
        {
            return LocalRedirect(model.ReturnUrl);
        }

        return RedirectToAction("Index", "Home");
    }


    //========== 6. DISPLAY REGISTRATION PAGE ==========
    // Displays the registration form for new local accounts.

    [HttpGet]
    public IActionResult Register()
    {
        return View();
    }


    //========== 7. PROCESS USER REGISTRATION ==========
    // Validates registration details, checks duplicate accounts,
    // hashes the password, and saves the new account.

    [HttpPost]
    [ValidateAntiForgeryToken]
    public async Task<IActionResult> Register(RegisterViewModel model)
    {
        if (!ModelState.IsValid)
        {
            return View(model);
        }

        // Normalize username and email for consistent duplicate checking.
        var normalizedUsername = model.Username.Trim().ToUpperInvariant();
        var normalizedEmail = model.Email.Trim().ToUpperInvariant();

        // Check whether the username or email already exists.
        if (await _context.Logins.AnyAsync(account =>
                account.NormalizedUsername == normalizedUsername ||
                account.NormalizedEmail == normalizedEmail))
        {
            ModelState.AddModelError(
                string.Empty,
                "That username or email is already registered.");

            return View(model);
        }

        //========== 7.1 CREATE LOCAL ACCOUNT ==========
        // New local registrations receive the default Student role.

        var user = new LoginAccount
        {
            Username = model.Username.Trim(),
            Email = model.Email.Trim(),
            NormalizedUsername = normalizedUsername,
            NormalizedEmail = normalizedEmail,
            Role = "Student",
            AuthenticationProvider = "Local"
        };

        //========== 7.2 HASH PASSWORD ==========
        // Store the password hash instead of the original password.

        user.PasswordHash =
            _passwordHasher.HashPassword(user, model.Password);

        //========== 7.3 SAVE ACCOUNT ==========
        // Add the account once and save it once.
        // The database unique indexes also protect against duplicate requests.

        _context.Logins.Add(user);

        try
        {
            await _context.SaveChangesAsync();
        }
        catch (DbUpdateException exception) when (
            exception.InnerException is SqliteException
            {
                SqliteExtendedErrorCode: 2067
            })
        {
            ModelState.AddModelError(
                string.Empty,
                "That username or email is already registered.");

            return View(model);
        }

        return RedirectToAction(nameof(Login));
    }


    //========== 8. USER LOGOUT ==========
    // Removes the application authentication cookie and signs out the user.

    [HttpPost]
    [ValidateAntiForgeryToken]
    public async Task<IActionResult> Logout()
    {
        await HttpContext.SignOutAsync(AuthenticationScheme);
        return RedirectToAction(nameof(Login));
    }
}
