using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading.Tasks;
using EduNestAdmin.Models;
using EduNestAdmin.Services;
using Microsoft.AspNetCore.Authorization;

namespace EduNestAdmin.Controllers{
using Google.Cloud.Firestore;
using Microsoft.AspNetCore.Mvc;
using Microsoft.Extensions.Logging;

namespace EduNestAdmin.Controllers
{
    public class CreateReportRequest
    {
        public string ReporterId { get; set; } = string.Empty;
        public string TargetId { get; set; } = string.Empty;
        public string TargetType { get; set; } = string.Empty; // "post", "comment", "account"
        public string? TargetAuthorId { get; set; }
        public string? ParentPostId { get; set; }
        public string Reason { get; set; } = string.Empty;
        public string Description { get; set; } = string.Empty;
    }
    public class ReportsController : Controller
    {
        private readonly ReportFlaggingService _reportFlaggingService;
        private readonly FirebaseService _firebaseService;
        private readonly ILogger<ReportsController> _logger;

        public ReportsController(
            ReportFlaggingService reportFlaggingService,
            FirebaseService firebaseService,
            ILogger<ReportsController> logger)
        {
            _reportFlaggingService = reportFlaggingService;
            _firebaseService = firebaseService;
            _logger = logger;
        }

        public async Task<IActionResult> Index(
            string tab = "reports",
            string status = "all",
            string reason = "all",
            string? caseKey = null)
        {
            string activeTab = string.Equals(tab, "history", StringComparison.OrdinalIgnoreCase)
                ? "history"
                : "reports";

            string statusFilter = ModerationConstants.Normalize(status);
            if (statusFilter != "all" && !ModerationConstants.AllowedReportStatuses.Contains(statusFilter))
            {
                statusFilter = "all";
            }

            string reasonFilter = string.IsNullOrWhiteSpace(reason) ? "all" : reason.Trim();

            // Wave 1: fetch threshold, reports, and reported_users summaries in parallel
            var thresholdTask = _reportFlaggingService.GetReportThresholdAsync();
            var reportsTask = _firebaseService.Firestore
                .Collection("reports")
                .OrderByDescending("createdAt")
                .GetSnapshotAsync();
            var reportedUsersTask = _firebaseService.Firestore
                .Collection("reported_users")
                .GetSnapshotAsync();

            await Task.WhenAll(thresholdTask, reportsTask, reportedUsersTask);

            int threshold = thresholdTask.Result;
            QuerySnapshot snapshot = reportsTask.Result;
            QuerySnapshot reportedUsersSnap = reportedUsersTask.Result;

            var reports = ExtractReports(snapshot);

            var userDocCache = new Dictionary<string, DocumentSnapshot>();

            // Wave 2: batch-sync any un-synced reports (no full CollectionGroup scan on normal load)
            bool syncedAny = reports.Any(r => r.SyncedToHistory != true);
            if (syncedAny)
            {
                await _reportFlaggingService.SyncReportsToHistoryAsync(reports, userDocCache, allowFullCommentScan: false);
                reportedUsersSnap = await _firebaseService.Firestore.Collection("reported_users").GetSnapshotAsync();
            }
            else
            {
                await _reportFlaggingService.BatchResolveMissingAuthorsAsync(reports, allowFullCommentScan: false);
            }

            // Group reports into cases by (TargetType, TargetId)
            var allCases = BuildCases(reports, threshold);

            // Wave 3: batch-fetch content previews (posts, comments, parent posts)
            await _reportFlaggingService.BatchPopulateContentPreviewsAsync(allCases, userDocCache);

            // Wave 4: batch-fetch all referenced users in a single RPC
            var allAuthorUids = allCases
                .Select(c => c.AccountUid)
                .Where(uid => !string.IsNullOrEmpty(uid))
                .Cast<string>();
            await _reportFlaggingService.BatchFetchUsersAsync(allAuthorUids, userDocCache);

            foreach (var c in allCases)
            {
                if (!string.IsNullOrEmpty(c.AccountUid) &&
                    userDocCache.TryGetValue(c.AccountUid, out DocumentSnapshot? userDoc))
                {
                    if (!userDoc.Exists)
                    {
                        c.AccountStatus = ModerationConstants.AccountDeleted;
                    }
                    else
                    {
                        c.AccountName = userDoc.TryGetValue("name", out string n) ? n : string.Empty;
                        c.AccountEmail = userDoc.TryGetValue("email", out string e) ? e : string.Empty;
                        c.AccountStatus = userDoc.TryGetValue("accountStatus", out string s) && !string.IsNullOrEmpty(s)
                            ? ModerationConstants.Normalize(s)
                            : ModerationConstants.AccountActive;
                    }
                }
            }

            // Collect available reasons (standard + any custom reason present in Firestore)
            var reasonSet = new HashSet<string>(ModerationConstants.StandardReportReasons, StringComparer.OrdinalIgnoreCase);
            foreach (var r in reports)
            {
                if (!string.IsNullOrWhiteSpace(r.Reason))
                    reasonSet.Add(r.Reason.Trim());
            }

            int activeReportsCount = reports.Count(r => ModerationConstants.ActiveReportStatuses.Contains(r.Status));

            IEnumerable<ReportCaseViewModel> filteredCasesQuery = allCases;
            if (statusFilter != "all")
            {
                filteredCasesQuery = filteredCasesQuery.Where(c => c.CaseStatus == statusFilter);
            }
            if (!string.Equals(reasonFilter, "all", StringComparison.OrdinalIgnoreCase))
            {
                filteredCasesQuery = filteredCasesQuery.Where(c =>
                    c.ReasonBreakdown.Any(rb => string.Equals(rb.Reason, reasonFilter, StringComparison.OrdinalIgnoreCase)));
            }

            var filteredCases = filteredCasesQuery.ToList();
            string? resolvedSelectedKey = !string.IsNullOrWhiteSpace(caseKey) &&
                                        filteredCases.Any(c => c.CaseKey == caseKey)
                ? caseKey
                : filteredCases.FirstOrDefault()?.CaseKey;

            // Wave 5: only fetch history subcollections when viewing the History tab
            var reportedAccounts = await _reportFlaggingService.GetReportedAccountsHistoryAsync(
                threshold,
                includeHistoryEntries: activeTab == "history",
                cachedUsers: userDocCache,
                prefetchedReportedUsersSnap: reportedUsersSnap);

            var viewModel = new ReportsPageViewModel
            {
                ReportThreshold = threshold,
                ActiveTab = activeTab,
                StatusFilter = statusFilter,
                ReasonFilter = reasonFilter,
                SelectedCaseKey = resolvedSelectedKey,
                ActiveReportsCount = activeReportsCount,
                FrequentAccountsCount = reportedAccounts.Count(a => a.IsFrequentlyReported),
                ReportedAccountsCount = reportedAccounts.Count,
                AvailableReasons = reasonSet.ToList(),
                Cases = filteredCases,
                ReportedAccounts = activeTab == "history" ? reportedAccounts : new List<ReportedAccountHistoryItem>()
            };

            return View(viewModel);
        }

