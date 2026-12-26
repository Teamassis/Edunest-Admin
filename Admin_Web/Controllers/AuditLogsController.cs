using EduNestAdmin.Models;
using EduNestAdmin.Services;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;

namespace EduNestAdmin.Controllers
{
    [Authorize(Roles = "super_admin")]
    public class AuditLogsController : Controller
    {
        private readonly AdminAuthService _adminAuth;

        public AuditLogsController(AdminAuthService adminAuth)
        {
            _adminAuth = adminAuth;
        }

        [HttpGet]
        public async Task<IActionResult> Index(string? search = null, string? actionFilter = null)
        {
            var allLogs = await _adminAuth.GetAuditLogsAsync(limit: 300);

            var availableActions = allLogs
                .Select(l => l.Action)
                .Where(a => !string.IsNullOrWhiteSpace(a))
                .Distinct()
                .OrderBy(a => a)
                .ToList();

            var filtered = allLogs.AsEnumerable();
            if (!string.IsNullOrWhiteSpace(actionFilter))
            {
                filtered = filtered.Where(l => string.Equals(l.Action, actionFilter, StringComparison.OrdinalIgnoreCase));
            }

            if (!string.IsNullOrWhiteSpace(search))
            {
                var q = search.Trim().ToLowerInvariant();
                filtered = filtered.Where(l =>
                    l.ActorName.ToLowerInvariant().Contains(q) ||
                    l.ActorUid.ToLowerInvariant().Contains(q) ||
                    l.TargetLabel.ToLowerInvariant().Contains(q) ||
                    l.TargetId.ToLowerInvariant().Contains(q) ||
                    l.Details.ToLowerInvariant().Contains(q) ||
                    l.Action.ToLowerInvariant().Contains(q));
            }

            var vm = new AuditLogsPageViewModel
            {
                Logs = filtered.ToList(),
                AvailableActions = availableActions,
                Search = search ?? "",
                ActionFilter = actionFilter ?? ""
            };

            return View(vm);
        }
    }
}
