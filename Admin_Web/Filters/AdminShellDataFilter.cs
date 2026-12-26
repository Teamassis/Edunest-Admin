using EduNestAdmin.Models;
using EduNestAdmin.Services;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.Filters;
using Microsoft.Extensions.Caching.Memory;

namespace EduNestAdmin.Filters
{
    public class AdminShellDataFilter : IAsyncActionFilter
    {
        private readonly FirebaseService _firebase;
        private readonly IMemoryCache _cache;
        private const string CacheKey = "edunest_admin_shell_badges";

        public AdminShellDataFilter(FirebaseService firebase, IMemoryCache cache)
        {
            _firebase = firebase;
            _cache = cache;
        }

        public async Task OnActionExecutionAsync(ActionExecutingContext context, ActionExecutionDelegate next)
        {
            if (context.Controller is Controller controller &&
                context.HttpContext.User?.Identity?.IsAuthenticated == true)
            {
                if (!_cache.TryGetValue(CacheKey, out ShellBadgeCache? badges) || badges == null)
                {
                    badges = new ShellBadgeCache();
                    try
                    {
                        var reportsSnap = await _firebase.Firestore
                            .Collection("reports")
                            .WhereEqualTo("status", "pending")
                            .GetSnapshotAsync();
                        badges.PendingReports = reportsSnap.Count;
                    }
                    catch { /* non-fatal */ }

                    try
                    {
                        var ticketsSnap = await _firebase.Firestore
                            .Collection("supportTickets")
                            .WhereEqualTo("status", "open")
                            .GetSnapshotAsync();
                        badges.OpenSupportTickets = ticketsSnap.Count;
                    }
                    catch { /* non-fatal */ }

                    try
                    {
                        var settings = await _firebase.GetPlatformSettingsAsync();
                        badges.MaintenanceEnabled = settings.MaintenanceBannerEnabled;
                        badges.MaintenanceText = settings.MaintenanceBannerText;
                        badges.SupportEmail = settings.SupportContactEmail;
                    }
                    catch { /* non-fatal */ }

                    _cache.Set(CacheKey, badges, TimeSpan.FromSeconds(20));
                }

                controller.ViewData["NavPendingReports"] = badges.PendingReports;
                controller.ViewData["NavOpenTickets"] = badges.OpenSupportTickets;
                controller.ViewData["MaintenanceBannerEnabled"] = badges.MaintenanceEnabled;
                controller.ViewData["MaintenanceBannerText"] = badges.MaintenanceText;
                controller.ViewData["SupportContactEmail"] = badges.SupportEmail;
            }

            await next();
        }

        private class ShellBadgeCache
        {
            public int PendingReports { get; set; }
            public int OpenSupportTickets { get; set; }
            public bool MaintenanceEnabled { get; set; }
            public string MaintenanceText { get; set; } = "";
            public string SupportEmail { get; set; } = "support@edunest.edu";
        }
    }
}
