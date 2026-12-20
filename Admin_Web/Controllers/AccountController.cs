using System.Security.Claims;
using EduNestAdmin.Services;
using Microsoft.AspNetCore.Authentication;
using Microsoft.AspNetCore.Authentication.Cookies;
using Microsoft.AspNetCore.Mvc;

namespace Admin_Web.Controllers
{
    public class AccountController : Controller
    {
        private readonly AdminAuthService _auth;

        public AccountController(AdminAuthService auth)
        {
            _auth = auth;
        }

        public IActionResult Login()
        {
            if (User.Identity?.IsAuthenticated == true)
            {
                return RedirectToAction("Index", "Dashboard");
            }

            return View();
        }

        [HttpPost]
        [ValidateAntiForgeryToken]
        public async Task<IActionResult> Login(string email, string password)
        {
            if (string.IsNullOrWhiteSpace(email) || string.IsNullOrWhiteSpace(password))
            {
                ViewBag.Error = "Email and password are required.";
                return View();
            }

            try
            {
                var administrator = await _auth.AuthenticateAsync(
                    email.Trim(),
                    password);

                var claims = new[]
                {
                    new Claim(ClaimTypes.NameIdentifier, administrator.Uid),
                    new Claim(ClaimTypes.Name, administrator.Name),
                    new Claim(ClaimTypes.Email, administrator.Email),
                    new Claim(ClaimTypes.Role, administrator.Role)
                };

                var identity = new ClaimsIdentity(
                    claims,
                    CookieAuthenticationDefaults.AuthenticationScheme);

                await HttpContext.SignInAsync(
                    CookieAuthenticationDefaults.AuthenticationScheme,
                    new ClaimsPrincipal(identity),
                    new AuthenticationProperties
                    {
                        IsPersistent = true,
                        AllowRefresh = true,
                        ExpiresUtc = DateTimeOffset.UtcNow.AddHours(8)
                    });

                return RedirectToAction("Index", "Dashboard");
            }
            catch (UnauthorizedAccessException ex)
            {
                ViewBag.Error = ex.Message;
            }
            catch (InvalidOperationException ex)
            {
                ViewBag.Error = ex.Message;
            }

            return View();
        }

        [Microsoft.AspNetCore.Authorization.Authorize]
        public async Task<IActionResult> Logout()
        {
            await HttpContext.SignOutAsync(CookieAuthenticationDefaults.AuthenticationScheme);
            return RedirectToAction("Login", "Account");
        }

        [HttpGet]
        public IActionResult AccessDenied()
        {
            Response.StatusCode = StatusCodes.Status403Forbidden;
            return View();
        }
    }
}
