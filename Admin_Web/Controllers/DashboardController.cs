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

        public DashboardController(FirebaseService firebase)
        {
            _firebase = firebase;
        }

        public async Task<IActionResult> Index()
        {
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

            // Scale progress bars relative to the busiest department, matching the mock.
            var max = departmentActivity.Count == 0
                ? 1
                : Math.Max(1, departmentActivity.Max(d => d.DocumentCount));

            foreach (var item in departmentActivity)
            {
                item.ProgressPercent = (int)Math.Round(item.DocumentCount * 100.0 / max);
            }

            var totalUsers = await _firebase.GetUserCount();

            var model = new DashboardViewModel
            {
                TotalUsers = totalUsers,

                // TODO: replace with a real "currently active" query if you track sessions
                // (e.g. last-login timestamp within the last N minutes). For now this
                // just mirrors TotalUsers so the card renders sensibly.
                ActiveUsers = totalUsers,
                ActiveUsersGrowthPercent = 12,

                TotalPosts = await _firebase.GetPostCount(),
                TotalLibraryItems = totalLibraryItems,
                DepartmentsTracked = departmentActivity.Count,

                // TODO: wire these up to real collections once they exist ("reports", "comments").
                TotalReports = 2,
                TotalComments = 0,

                SystemUptimePercent = 99.9,

                DepartmentActivity = departmentActivity
                    .OrderByDescending(d => d.DocumentCount)
                    .ToList(),

                // TODO: replace with real Firebase Storage / Cloudinary usage numbers.
                StorageUsedGb = 14.2,
                StorageTotalGb = 100,

                AdminName = User?.Identity?.Name ?? "Admin",
                AdminEmail = User?.FindFirst(System.Security.Claims.ClaimTypes.Email)?.Value ?? ""
            };

            return View(model);
        }

        private static string BuildCode(string? category)
        {
            if (string.IsNullOrWhiteSpace(category))
            {
                return "";
            }

            var words = category
                .Split(' ', StringSplitOptions.RemoveEmptyEntries)
                .Where(w => !w.Equals("Department", StringComparison.OrdinalIgnoreCase))
                .ToList();

            if (words.Count == 0)
            {
                return category[..Math.Min(3, category.Length)].ToUpperInvariant();
            }

            var initials = string.Concat(words.Select(w => w[0]));
            return initials.ToUpperInvariant();
        }
    }
}