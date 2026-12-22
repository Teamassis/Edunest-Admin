using EduNestAdmin.Models;
using EduNestAdmin.Services;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using System.Security.Claims;

namespace EduNestAdmin.Controllers
{
    [Authorize(Roles = "admin,super_admin")]
    public class SupportController : Controller
    {
        private readonly SupportService _support;

        public SupportController(SupportService support)
        {
            _support = support;
        }

        public async Task<IActionResult> Index(
            string? status,
            string? category,
            string? priority,
            string? search)
        {
            var model = await _support.GetDashboardAsync(status, category, priority, search);
            ViewBag.Status = status;
            ViewBag.Category = category;
            ViewBag.Priority = priority;
            ViewBag.Search = search;
            return View(model);
        }

        public async Task<IActionResult> Details(string id)
        {
            try
            {
                var result = await _support.GetTicketAsync(id);
                var model = new SupportDashboardViewModel
                {
                    SelectedTicket = result.Ticket,
                    Messages = result.Messages,
                    InternalNotes = await _support.GetInternalNotesAsync(id)
                };
                return View(model);
            }
            catch (KeyNotFoundException)
            {
                return NotFound();
            }
        }

        [HttpPost]
        [ValidateAntiForgeryToken]
        public async Task<IActionResult> Reply(
            string ticketId,
            string message,
            string? status,
            string? priority,
            string? assignedAdminId,
            string? assignedAdminName)
        {
            if (string.IsNullOrWhiteSpace(ticketId) || string.IsNullOrWhiteSpace(message))
            {
                return RedirectToAction(nameof(Details), new { id = ticketId });
            }

            await _support.AddReplyAsync(
                ticketId,
                User.FindFirstValue(ClaimTypes.NameIdentifier) ?? "",
                User.Identity?.Name ?? "Administrator",
                message.Trim(),
                status,
                priority,
                assignedAdminId,
                assignedAdminName);

            return RedirectToAction(nameof(Details), new { id = ticketId });
        }

        [HttpPost]
        [ValidateAntiForgeryToken]
        public async Task<IActionResult> InternalNote(string ticketId, string note)
        {
            if (!string.IsNullOrWhiteSpace(ticketId) && !string.IsNullOrWhiteSpace(note))
            {
                await _support.AddInternalNoteAsync(
                    ticketId,
                    User.FindFirstValue(ClaimTypes.NameIdentifier) ?? "",
                    User.Identity?.Name ?? "Administrator",
                    note.Trim());
            }
            return RedirectToAction(nameof(Details), new { id = ticketId });
        }

        [HttpPost]
        [ValidateAntiForgeryToken]
        public async Task<IActionResult> UpdateTicket(
            string ticketId,
            string? status,
            string? priority,
            string? assignedAdminId,
            string? assignedAdminName)
        {
            await _support.UpdateTicketAsync(
                ticketId,
                User.FindFirstValue(ClaimTypes.NameIdentifier) ?? "",
                User.Identity?.Name ?? "Administrator",
                status,
                priority,
                assignedAdminId,
                assignedAdminName);

            return RedirectToAction(nameof(Details), new { id = ticketId });
        }
    }
}