        [HttpGet]
        public async Task<IActionResult> GetCommentPreview(string commentId, string? parentPostId = null)
        {
            if (string.IsNullOrWhiteSpace(commentId))
                return Json(new { found = false });

            object result = await _reportFlaggingService.ResolveSingleCommentPreviewAsync(commentId.Trim(), parentPostId?.Trim());
            return Json(result);
        }

        [HttpPost]
        public async Task<IActionResult> Create([FromBody] CreateReportRequest? req)
        {
            if (req == null)
                return BadRequest(new { success = false, message = "Request body is required." });

            var report = new ReportModel
            {
                ReporterId = req.ReporterId,
                TargetId = req.TargetId,
                TargetType = req.TargetType,
                TargetAuthorId = req.TargetAuthorId,
                ParentPostId = req.ParentPostId,
                Reason = req.Reason,
                Description = req.Description
            };

            try
            {
                bool created = await _reportFlaggingService.SubmitReportAsync(report);
                return Ok(new { success = true, duplicate = !created });
            }
            catch (ArgumentException ex)
            {
                return BadRequest(new { success = false, message = ex.Message });
            }
            catch (InvalidOperationException ex)
            {
                return BadRequest(new { success = false, message = ex.Message });
            }
        }

        [HttpPost]
        [ValidateAntiForgeryToken]
        public async Task<IActionResult> UpdateThreshold(int reportThreshold, string? returnTab = "reports")
        {
            if (reportThreshold < ModerationConstants.MinReportThreshold ||
                reportThreshold > ModerationConstants.MaxReportThreshold)
            {
                TempData["ErrorMessage"] =
                    $"ReportThreshold must be between {ModerationConstants.MinReportThreshold} and {ModerationConstants.MaxReportThreshold}.";
                return RedirectToAction(nameof(Index), new { tab = returnTab ?? "reports" });
            }

            await _reportFlaggingService.SetReportThresholdAsync(
                reportThreshold,
                User?.Identity?.Name ?? "Admin");

            TempData["SuccessMessage"] = $"Auto-flag ReportThreshold updated to {reportThreshold}.";
            return RedirectToAction(nameof(Index), new { tab = returnTab ?? "reports" });
        }

