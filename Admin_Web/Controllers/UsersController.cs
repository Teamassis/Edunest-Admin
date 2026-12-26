using System.Security.Claims;
using EduNestAdmin.Models;
using EduNestAdmin.Services;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;

namespace EduNestAdmin.Controllers
{
    [Authorize(Roles = "admin,super_admin")]
    public class UsersController : Controller
    {
        private readonly FirebaseService _firebase;
        private readonly ReportFlaggingService _reportFlagging;
        private readonly AdminAuthService _adminAuth;

        public UsersController(
            FirebaseService firebase,
            ReportFlaggingService reportFlagging,
            AdminAuthService adminAuth)
        {
            _firebase = firebase;
            _reportFlagging = reportFlagging;
            _adminAuth = adminAuth;
        }

        [HttpGet]
        public async Task<IActionResult> Index(string? search = null, string? status = null, string? major = null)
        {
            var allUsers = await _firebase.GetUsers();

            ViewBag.Majors = allUsers
                .Select(u => u.Major)
                .Where(m => !string.IsNullOrWhiteSpace(m))
                .Distinct(StringComparer.OrdinalIgnoreCase)
                .OrderBy(m => m)
                .ToList();

            var filtered = allUsers.AsEnumerable();

            if (!string.IsNullOrWhiteSpace(search))
            {
                var q = search.Trim().ToLowerInvariant();
                filtered = filtered.Where(u =>
                    u.Name.ToLowerInvariant().Contains(q) ||
                    u.Email.ToLowerInvariant().Contains(q) ||
                    u.Major.ToLowerInvariant().Contains(q) ||
                    u.Uid.ToLowerInvariant().Contains(q));
            }

            if (!string.IsNullOrWhiteSpace(status))
            {
                filtered = filtered.Where(u =>
                    string.Equals(u.EffectiveStatus, status, StringComparison.OrdinalIgnoreCase));
            }

            if (!string.IsNullOrWhiteSpace(major))
            {
                filtered = filtered.Where(u =>
                    string.Equals(u.Major, major, StringComparison.OrdinalIgnoreCase));
            }

            ViewBag.Search = search ?? "";
            ViewBag.StatusFilter = status ?? "";
            ViewBag.MajorFilter = major ?? "";
            ViewBag.TotalUsers = allUsers.Count;
            ViewBag.ActiveCount = allUsers.Count(u => u.EffectiveStatus == "active");
            ViewBag.SuspendedCount = allUsers.Count(u => u.EffectiveStatus == "suspended");
            ViewBag.FlaggedCount = allUsers.Count(u => u.EffectiveStatus is "pending" or "warning" or "disabled");

            return View(filtered.ToList());
        }

        [HttpGet]
        public async Task<IActionResult> Details(string id)
        {
            if (string.IsNullOrWhiteSpace(id)) return NotFound();

            var user = await _firebase.GetUser(id);
            if (user == null) return NotFound();

            var postsSnap = await _firebase.Firestore.Collection("posts")
                .WhereEqualTo("userId", id)
                .GetSnapshotAsync();

            var reportsSnap = await _firebase.Firestore.Collection("reports")
                .WhereEqualTo("targetAuthorId", id)
                .GetSnapshotAsync();

            var ticketsSnap = await _firebase.Firestore.Collection("supportTickets")
                .WhereEqualTo("studentUid", id)
                .GetSnapshotAsync();

            var settings = await _firebase.GetPlatformSettingsAsync();

            var vm = new UserDetailViewModel
            {
                User = user,
                PostCount = postsSnap.Count,
                ReportCount = reportsSnap.Count,
                SupportTicketCount = ticketsSnap.Count,
                DefaultSuspensionReason = settings.DefaultSuspensionReason
            };

            return View(vm);
        }

