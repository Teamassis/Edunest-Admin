using System.Security.Claims;
using EduNestAdmin.Models;
using EduNestAdmin.Services;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;

namespace EduNestAdmin.Controllers
{
    [Authorize(Roles = "admin,super_admin")]
    public class ProfileController : Controller
    {
        private readonly AdminAuthService _adminAuth;

        public ProfileController(AdminAuthService adminAuth)
        {
            _adminAuth = adminAuth;
        }

        [HttpGet]
        public async Task<IActionResult> Index()
        {
            var uid = User.FindFirstValue(ClaimTypes.NameIdentifier) ?? "";
            var admin = await _adminAuth.GetAdminAsync(uid);
            if (admin == null) return RedirectToAction("Login", "Account");

            var vm = new ProfileViewModel
            {
                Uid = admin.Uid,
                Email = admin.Email,
                Name = admin.Name,
                Role = admin.EffectiveRole,
                Status = admin.Status,
                CreatedAt = admin.CreatedAt,
                UpdatedAt = admin.UpdatedAt,
                LastLoginAt = admin.LastLoginAt
            };

            return View(vm);
        }

        [HttpPost]
        [ValidateAntiForgeryToken]
        public async Task<IActionResult> UpdateName(string name)
        {
            var uid = User.FindFirstValue(ClaimTypes.NameIdentifier) ?? "";
            var result = await _adminAuth.UpdateOwnProfileAsync(uid, name);
            if (result.Success)
                TempData["Success"] = result.Message;
            else
                TempData["Error"] = result.Message;

            return RedirectToAction(nameof(Index));
        }

        [HttpPost]
        [ValidateAntiForgeryToken]
        public async Task<IActionResult> SendPasswordReset()
        {
            var email = User.FindFirstValue(ClaimTypes.Email) ?? "";
            if (string.IsNullOrWhiteSpace(email))
            {
                TempData["Error"] = "No email address found for your account.";
                return RedirectToAction(nameof(Index));
            }

            var sent = await _adminAuth.SendPasswordResetEmailAsync(email);
            if (sent)
            {
                TempData["Success"] = $"A Firebase password reset link has been sent to {email}.";
            }
            else
            {
                TempData["Error"] = "Could not send password reset email right now. Please try again later.";
            }

            return RedirectToAction(nameof(Index));
        }
    }
}
