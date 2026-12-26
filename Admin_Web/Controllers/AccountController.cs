using System.Security.Claims;
using EduNestAdmin.Models;
using EduNestAdmin.Services;
using Microsoft.AspNetCore.Authentication;
using Microsoft.AspNetCore.Authentication.Cookies;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;

namespace Admin_Web.Controllers
{
    public class AccountController : Controller
    {
        private readonly AdminAuthService _adminAuth;

        public AccountController(AdminAuthService adminAuth)
        {
            _adminAuth = adminAuth;
        }

        [AllowAnonymous]
        [HttpGet]
        public IActionResult Login(string? returnUrl = null)
        {
            if (User.Identity?.IsAuthenticated == true &&
                (User.IsInRole(AdminRoles.Admin) || User.IsInRole(AdminRoles.SuperAdmin)))
            {
                return RedirectToAction("Index", "Dashboard");
            }

            return View(new LoginViewModel { ReturnUrl = returnUrl });
        }

        [AllowAnonymous]
        [HttpPost]
        [ValidateAntiForgeryToken]
        public async Task<IActionResult> Login(LoginViewModel model)
        {
            if (!ModelState.IsValid)
            {
                return View(model);
            }

            var result = await _adminAuth.SignInWithEmailPasswordAsync(model.Email, model.Password);
            if (!result.IsValid)
            {
                // Never expose whether an email belongs to a Super Admin or Normal Admin.
                ViewBag.Error = result.ErrorMessage ?? "Invalid email or password.";
                model.Password = string.Empty;
                return View(model);
            }

            var claims = new List<Claim>
            {
                new(ClaimTypes.NameIdentifier, result.Uid),
                new(ClaimTypes.Email, result.Email),
                new(ClaimTypes.Name, result.Name),
                new(ClaimTypes.Role, result.Role)
            };

            var identity = new ClaimsIdentity(claims, CookieAuthenticationDefaults.AuthenticationScheme);
            var principal = new ClaimsPrincipal(identity);

            var authProperties = new AuthenticationProperties
            {
                IsPersistent = model.RememberMe,
                AllowRefresh = true,
                ExpiresUtc = model.RememberMe
                    ? DateTimeOffset.UtcNow.AddDays(7)
                    : DateTimeOffset.UtcNow.AddHours(8)
            };

            await HttpContext.SignInAsync(
                CookieAuthenticationDefaults.AuthenticationScheme,
                principal,
                authProperties);

            await _adminAuth.WriteAuditLogAsync(
                result.Uid, result.Name,
                action: "ADMIN_LOGIN",
                targetType: "session",
                targetId: result.Uid,
                targetLabel: result.Email,
                details: $"Signed in as {AdminRoles.DisplayName(result.Role)}.");

            if (!string.IsNullOrWhiteSpace(model.ReturnUrl) && Url.IsLocalUrl(model.ReturnUrl))
            {
                return LocalRedirect(model.ReturnUrl);
            }

            return RedirectToAction("Index", "Dashboard");
        }

        [Authorize(Roles = "admin,super_admin")]
        [HttpPost]
        [ValidateAntiForgeryToken]
        public async Task<IActionResult> Logout()
        {
            var uid = User.FindFirstValue(ClaimTypes.NameIdentifier);
            if (!string.IsNullOrWhiteSpace(uid))
            {
                _adminAuth.InvalidateAdminCache(uid);
            }

            await HttpContext.SignOutAsync(CookieAuthenticationDefaults.AuthenticationScheme);
            return RedirectToAction(nameof(Login));
        }

        [AllowAnonymous]
        [HttpGet]
        public IActionResult ForgotPassword()
        {
            return View(new ForgotPasswordViewModel());
        }

        [AllowAnonymous]
        [HttpPost]
        [ValidateAntiForgeryToken]
        public async Task<IActionResult> ForgotPassword(ForgotPasswordViewModel model)
        {
            if (!ModelState.IsValid)
            {
                return View(model);
            }

            // Fire Firebase PASSWORD_RESET flow; always return a non-enumerating response.
            await _adminAuth.SendPasswordResetEmailAsync(model.Email);
            ViewBag.Success = "If an authorized account matches that email, a Firebase password reset link has been sent.";
            return View(new ForgotPasswordViewModel());
        }

        [HttpGet]
        public IActionResult AccessDenied()
        {
            Response.StatusCode = StatusCodes.Status403Forbidden;
            return View();
        }
    }
}