        [HttpPost]
        [ValidateAntiForgeryToken]
        public async Task<IActionResult> Suspend(string uid, string? reason, DateTime? suspendedUntil, string? returnTo)
        {
            if (string.IsNullOrWhiteSpace(uid)) return NotFound();

            var user = await _firebase.GetUser(uid);
            if (user == null) return NotFound();

            await _firebase.SetUserSuspensionAsync(uid, true, reason, suspendedUntil);

            await _adminAuth.WriteAuditLogAsync(
                User.FindFirstValue(ClaimTypes.NameIdentifier) ?? "",
                User.FindFirstValue(ClaimTypes.Name) ?? "Admin",
                action: "STUDENT_SUSPENDED",
                targetType: "user",
                targetId: uid,
                targetLabel: $"{user.Name} ({user.Email})",
                details: $"Reason: {(string.IsNullOrWhiteSpace(reason) ? "Policy violation" : reason.Trim())}" +
                         (suspendedUntil.HasValue ? $" Until: {suspendedUntil:yyyy-MM-dd}" : " (indefinite)"));

            TempData["Success"] = $"Account for {user.Name} has been suspended.";
            return returnTo == "details" ? RedirectToAction(nameof(Details), new { id = uid }) : RedirectToAction(nameof(Index));
        }

        [HttpPost]
        [ValidateAntiForgeryToken]
        public async Task<IActionResult> Reactivate(string uid, string? returnTo)
        {
            if (string.IsNullOrWhiteSpace(uid)) return NotFound();

            var user = await _firebase.GetUser(uid);
            if (user == null) return NotFound();

            await _firebase.SetUserSuspensionAsync(uid, false);

            await _adminAuth.WriteAuditLogAsync(
                User.FindFirstValue(ClaimTypes.NameIdentifier) ?? "",
                User.FindFirstValue(ClaimTypes.Name) ?? "Admin",
                action: "STUDENT_REACTIVATED",
                targetType: "user",
                targetId: uid,
                targetLabel: $"{user.Name} ({user.Email})",
                details: "Suspension cleared and account status restored to active.");

            TempData["Success"] = $"Account for {user.Name} has been reactivated.";
            return returnTo == "details" ? RedirectToAction(nameof(Details), new { id = uid }) : RedirectToAction(nameof(Index));
        }

        [HttpPost]
        [ValidateAntiForgeryToken]
        public async Task<IActionResult> UpdateStatus(string uid, string status, string? returnTo)
        {
            var allowed = new[] { "active", "normal", "warning", "pending", "disabled" };
            if (string.IsNullOrWhiteSpace(uid) || !allowed.Contains((status ?? "").ToLowerInvariant()))
                return BadRequest();

            var user = await _firebase.GetUser(uid);
            if (user == null) return NotFound();

            await _reportFlagging.SetAccountStatusAsync(uid, status);

            await _adminAuth.WriteAuditLogAsync(
                User.FindFirstValue(ClaimTypes.NameIdentifier) ?? "",
                User.FindFirstValue(ClaimTypes.Name) ?? "Admin",
                action: "STUDENT_STATUS_CHANGED",
                targetType: "user",
                targetId: uid,
                targetLabel: $"{user.Name} ({user.Email})",
                details: $"Account status updated to '{status}'.");

            TempData["Success"] = $"Updated status for {user.Name} to {status}.";
            return returnTo == "details" ? RedirectToAction(nameof(Details), new { id = uid }) : RedirectToAction(nameof(Index));
        }

        [HttpPost]
        [ValidateAntiForgeryToken]
        public async Task<IActionResult> Delete(string uid)
        {
            if (string.IsNullOrWhiteSpace(uid)) return RedirectToAction(nameof(Index));

            var user = await _firebase.GetUser(uid);
            await _firebase.DeleteUser(uid);

            await _adminAuth.WriteAuditLogAsync(
                User.FindFirstValue(ClaimTypes.NameIdentifier) ?? "",
                User.FindFirstValue(ClaimTypes.Name) ?? "Admin",
                action: "STUDENT_DELETED",
                targetType: "user",
                targetId: uid,
                targetLabel: user != null ? $"{user.Name} ({user.Email})" : uid,
                details: "Deleted user profile document from Firestore users collection.");

            TempData["Success"] = "Student profile deleted from Firestore.";
            return RedirectToAction(nameof(Index));
        }
    }
}