        [HttpPost]
        [ValidateAntiForgeryToken]
        public async Task<IActionResult> UpdateStatus(
            string reportId,
            string status,
            string? returnTab = "reports",
            string? statusFilter = "all",
            string? caseKey = null)
        {
            string normalizedStatus = ModerationConstants.Normalize(status);
            if (string.IsNullOrWhiteSpace(reportId) ||
                !ModerationConstants.AllowedReportStatuses.Contains(normalizedStatus))
            {
                TempData["ErrorMessage"] = "Invalid reportId or status.";
                return RedirectToAction(nameof(Index), new { tab = returnTab ?? "reports", status = statusFilter ?? "all", caseKey });
            }

            await _reportFlaggingService.UpdateReportStatusAsync(reportId, normalizedStatus);
            TempData["SuccessMessage"] = $"Report status updated to '{normalizedStatus}'.";
            return RedirectToAction(nameof(Index), new { tab = returnTab ?? "reports", status = statusFilter ?? "all", caseKey });
        }

        [HttpPost]
        [ValidateAntiForgeryToken]
        public async Task<IActionResult> DeleteReportedContent(
            string targetId,
            string targetType,
            string? parentPostId = null,
            string? authorUid = null,
            string? caseKey = null,
            string? statusFilter = "all")
        {
            if (string.IsNullOrWhiteSpace(targetId) || string.IsNullOrWhiteSpace(targetType))
            {
                TempData["ErrorMessage"] = "Invalid target for content removal.";
                return RedirectToAction(nameof(Index), new { tab = "reports", status = statusFilter ?? "all", caseKey });
            }

            bool deleted = await _reportFlaggingService.DeleteReportedContentAsync(targetId, targetType, parentPostId, authorUid);
            TempData["SuccessMessage"] = deleted
                ? $"Removed {targetType} '{targetId}' and resolved active reports."
                : $"Content '{targetId}' was already absent; active reports marked resolved.";

            return RedirectToAction(nameof(Index), new { tab = "reports", status = statusFilter ?? "all", caseKey });
        }

