using EduNestAdmin.Models;
using EduNestAdmin.Services;
using Google.Cloud.Firestore;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using System.Security.Claims;

namespace EduNestAdmin.Controllers
{
    [Authorize(Roles = "admin,super_admin")]
    public class DashboardController : Controller
    {
        private readonly FirebaseService _firebase;
        private readonly SupportService _support;
        private readonly ReportFlaggingService _reportFlagging;
        private readonly ChatService _chat;

        public DashboardController(
            FirebaseService firebase,
            SupportService support,
            ReportFlaggingService reportFlagging,
            ChatService chat)
        {
            _firebase = firebase;
            _support = support;
            _reportFlagging = reportFlagging;
            _chat = chat;
        }

        public async Task<IActionResult> Index()
        {
            // 1. Library Insights
            var libraries = await _firebase.GetLibraries();
            var departmentActivity = new List<DepartmentActivityItem>();
            var totalLibraryItems = 0;

            foreach (var library in libraries)
            {
                var lessons = await _firebase.GetLessons(library.Id);
                var count = lessons.Count;
                totalLibraryItems += count;

                departmentActivity.Add(new DepartmentActivityItem
                {
                    Name = library.Category ?? "Untitled",
                    Code = BuildCode(library.Category),
                    DocumentCount = count
                });
            }

            var maxDocs = departmentActivity.Count == 0
                ? 1
                : Math.Max(1, departmentActivity.Max(d => d.DocumentCount));

            foreach (var item in departmentActivity)
            {
                item.ProgressPercent = (int)Math.Round(item.DocumentCount * 100.0 / maxDocs);
                item.SharePercent = totalLibraryItems == 0
                    ? 0
                    : (int)Math.Round(item.DocumentCount * 100.0 / totalLibraryItems);
            }

            var totalUsers = await _firebase.GetUserCount();

            // 2. To-Do Usage & Compliance
            TodoViewModel todoData;
            try
            {
                todoData = await _firebase.GetTodoDashboardData();
            }
            catch
            {
                todoData = new TodoViewModel { TotalUsers = totalUsers };
            }

            // 3. User Support Snapshot
            SupportDashboardViewModel supportData;
            try
            {
                supportData = await _support.GetDashboardAsync(null, null, null, null);
            }
            catch
            {
                supportData = new SupportDashboardViewModel();
            }

            var latestTicket = supportData.Tickets
                .OrderByDescending(t => t.UpdatedAt ?? t.CreatedAt ?? DateTime.MinValue)
                .FirstOrDefault();

            DashboardSupportPreview? supportPreview = latestTicket == null
                ? null
                : new DashboardSupportPreview
                {
                    TicketId = latestTicket.Id,
                    Subject = string.IsNullOrWhiteSpace(latestTicket.Subject) ? "Support Ticket" : latestTicket.Subject,
                    Status = FormatTicketStatus(latestTicket.Status),
                    UserName = string.IsNullOrWhiteSpace(latestTicket.UserName) ? "User" : latestTicket.UserName,
                    Category = string.IsNullOrWhiteSpace(latestTicket.Category) ? "general" : latestTicket.Category,
                    SummaryNote = string.IsNullOrWhiteSpace(latestTicket.LastMessage)
                        ? "Ticket inquiry"
                        : Truncate(latestTicket.LastMessage, 48)
                };

            // 4. Reports & Moderation
            int threshold = ModerationConstants.DefaultReportThreshold;
            int activeReportsCount = 0;
            int openCasesCount = 0;
            int totalCasesCount = 0;
            int frequentAccountsCount = 0;
            DashboardReportPreview? latestReportPreview = null;

            try
            {
                threshold = await _reportFlagging.GetReportThresholdAsync();
                var reportSnap = await _firebase.Firestore
                    .Collection("reports")
                    .OrderByDescending("createdAt")
                    .GetSnapshotAsync();

                var reports = new List<ReportModel>();
                foreach (var doc in reportSnap.Documents)
                {
                    var r = _reportFlagging.ExtractReportFromSnapshot(doc);
                    if (r != null) reports.Add(r);
                }

                activeReportsCount = reports.Count(r => ModerationConstants.ActiveReportStatuses.Contains(r.Status));

                var groupedCases = reports
                    .GroupBy(r => (TargetType: ModerationConstants.Normalize(r.TargetType), r.TargetId))
                    .ToList();

                totalCasesCount = groupedCases.Count;
                openCasesCount = groupedCases.Count(g =>
                    g.Any(r => ModerationConstants.ActiveReportStatuses.Contains(r.Status)));

                var reportedAccounts = await _reportFlagging.GetReportedAccountsHistoryAsync(
                    threshold,
                    includeHistoryEntries: false);
                frequentAccountsCount = reportedAccounts.Count(a => a.IsFrequentlyReported);

                var topCase = groupedCases
                    .OrderByDescending(g => g.Any(r => ModerationConstants.ActiveReportStatuses.Contains(r.Status)))
                    .ThenByDescending(g => g.Max(r => r.CreatedAt.ToDateTime()))
                    .FirstOrDefault();

                if (topCase != null)
                {
                    var ordered = topCase.OrderByDescending(r => r.CreatedAt.ToDateTime()).ToList();
                    var first = ordered.First();
                    var activeInCase = ordered.Count(r => ModerationConstants.ActiveReportStatuses.Contains(r.Status));
                    var targetUid = ordered.Select(r => r.TargetAuthorId).FirstOrDefault(x => !string.IsNullOrEmpty(x))
                        ?? (topCase.Key.TargetType == ModerationConstants.TargetAccount ? topCase.Key.TargetId : "");

                    var matchedAcc = reportedAccounts.FirstOrDefault(a => a.Uid == targetUid);

                    latestReportPreview = new DashboardReportPreview
                    {
                        Status = activeInCase > 0 ? "Open" : "Resolved",
                        TargetType = string.IsNullOrWhiteSpace(topCase.Key.TargetType)
                            ? "POST"
                            : topCase.Key.TargetType.ToUpperInvariant(),
                        TargetId = topCase.Key.TargetId,
                        PrimaryReason = string.IsNullOrWhiteSpace(first.Reason) ? "Other" : first.Reason,
                        TotalReportsForTarget = ordered.Count,
                        ActiveReportsForTarget = activeInCase,
                        MaskedUid = MaskUid(targetUid),
                        AccountStatus = matchedAcc?.AccountStatus ?? "active"
                    };
                }
            }
            catch
            {
                // Keep 0 defaults
            }

            // 5. Real Chat Management Data from ChatService (Last 30 Days)
            ChatViewModel chatStats;
            try
            {
                chatStats = await _chat.GetStatsAsync("30d", null, null, null, null, 1, false);
            }
            catch
            {
                chatStats = new ChatViewModel();
            }

            // Find the peak day from real MessagesDay series
            string peakDayLabel = "—";
            int peakDayMsgs = 0;
            var daySeries = chatStats.Charts?.MessagesDay;
            if (daySeries != null && daySeries.Values.Count > 0)
            {
                int maxIdx = 0;
                for (int i = 1; i < daySeries.Values.Count; i++)
                {
                    if (daySeries.Values[i] > daySeries.Values[maxIdx])
                        maxIdx = i;
                }
                peakDayMsgs = daySeries.Values[maxIdx];
                if (maxIdx < daySeries.Labels.Count)
                    peakDayLabel = daySeries.Labels[maxIdx];
            }

            var effectiveTotalUsers = Math.Max(totalUsers, todoData.TotalUsers);

            var model = new DashboardViewModel
            {
                TotalUsers = effectiveTotalUsers,
                ActiveUsers = effectiveTotalUsers,
                ActiveUsersGrowthPercent = 12,

                TotalPosts = await _firebase.GetPostCount(),
                TotalLibraryItems = totalLibraryItems,
                DepartmentsTracked = departmentActivity.Count,
                ActiveDepartmentsCount = departmentActivity.Count(d => d.DocumentCount > 0),

                TotalReports = openCasesCount > 0 ? openCasesCount : activeReportsCount,
                ActiveReportsInQueue = activeReportsCount,
                ReportCasesCount = totalCasesCount,
                FrequentAccountsCount = frequentAccountsCount,
                ReportThreshold = threshold,
                LatestReportCase = latestReportPreview,

                TodoAdoptionPercent = todoData.AdoptionPercent,
                TodoActiveUsers = todoData.ActiveTodoUsers,
                ScheduleRespectRatePercent = todoData.OverallScheduleAdherencePercent,
                ScheduleCompliantUsersCount = todoData.ScheduleCompliantUsersCount,
                AtRiskUsersCount = todoData.AtRiskUsersCount,
                RegularUsersCount = todoData.RegularUsersCount,
                OccasionalUsersCount = todoData.OccasionalUsersCount,
                TotalTodoTasksCount = todoData.TotalTasksCount,
                CompletedTodoTasksCount = todoData.CompletedTasksCount,

                SupportTotalTickets = supportData.TotalTickets,
                SupportOpenTickets = supportData.OpenTickets + supportData.NewTickets + supportData.InProgressTickets,
                SupportResolvedTickets = supportData.ResolvedTickets,
                LatestSupportTicket = supportPreview,

                // Real Chat Stats
                ChatTotalRooms = chatStats.TotalRooms,
                ChatPrivateRooms = chatStats.PrivateRooms,
                ChatGroupRooms = chatStats.GroupRooms,
                ChatActiveRooms = chatStats.ActiveRooms,
                ChatTotalMessages = chatStats.TotalMessages,
                ChatTotalUsers = chatStats.TotalUsers,
                ChatPeakDayLabel = peakDayLabel,
                ChatPeakDayMessages = peakDayMsgs,
                ChatCharts = chatStats.Charts ?? new ChatCharts(),

                SystemUptimePercent = 99.9,
                LastSyncUtc = DateTime.UtcNow,

                DepartmentActivity = departmentActivity
                    .OrderByDescending(d => d.DocumentCount)
                    .ToList(),

                StorageUsedGb = 14.2,
                StorageTotalGb = 100,

                AdminName = User?.Identity?.Name ?? "Admin",
                AdminEmail = User?.FindFirst(ClaimTypes.Email)?.Value ?? ""
            };

            return View(model);
        }

        private static string BuildCode(string? category)
        {
            if (string.IsNullOrWhiteSpace(category)) return "";

            var words = category
                .Split(' ', StringSplitOptions.RemoveEmptyEntries)
                .Where(w => !w.Equals("Department", StringComparison.OrdinalIgnoreCase))
                .ToList();

            if (words.Count == 0)
                return category[..Math.Min(3, category.Length)].ToUpperInvariant();

            return string.Concat(words.Select(w => w[0])).ToUpperInvariant();
        }

        private static string MaskUid(string? uid)
        {
            if (string.IsNullOrWhiteSpace(uid)) return "unknown";
            var clean = uid.Trim();
            if (clean.Length <= 8) return clean;
            return $"{clean[..4]}••{clean[^5..]}";
        }

        private static string FormatTicketStatus(string? status)
        {
            if (string.IsNullOrWhiteSpace(status)) return "Open";
            return char.ToUpper(status[0]) + status[1..].ToLowerInvariant();
        }

        private static string Truncate(string text, int max) =>
            text.Length <= max ? text : text[..max] + "...";
    }
}