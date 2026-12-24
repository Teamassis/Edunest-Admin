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

        public DashboardController(
            FirebaseService firebase,
            SupportService support,
            ReportFlaggingService reportFlagging)
        {
            _firebase = firebase;
            _support = support;
            _reportFlagging = reportFlagging;
        }

        public async Task<IActionResult> Index()
        {
            // ១. ទិន្នន័យ Library Insights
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

            // ២. ទិន្នន័យ To-Do Usage & Compliance
            TodoViewModel todoData;
            try
            {
                todoData = await _firebase.GetTodoDashboardData();
            }
            catch
            {
                todoData = new TodoViewModel { TotalUsers = totalUsers };
            }

            // ៣. ទិន្នន័យ User Support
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

            // ៤. ទិន្នន័យ Reports & Moderation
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
                // រក្សាទុកតម្លៃដើម 0 ប្រសិនបើមិនទាន់មាន Collection reports
            }

            // ៥. ទិន្នន័យ Chat Management (Mon–Sun)
            var chatSeries = BuildFallbackChatSeries();
            var peakDay = chatSeries.OrderByDescending(d => d.TotalMsgs).FirstOrDefault();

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
                TodoUserRows = todoData.UserSummaries
                    .OrderByDescending(u => u.TotalTasks)
                    .Take(4)
                    .Select(u => new DashboardTodoUserRow
                    {
                        MaskedName = string.IsNullOrWhiteSpace(u.Name) ? MaskUid(u.Uid) : u.Name,
                        StreakDays = u.CurrentStreakDays,
                        RespectPercent = u.ScheduleAdherencePercent,
                        DoneCount = u.CompletedTasks
                    })
                    .ToList(),

                SupportTotalTickets = supportData.TotalTickets,
                SupportOpenTickets = supportData.OpenTickets + supportData.NewTickets + supportData.InProgressTickets,
                SupportResolvedTickets = supportData.ResolvedTickets,
                LatestSupportTicket = supportPreview,

                ChatActiveRooms = 4,
                ChatPrivateUsers = Math.Min(effectiveTotalUsers, 18),
                ChatPrivateMessages7d = chatSeries.Sum(x => x.PrivateMsgs),
                ChatGroupUsers = effectiveTotalUsers,
                ChatGroupMessages7d = chatSeries.Sum(x => x.GroupMsgs),
                ChatPeakDayLabel = peakDay?.DayShort ?? "Thu",
                ChatPeakDayMessages = peakDay?.TotalMsgs ?? 0,
                ChatWeeklySeries = chatSeries,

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

        private static List<ChatDayMetric> BuildFallbackChatSeries() => new()
        {
            new() { DayShort = "Mon", DayKhmer = "ច័ន្ទ", PrivateMsgs = 10, GroupMsgs = 5 },
            new() { DayShort = "Tue", DayKhmer = "អង្គារ", PrivateMsgs = 12, GroupMsgs = 6 },
            new() { DayShort = "Wed", DayKhmer = "ពុធ", PrivateMsgs = 19, GroupMsgs = 9 },
            new() { DayShort = "Thu", DayKhmer = "ព្រហស្បតិ៍", PrivateMsgs = 22, GroupMsgs = 12 },
            new() { DayShort = "Fri", DayKhmer = "សុក្រ", PrivateMsgs = 14, GroupMsgs = 5 },
            new() { DayShort = "Sat", DayKhmer = "សៅរ៍", PrivateMsgs = 7, GroupMsgs = 3 },
            new() { DayShort = "Sun", DayKhmer = "អាទិត្យ", PrivateMsgs = 5, GroupMsgs = 2 }
        };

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