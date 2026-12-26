using System.Security.Claims;
using EduNestAdmin.Models;
using EduNestAdmin.Services;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;

namespace EduNestAdmin.Controllers
{
    [Authorize(Roles = "admin,super_admin")]
    public class ReportsController : Controller
    {
        private readonly ReportFlaggingService _reportFlaggingService;
        private readonly FirebaseService _firebaseService;
        private readonly AdminAuthService _adminAuth;

        public ReportsController(
            ReportFlaggingService reportFlaggingService,
            FirebaseService firebaseService,
            AdminAuthService adminAuth)
        {
            _reportFlaggingService = reportFlaggingService;
            _firebaseService = firebaseService;
            _adminAuth = adminAuth;
        }

        [HttpGet]
        public async Task<IActionResult> Index(string? status = null, string? targetType = null, string? search = null)
        {
            var reports = await _firebaseService.GetAllReportsAsync();
            var users = await _firebaseService.GetUsers();
            var userLookup = users.ToDictionary(u => u.Uid, u => u);
            var threshold = await _reportFlaggingService.GetReportThresholdAsync();

            var distinctCounts = reports
                .GroupBy(r => $"{r.TargetType}::{r.TargetId}")
                .ToDictionary(
                    g => g.Key,
                    g => g.Select(x => x.ReporterId).Where(id => !string.IsNullOrEmpty(id)).Distinct().Count());

            var rows = new List<ReportRowViewModel>();
            foreach (var report in reports)
            {
                var key = $"{report.TargetType}::{report.TargetId}";
                int reporterCount = distinctCounts.GetValueOrDefault(key, 0);

                string? accountUid = await _reportFlaggingService.ResolveAccountUidAsync(report);
                userLookup.TryGetValue(report.ReporterId ?? "", out var reporterUser);

                UserViewModel? targetUser = null;
                if (!string.IsNullOrEmpty(accountUid))
                {
                    userLookup.TryGetValue(accountUid, out targetUser);
                }

                rows.Add(new ReportRowViewModel
                {
                    Report = report,
                    ReporterCount = reporterCount,
                    ReporterName = reporterUser?.Name,
                    ReporterEmail = reporterUser?.Email,
                    AccountUid = accountUid,
                    AccountName = targetUser?.Name,
                    AccountEmail = targetUser?.Email,
                    AccountStatus = targetUser?.EffectiveStatus ?? "active"
                });
            }

            ViewBag.TotalReports = rows.Count;
            ViewBag.PendingCount = rows.Count(r => r.Report.Status == "pending");
            ViewBag.ReviewedCount = rows.Count(r => r.Report.Status == "reviewed");
            ViewBag.ResolvedCount = rows.Count(r => r.Report.Status is "resolved" or "dismissed");
            ViewBag.ReportThreshold = threshold;
            ViewBag.StatusFilter = status ?? "";
            ViewBag.TypeFilter = targetType ?? "";
            ViewBag.Search = search ?? "";

            var filtered = rows.AsEnumerable();
            if (!string.IsNullOrWhiteSpace(status))
                filtered = filtered.Where(r => string.Equals(r.Report.Status, status, StringComparison.OrdinalIgnoreCase));
            if (!string.IsNullOrWhiteSpace(targetType))
                filtered = filtered.Where(r => string.Equals(r.Report.TargetType, targetType, StringComparison.OrdinalIgnoreCase));
            if (!string.IsNullOrWhiteSpace(search))
            {
                var q = search.Trim().ToLowerInvariant();
                filtered = filtered.Where(r =>
                    (r.Report.Reason ?? "").ToLowerInvariant().Contains(q) ||
                    (r.Report.Description ?? "").ToLowerInvariant().Contains(q) ||
                    (r.ReporterName ?? "").ToLowerInvariant().Contains(q) ||
                    (r.AccountName ?? "").ToLowerInvariant().Contains(q) ||
                    (r.Report.TargetId ?? "").ToLowerInvariant().Contains(q));
            }

            return View(filtered.ToList());
        }

        // Secured API endpoint for Flutter clients submitting reports with a valid Firebase ID token.
        [AllowAnonymous]
        [HttpPost]
        public async Task<IActionResult> Create([FromBody] ReportModel report)
        {
            var authHeader = Request.Headers.Authorization.ToString();
            if (string.IsNullOrWhiteSpace(authHeader) || !authHeader.StartsWith("Bearer ", StringComparison.OrdinalIgnoreCase))
            {
                return Unauthorized(new { error = "Missing Firebase ID token." });
            }

            var idToken = authHeader["Bearer ".Length..].Trim();
            try
            {
                var decoded = await _firebaseService.Auth.VerifyIdTokenAsync(idToken, checkRevoked: true);
                report.ReporterId = decoded.Uid;
            }
            catch
            {
                return Unauthorized(new { error = "Invalid or expired Firebase ID token." });
            }

            if (report == null || string.IsNullOrWhiteSpace(report.TargetId) || string.IsNullOrWhiteSpace(report.TargetType))
            {
                return BadRequest(new { error = "TargetId and TargetType are required." });
            }

            await _reportFlaggingService.SubmitReportAsync(report);
            return Ok(new { ok = true });
        }

        [HttpPost]
        [ValidateAntiForgeryToken]
        public async Task<IActionResult> UpdateStatus(string reportId, string status)
        {
            var allowed = new[] { "pending", "reviewed", "resolved", "dismissed" };
            if (string.IsNullOrWhiteSpace(reportId) || !allowed.Contains((status ?? "").ToLowerInvariant()))
                return BadRequest();

            await _firebaseService.Firestore.Collection("reports").Document(reportId)
                .UpdateAsync("status", status.ToLowerInvariant());

            await _adminAuth.WriteAuditLogAsync(
                User.FindFirstValue(ClaimTypes.NameIdentifier) ?? "",
                User.FindFirstValue(ClaimTypes.Name) ?? "Admin",
                action: "REPORT_STATUS_CHANGED",
                targetType: "report",
                targetId: reportId,
                targetLabel: $"Report {reportId}",
                details: $"Status updated to '{status}'.");

            TempData["Success"] = $"Report marked as {status}.";
            return RedirectToAction(nameof(Index));
        }

        [HttpPost]
        [ValidateAntiForgeryToken]
        public async Task<IActionResult> UpdateAccountStatus(string uid, string status)
        {
            var allowed = new[] { "normal", "active", "warning", "pending", "suspended", "disabled" };
            if (string.IsNullOrWhiteSpace(uid) || !allowed.Contains((status ?? "").ToLowerInvariant()))
                return BadRequest();

            await _reportFlaggingService.SetAccountStatusAsync(uid, status);

            await _adminAuth.WriteAuditLogAsync(
                User.FindFirstValue(ClaimTypes.NameIdentifier) ?? "",
                User.FindFirstValue(ClaimTypes.Name) ?? "Admin",
                action: "MODERATION_ACCOUNT_ACTION",
                targetType: "user",
                targetId: uid,
                targetLabel: uid,
                details: $"Account status changed to '{status}' from Reports queue.");

            TempData["Success"] = $"Account status set to {status}.";
            return RedirectToAction(nameof(Index));
        }
    }
}
