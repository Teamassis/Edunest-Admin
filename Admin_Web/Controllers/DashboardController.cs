using System.Security.Claims;
using EduNestAdmin.Models;
using EduNestAdmin.Services;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;

namespace EduNestAdmin.Controllers
{
    [Authorize(Roles = "admin,super_admin")]
    public class DashboardController : Controller
    {
        private readonly FirebaseService _firebase;
        private readonly AdminAuthService _adminAuth;

        public DashboardController(FirebaseService firebase, AdminAuthService adminAuth)
        {
            _firebase = firebase;
            _adminAuth = adminAuth;
        }

        [HttpGet]
        public async Task<IActionResult> Index()
        {
            var isSuperAdmin = User.IsInRole(AdminRoles.SuperAdmin);

            // Load real Firestore data in parallel where independent
            var usersTask = _firebase.GetUsers();
            var postsTask = _firebase.GetPostsAsync();
            var librariesTask = _firebase.GetLibraries();
            var reportsTask = _firebase.GetAllReportsAsync();
            var ticketsTask = _firebase.GetSupportTicketsAsync();
            var faqsTask = _firebase.GetFaqs();

            await Task.WhenAll(usersTask, postsTask, librariesTask, reportsTask, ticketsTask, faqsTask);

            var users = usersTask.Result;
            var posts = postsTask.Result;
            var libraries = librariesTask.Result;
            var reports = reportsTask.Result;
            var tickets = ticketsTask.Result;
            var faqs = faqsTask.Result;

            // Real department lesson counts
            var deptTasks = libraries.Select(async lib =>
            {
                var lessons = await _firebase.GetLessons(lib.Id);
                return new DepartmentActivityItem
                {
                    Id = lib.Id,
                    Name = string.IsNullOrWhiteSpace(lib.Category) ? "Untitled" : lib.Category,
                    Code = BuildCode(lib.Category),
                    DocumentCount = lessons.Count
                };
            });
            var departmentActivity = (await Task.WhenAll(deptTasks)).ToList();

            var maxDocs = Math.Max(1, departmentActivity.DefaultIfEmpty(new DepartmentActivityItem()).Max(d => d.DocumentCount));
            foreach (var item in departmentActivity)
            {
                item.ProgressPercent = item.DocumentCount > 0
                    ? (int)Math.Round(item.DocumentCount * 100.0 / maxDocs)
                    : 0;
            }

            // Real user growth trends (last 6 months based on createdAt timestamps)
            var userGrowth = new List<MonthlyUserData>();
            var usersWithDates = users.Where(u => u.CreatedAt.HasValue).ToList();
            if (usersWithDates.Count > 0)
            {
                var now = DateTime.UtcNow;
                for (int i = 5; i >= 0; i--)
                {
                    var monthStart = new DateTime(now.Year, now.Month, 1, 0, 0, 0, DateTimeKind.Utc).AddMonths(-i);
                    var monthEnd = monthStart.AddMonths(1);
                    var count = usersWithDates.Count(u =>
                    {
                        var dt = u.CreatedAt!.Value.ToUniversalTime();
                        return dt >= monthStart && dt < monthEnd;
                    });
                    userGrowth.Add(new MonthlyUserData
                    {
                        Month = monthStart.ToString("MMM"),
                        Count = count
                    });
                }
            }

            var userMap = users.ToDictionary(u => u.Uid, u => u);
            var recentReports = reports
                .Take(5)
                .Select(r =>
                {
                    userMap.TryGetValue(r.ReporterId ?? "", out var reporter);
                    return new ReportRowViewModel
                    {
                        Report = r,
                        ReporterName = reporter?.Name,
                        ReporterEmail = reporter?.Email
                    };
                })
                .ToList();

            var model = new DashboardViewModel
            {
                TotalUsers = users.Count,
                SuspendedUsers = users.Count(u => u.IsCurrentlySuspended),
                TotalPosts = posts.Count(p => !p.IsDeleted),
                TotalComments = posts.Sum(p => p.CommentsCount),
                TotalLibraryCategories = libraries.Count,
                TotalLibraryItems = departmentActivity.Sum(d => d.DocumentCount),
                TotalReports = reports.Count,
                PendingReports = reports.Count(r => r.Status == "pending" || r.Status == "reviewed"),
                OpenSupportTickets = tickets.Count(t => t.Status == "open" || t.Status == "in_progress"),
                TotalFaqs = faqs.Count,
                UserGrowth = userGrowth,
                DepartmentActivity = departmentActivity.OrderByDescending(d => d.DocumentCount).ToList(),
                RecentReports = recentReports,
                RecentTickets = tickets.Take(5).ToList(),
                IsSuperAdmin = isSuperAdmin,
                AdminName = User.FindFirstValue(ClaimTypes.Name) ?? "Admin",
                AdminEmail = User.FindFirstValue(ClaimTypes.Email) ?? "",
                AdminRole = User.FindFirstValue(ClaimTypes.Role) ?? AdminRoles.Admin
            };

            if (isSuperAdmin)
            {
                try
                {
                    var admins = await _adminAuth.GetAllAdminsAsync();
                    var logs = await _adminAuth.GetAuditLogsAsync(limit: 8);
                    model.TotalAdmins = admins.Count;
                    model.ActiveAdmins = admins.Count(a => a.Status == AdminStatuses.Active && !a.AuthDisabled);
                    model.SuperAdminCount = admins.Count(a => a.EffectiveRole == AdminRoles.SuperAdmin);
                    model.RecentAuditCount = logs.Count;
                    model.RecentActivity = logs;
                }
                catch
                {
                    // Non-fatal fallback
                }
            }

            return View(model);
        }

        private static string BuildCode(string? category)
        {
            if (string.IsNullOrWhiteSpace(category)) return "LIB";
            var words = category
                .Split(' ', StringSplitOptions.RemoveEmptyEntries)
                .Where(w => !w.Equals("Department", StringComparison.OrdinalIgnoreCase))
                .ToList();

            if (words.Count == 0)
                return category[..Math.Min(3, category.Length)].ToUpperInvariant();

            return string.Concat(words.Take(3).Select(w => w[0])).ToUpperInvariant();
        }
    }
}
