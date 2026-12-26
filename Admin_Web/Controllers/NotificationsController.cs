using System.Security.Claims;
using EduNestAdmin.Models;
using EduNestAdmin.Services;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;

namespace EduNestAdmin.Controllers
{
    [Authorize(Roles = "admin,super_admin")]
    public class NotificationsController : Controller
    {
        private readonly FirebaseService _firebase;
        private readonly AdminAuthService _adminAuth;

        public NotificationsController(FirebaseService firebase, AdminAuthService adminAuth)
        {
            _firebase = firebase;
            _adminAuth = adminAuth;
        }

        [HttpGet]
        public async Task<IActionResult> Index()
        {
            var students = await _firebase.GetUsers();
            var (history, totalSent) = await _firebase.GetAnnouncementHistoryAsync();
            var settings = await _firebase.GetPlatformSettingsAsync();

            var vm = new NotificationsPageViewModel
            {
                Students = students,
                History = history,
                TotalSentCount = totalSent,
                SenderLabel = settings.AnnouncementSenderLabel
            };

            return View(vm);
        }

        [HttpPost]
        [ValidateAntiForgeryToken]
        public async Task<IActionResult> Send(NotificationComposeViewModel compose)
        {
            var allowedTypes = new[] { "announcement", "reminder", "info", "warning" };
            if (!allowedTypes.Contains(compose.NotificationType))
            {
                compose.NotificationType = "announcement";
            }

            var students = await _firebase.GetUsers();
            var settings = await _firebase.GetPlatformSettingsAsync();

            List<string> targetIds = compose.RecipientMode == "selected"
                ? (compose.SelectedUserIds ?? new List<string>()).Where(id => students.Any(s => s.Uid == id)).Distinct().ToList()
                : students.Select(s => s.Uid).ToList();

            if (!ModelState.IsValid || targetIds.Count == 0)
            {
                if (targetIds.Count == 0)
                    ModelState.AddModelError(string.Empty, "Please select at least one recipient.");

                var (history, totalSent) = await _firebase.GetAnnouncementHistoryAsync();
                return View("Index", new NotificationsPageViewModel
                {
                    Compose = compose,
                    Students = students,
                    History = history,
                    TotalSentCount = totalSent,
                    SenderLabel = settings.AnnouncementSenderLabel
                });
            }

            var senderLabel = string.IsNullOrWhiteSpace(settings.AnnouncementSenderLabel)
                ? "EduNest Admin"
                : settings.AnnouncementSenderLabel;

            var sentCount = await _firebase.SendBulkNotificationsAsync(
                targetIds,
                senderId: senderLabel,
                type: compose.NotificationType,
                title: compose.Title,
                message: compose.Message);

            await _adminAuth.WriteAuditLogAsync(
                User.FindFirstValue(ClaimTypes.NameIdentifier) ?? "",
                User.FindFirstValue(ClaimTypes.Name) ?? "Admin",
                action: "NOTIFICATION_SENT",
                targetType: "notification",
                targetId: compose.RecipientMode,
                targetLabel: compose.Title.Trim(),
                details: $"Sent '{compose.NotificationType}' notification to {sentCount} student(s).");

            TempData["Success"] = $"Notification delivered to {sentCount} student account(s) in Firestore.";
            return RedirectToAction(nameof(Index));
        }
    }
}