        // Admin កំណត់ Disable / Warning / Active
        [HttpPost]
        [ValidateAntiForgeryToken]
        public async Task<IActionResult> UpdateAccountStatus(
            string uid,
            string status,
            string? reportId = null,
            string? returnTab = "reports",
            string? caseKey = null)
        {
            string normalizedStatus = ModerationConstants.Normalize(status);
            if (string.IsNullOrWhiteSpace(uid) ||
                !ModerationConstants.AllowedAccountStatuses.Contains(normalizedStatus))
            {
                TempData["ErrorMessage"] = "Invalid account UID or status.";
                return RedirectToAction(nameof(Index), new { tab = returnTab ?? "reports", caseKey });
            }

            await _reportFlaggingService.SetAccountStatusAsync(
                uid,
                normalizedStatus,
                sendNotification: true,
                reportId: reportId,
                resolveRelatedReports: true);

            TempData["SuccessMessage"] = normalizedStatus == ModerationConstants.AccountWarning
                ? $"Warning notification sent to account {uid}."
                : $"Account {uid} status set to '{normalizedStatus}'.";
            return RedirectToAction(nameof(Index), new { tab = returnTab ?? "reports", caseKey });
        }

        // Admin សម្រេចចិត្ត Delete Account
        [HttpPost]
        [ValidateAntiForgeryToken]
        public async Task<IActionResult> DeleteAccount(
            string uid,
            string? reportId = null,
            string? returnTab = "reports",
            string? caseKey = null)
        {
            if (string.IsNullOrWhiteSpace(uid))
            {
                TempData["ErrorMessage"] = "Invalid account UID.";
                return RedirectToAction(nameof(Index), new { tab = returnTab ?? "reports", caseKey });
            }

            await _reportFlaggingService.DeleteAccountAsync(uid, reportId);
            TempData["SuccessMessage"] = $"Account {uid} has been permanently deleted.";
            return RedirectToAction(nameof(Index), new { tab = returnTab ?? "reports", caseKey });
        }

        [HttpPost]
        [ValidateAntiForgeryToken]
        public async Task<IActionResult> ClearAccountHistory(string uid)
        {
            if (string.IsNullOrWhiteSpace(uid))
            {
                TempData["ErrorMessage"] = "Invalid account UID.";
                return RedirectToAction(nameof(Index), new { tab = "history" });
            }

            await _reportFlaggingService.ClearAccountHistoryAsync(uid);
            TempData["SuccessMessage"] = $"Report history cleared for account {uid}.";
            return RedirectToAction(nameof(Index), new { tab = "history" });
        }

        [HttpPost]
        [ValidateAntiForgeryToken]
        public async Task<IActionResult> DeepSyncHistory()
        {
            QuerySnapshot snapshot = await _firebaseService.Firestore
                .Collection("reports")
                .GetSnapshotAsync();

            var reports = ExtractReports(snapshot);

            await _reportFlaggingService.SyncReportsToHistoryAsync(reports, allowFullCommentScan: true);
            TempData["SuccessMessage"] = "Synced existing reports into Reported Accounts History.";
            return RedirectToAction(nameof(Index), new { tab = "history" });
        }

