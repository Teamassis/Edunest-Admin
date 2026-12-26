using System.Security.Claims;
using EduNestAdmin.Models;
using EduNestAdmin.Services;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;

namespace EduNestAdmin.Controllers
{
    [Authorize(Roles = "super_admin")]
    public class AdminManagementController : Controller
    {
        private readonly AdminAuthService _adminAuth;

        public AdminManagementController(AdminAuthService adminAuth)
        {
            _adminAuth = adminAuth;
        }

        [HttpGet]
        public async Task<IActionResult> Index(string? search = null, string? role = null, string? status = null)
        {
            var allAdmins = await _adminAuth.GetAllAdminsAsync();
            var currentUid = User.FindFirstValue(ClaimTypes.NameIdentifier) ?? "";

            var filtered = allAdmins.AsEnumerable();
            if (!string.IsNullOrWhiteSpace(search))
            {
                var q = search.Trim().ToLowerInvariant();
                filtered = filtered.Where(a =>
                    a.Name.ToLowerInvariant().Contains(q) ||
                    a.Email.ToLowerInvariant().Contains(q) ||
                    a.Uid.ToLowerInvariant().Contains(q));
            }

            if (!string.IsNullOrWhiteSpace(role))
            {
                filtered = filtered.Where(a => string.Equals(a.EffectiveRole, role, StringComparison.OrdinalIgnoreCase));
            }

            if (!string.IsNullOrWhiteSpace(status))
            {
                filtered = filtered.Where(a => string.Equals(a.Status, status, StringComparison.OrdinalIgnoreCase));
            }

            var vm = new AdminManagementPageViewModel
            {
                Admins = filtered.ToList(),
                CurrentAdminUid = currentUid,
                Search = search ?? "",
                RoleFilter = role ?? "",
                StatusFilter = status ?? "",
                TotalCount = allAdmins.Count,
                SuperAdminCount = allAdmins.Count(a => a.EffectiveRole == AdminRoles.SuperAdmin),
                NormalAdminCount = allAdmins.Count(a => a.EffectiveRole == AdminRoles.Admin),
                ActiveCount = allAdmins.Count(a => a.Status == AdminStatuses.Active && !a.AuthDisabled),
                InactiveCount = allAdmins.Count(a => a.Status != AdminStatuses.Active || a.AuthDisabled)
            };

            return View(vm);
        }

        [HttpPost]
        [ValidateAntiForgeryToken]
        public async Task<IActionResult> Create(CreateAdminViewModel model)
        {
            if (!ModelState.IsValid)
            {
                TempData["Error"] = string.Join(" ", ModelState.Values.SelectMany(v => v.Errors).Select(e => e.ErrorMessage));
                return RedirectToAction(nameof(Index));
            }

            var actorUid = User.FindFirstValue(ClaimTypes.NameIdentifier) ?? "";
            var actorName = User.FindFirstValue(ClaimTypes.Name) ?? "Super Admin";

            try
            {
                var result = await _adminAuth.CreateAdminAsync(actorUid, actorName, model);
                TempData[result.Success ? "Success" : "Error"] = result.Message;
            }
            catch (UnauthorizedAccessException ex)
            {
                return StatusCode(StatusCodes.Status403Forbidden, ex.Message);
            }

            return RedirectToAction(nameof(Index));
        }

        [HttpPost]
        [ValidateAntiForgeryToken]
        public async Task<IActionResult> UpdateName(string uid, string name)
        {
            var actorUid = User.FindFirstValue(ClaimTypes.NameIdentifier) ?? "";
            var actorName = User.FindFirstValue(ClaimTypes.Name) ?? "Super Admin";

            var result = await _adminAuth.UpdateAdminNameAsync(actorUid, actorName, uid, name);
            TempData[result.Success ? "Success" : "Error"] = result.Message;
            return RedirectToAction(nameof(Index));
        }

        [HttpPost]
        [ValidateAntiForgeryToken]
        public async Task<IActionResult> ChangeRole(string uid, string role)
        {
            var actorUid = User.FindFirstValue(ClaimTypes.NameIdentifier) ?? "";
            var actorName = User.FindFirstValue(ClaimTypes.Name) ?? "Super Admin";

            var result = await _adminAuth.ChangeAdminRoleAsync(actorUid, actorName, uid, role);
            TempData[result.Success ? "Success" : "Error"] = result.Message;
            return RedirectToAction(nameof(Index));
        }

        [HttpPost]
        [ValidateAntiForgeryToken]
        public async Task<IActionResult> ChangeStatus(string uid, string status)
        {
            var actorUid = User.FindFirstValue(ClaimTypes.NameIdentifier) ?? "";
            var actorName = User.FindFirstValue(ClaimTypes.Name) ?? "Super Admin";

            var result = await _adminAuth.ChangeAdminStatusAsync(actorUid, actorName, uid, status);
            TempData[result.Success ? "Success" : "Error"] = result.Message;
            return RedirectToAction(nameof(Index));
        }

        [HttpPost]
        [ValidateAntiForgeryToken]
        public async Task<IActionResult> Remove(string uid)
        {
            var actorUid = User.FindFirstValue(ClaimTypes.NameIdentifier) ?? "";
            var actorName = User.FindFirstValue(ClaimTypes.Name) ?? "Super Admin";

            var result = await _adminAuth.RemoveAdminAsync(actorUid, actorName, uid);
            TempData[result.Success ? "Success" : "Error"] = result.Message;
            return RedirectToAction(nameof(Index));
        }
    }
}
