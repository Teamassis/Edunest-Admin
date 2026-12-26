using System.Security.Claims;
using EduNestAdmin.Models;
using EduNestAdmin.Services;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;

namespace EduNestAdmin.Controllers
{
    [Authorize(Roles = "admin,super_admin")]
    public class SupportController : Controller
    {
        private readonly FirebaseService _firebase;
        private readonly AdminAuthService _adminAuth;

        public SupportController(FirebaseService firebase, AdminAuthService adminAuth)
        {
            _firebase = firebase;
            _adminAuth = adminAuth;
        }

        [HttpGet]
        public async Task<IActionResult> Index(string? status = null, string? priority = null, string? search = null)
        {
            var allTickets = await _firebase.GetSupportTicketsAsync();

            var filtered = allTickets.AsEnumerable();
            if (!string.IsNullOrWhiteSpace(status))
                filtered = filtered.Where(t => string.Equals(t.Status, status, StringComparison.OrdinalIgnoreCase));
            if (!string.IsNullOrWhiteSpace(priority))
                filtered = filtered.Where(t => string.Equals(t.Priority, priority, StringComparison.OrdinalIgnoreCase));
            if (!string.IsNullOrWhiteSpace(search))
            {
                var q = search.Trim().ToLowerInvariant();
                filtered = filtered.Where(t =>
                    t.Subject.ToLowerInvariant().Contains(q) ||
                    t.StudentName.ToLowerInvariant().Contains(q) ||
                    t.StudentEmail.ToLowerInvariant().Contains(q) ||
                    t.Category.ToLowerInvariant().Contains(q) ||
                    t.Id.ToLowerInvariant().Contains(q));
            }

            var vm = new SupportIndexViewModel
            {
                Tickets = filtered.ToList(),
                StatusFilter = status ?? "",
                PriorityFilter = priority ?? "",
                Search = search ?? "",
                OpenCount = allTickets.Count(t => t.Status == "open"),
                InProgressCount = allTickets.Count(t => t.Status == "in_progress"),
                ResolvedCount = allTickets.Count(t => t.Status is "resolved" or "closed"),
                UrgentCount = allTickets.Count(t => t.Priority == "urgent" && t.Status is "open" or "in_progress")
            };

            return View(vm);
        }

        [HttpGet]
        public async Task<IActionResult> Details(string id)
        {
            if (string.IsNullOrWhiteSpace(id)) return NotFound();

            var ticket = await _firebase.GetSupportTicketAsync(id);
            if (ticket == null) return NotFound();

            return View(ticket);
        }

        [HttpPost]
        [ValidateAntiForgeryToken]
        public async Task<IActionResult> Reply(string id, string replyBody, string? newStatus)
        {
            if (string.IsNullOrWhiteSpace(id)) return NotFound();
            if (string.IsNullOrWhiteSpace(replyBody))
            {
                TempData["Error"] = "Reply message cannot be empty.";
                return RedirectToAction(nameof(Details), new { id });
            }

            var actorUid = User.FindFirstValue(ClaimTypes.NameIdentifier) ?? "";
            var actorName = User.FindFirstValue(ClaimTypes.Name) ?? "EduNest Admin";

            try
            {
                await _firebase.ReplySupportTicketAsync(id, actorUid, actorName, replyBody, newStatus);
                await _adminAuth.WriteAuditLogAsync(
                    actorUid, actorName,
                    action: "SUPPORT_TICKET_REPLIED",
                    targetType: "supportTicket",
                    targetId: id,
                    targetLabel: $"Ticket {id}",
                    details: $"Sent admin reply" + (!string.IsNullOrWhiteSpace(newStatus) ? $" and set status to '{newStatus}'." : "."));

                TempData["Success"] = "Reply saved and notification sent to the student.";
            }
            catch (KeyNotFoundException)
            {
                return NotFound();
            }

            return RedirectToAction(nameof(Details), new { id });
        }

        [HttpPost]
        [ValidateAntiForgeryToken]
        public async Task<IActionResult> UpdateMeta(string id, string? status, string? priority)
        {
            if (string.IsNullOrWhiteSpace(id)) return NotFound();

            var allowedStatuses = new[] { "open", "in_progress", "resolved", "closed" };
            var allowedPriorities = new[] { "low", "normal", "high", "urgent" };

            status = !string.IsNullOrWhiteSpace(status) && allowedStatuses.Contains(status.ToLowerInvariant()) ? status.ToLowerInvariant() : null;
            priority = !string.IsNullOrWhiteSpace(priority) && allowedPriorities.Contains(priority.ToLowerInvariant()) ? priority.ToLowerInvariant() : null;

            var actorName = User.FindFirstValue(ClaimTypes.Name) ?? "Admin";
            await _firebase.UpdateSupportTicketAsync(id, status, priority, actorName);

            await _adminAuth.WriteAuditLogAsync(
                User.FindFirstValue(ClaimTypes.NameIdentifier) ?? "",
                actorName,
                action: "SUPPORT_TICKET_UPDATED",
                targetType: "supportTicket",
                targetId: id,
                targetLabel: $"Ticket {id}",
                details: $"Updated ticket (status={status ?? "unchanged"}, priority={priority ?? "unchanged"}).");

            TempData["Success"] = "Ticket updated.";
            return RedirectToAction(nameof(Details), new { id });
        }
    }
}