        private List<ReportCaseViewModel> BuildCases(List<ReportModel> reports, int threshold)
        {
            var grouped = reports
                .GroupBy(r => (TargetType: ModerationConstants.Normalize(r.TargetType), r.TargetId));

            var result = new List<ReportCaseViewModel>();
            foreach (var g in grouped)
            {
                var ordered = g.OrderByDescending(r => r.CreatedAt.ToDateTime()).ToList();
                var latest = ordered.First();

                string caseStatus;
                if (ordered.Any(r => r.Status == ModerationConstants.StatusPending))
                    caseStatus = ModerationConstants.StatusPending;
                else if (ordered.Any(r => r.Status == ModerationConstants.StatusReviewed))
                    caseStatus = ModerationConstants.StatusReviewed;
                else if (ordered.Any(r => r.Status == ModerationConstants.StatusResolved))
                    caseStatus = ModerationConstants.StatusResolved;
                else
                    caseStatus = ModerationConstants.StatusDismissed;

                int activeDistinctCount = ordered
                    .Where(r => ModerationConstants.ActiveReportStatuses.Contains(r.Status) && !string.IsNullOrEmpty(r.ReporterId))
                    .Select(r => r.ReporterId)
                    .Distinct(StringComparer.Ordinal)
                    .Count();

                int totalReports = ordered.Count;
                var breakdown = ordered
                    .GroupBy(r => string.IsNullOrWhiteSpace(r.Reason) ? "Other" : r.Reason.Trim(), StringComparer.OrdinalIgnoreCase)
                    .Select(rg => new ReasonBreakdownItem
                    {
                        Reason = rg.First().Reason is { Length: > 0 } raw ? raw.Trim() : "Other",
                        Count = rg.Count(),
                        Percentage = totalReports > 0 ? (int)Math.Round(rg.Count() * 100.0 / totalReports) : 0
                    })
                    .OrderByDescending(b => b.Count)
                    .ToList();

                string primaryReason = breakdown.FirstOrDefault()?.Reason ?? "Other";
                string? accountUid = ordered.Select(r => r.TargetAuthorId).FirstOrDefault(u => !string.IsNullOrEmpty(u))
                    ?? (g.Key.TargetType == ModerationConstants.TargetAccount ? g.Key.TargetId : null);

                string? parentPostId = ordered.Select(r => r.ParentPostId).FirstOrDefault(p => !string.IsNullOrEmpty(p));
                string primaryReportId = ordered
                    .FirstOrDefault(r => ModerationConstants.ActiveReportStatuses.Contains(r.Status))?.Id
                    ?? latest.Id
                    ?? string.Empty;

                result.Add(new ReportCaseViewModel
                {
                    CaseKey = $"{g.Key.TargetType}:{g.Key.TargetId}",
                    TargetId = g.Key.TargetId,
                    TargetType = g.Key.TargetType,
                    ParentPostId = parentPostId,
                    PrimaryReportId = primaryReportId,
                    CaseStatus = caseStatus,
                    PrimaryReason = primaryReason,
                    TotalReportCount = totalReports,
                    ActiveReporterCount = activeDistinctCount,
                    ReachedThreshold = activeDistinctCount >= threshold,
                    LatestReportAt = latest.CreatedAt.ToDateTime(),
                    AccountUid = accountUid,
                    ReasonBreakdown = breakdown,
                    Reports = ordered.Select(r => new ReportSubmissionItem
                    {
                        Id = r.Id ?? string.Empty,
                        ReporterId = r.ReporterId,
                        Reason = string.IsNullOrWhiteSpace(r.Reason) ? "Other" : r.Reason.Trim(),
                        Description = r.Description,
                        Status = r.Status,
                        CreatedAt = r.CreatedAt.ToDateTime()
                    }).ToList()
                });
            }

            return result
                .OrderByDescending(c => ModerationConstants.ActiveReportStatuses.Contains(c.CaseStatus))
                .ThenByDescending(c => c.ReachedThreshold)
                .ThenByDescending(c => c.LatestReportAt)
                .ToList();
        }

        private List<ReportModel> ExtractReports(QuerySnapshot snapshot)
        {
            var reports = new List<ReportModel>();
            string[] authorAliases = { "reportedUserId", "reportedUid", "targetUid", "authorId", "userId" };

            foreach (DocumentSnapshot doc in snapshot.Documents)
            {
                try
                {
                    ReportModel model = doc.ConvertTo<ReportModel>();
                    model.TargetType = ModerationConstants.Normalize(model.TargetType);
                    model.Status = string.IsNullOrWhiteSpace(model.Status)
                        ? ModerationConstants.StatusPending
                        : ModerationConstants.Normalize(model.Status);

                    if (string.IsNullOrWhiteSpace(model.TargetAuthorId))
                    {
                        foreach (string alias in authorAliases)
                        {
                            if (doc.TryGetValue(alias, out string val) && !string.IsNullOrWhiteSpace(val))
                            {
                                model.TargetAuthorId = val.Trim();
                                break;
                            }
                        }
                    }

                    reports.Add(model);
                }
                catch (Exception ex)
                {
                    _logger.LogWarning(ex, "Skipping malformed report document {DocId}.", doc.Id);
                }
            }

            return reports;
        }
    }
}