using System.Security.Claims;
using EduNestAdmin.Models;
using EduNestAdmin.Services;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.Extensions.Caching.Memory;

namespace EduNestAdmin.Controllers
{
    [Authorize(Roles = "super_admin")]
    public class SettingsController : Controller
    {
        private readonly FirebaseService _firebase;
        private readonly AdminAuthService _adminAuth;
        private readonly IMemoryCache _cache;

        public SettingsController(FirebaseService firebase, AdminAuthService adminAuth, IMemoryCache cache)
        {
            _firebase = firebase;
            _adminAuth = adminAuth;
            _cache = cache;
        }

        [HttpGet]
        public async Task<IActionResult> Index()
        {
            var model = await _firebase.GetPlatformSettingsAsync();
            return View(model);
        }

        [HttpPost]
        [ValidateAntiForgeryToken]
        public async Task<IActionResult> Save(PlatformSettingsViewModel model)
        {
            var actorUid = User.FindFirstValue(ClaimTypes.NameIdentifier) ?? "";
            var actorName = User.FindFirstValue(ClaimTypes.Name) ?? "Super Admin";

            await _adminAuth.EnsureActiveAdminAsync(actorUid, requireSuperAdmin: true);

            if (!ModelState.IsValid)
            {
                var current = await _firebase.GetPlatformSettingsAsync();
                model.FirebaseProjectId = current.FirebaseProjectId;
                model.FirestoreConnected = current.FirestoreConnected;
                model.FirebaseAuthInitialized = current.FirebaseAuthInitialized;
                model.FirebaseWebApiConfigured = current.FirebaseWebApiConfigured;
                model.CloudinaryConfigured = current.CloudinaryConfigured;
                return View("Index", model);
            }

            await _firebase.SavePlatformSettingsAsync(model, actorUid, actorName);
            _cache.Remove("edunest_admin_shell_badges");

            await _adminAuth.WriteAuditLogAsync(
                actorUid, actorName,
                action: "SETTINGS_UPDATED",
                targetType: "systemSettings",
                targetId: "platform",
                targetLabel: "Platform Settings",
                details: $"Updated threshold={model.ReportAutoFlagThreshold}, supportEmail={model.SupportContactEmail}, bannerEnabled={model.MaintenanceBannerEnabled}.");

            TempData["Success"] = "Platform settings saved to Cloud Firestore.";
            return RedirectToAction(nameof(Index));
        }
    }
}
