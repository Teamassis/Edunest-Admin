using System.Security.Claims;
using EduNestAdmin.Models;
using EduNestAdmin.Services;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;

namespace EduNestAdmin.Controllers
{
    [Authorize(Roles = "admin,super_admin")]
    public class FaqController : Controller
    {
        private readonly FirebaseService _firebaseService;
        private readonly AdminAuthService _adminAuth;

        public FaqController(FirebaseService firebaseService, AdminAuthService adminAuth)
        {
            _firebaseService = firebaseService;
            _adminAuth = adminAuth;
        }

        [HttpGet]
        public async Task<IActionResult> Index()
        {
            var model = new FaqViewModel
            {
                Roles = new List<RoleItem>
                {
                    new()
                    {
                        Name = "Super Admin",
                        Badge = "Full Access",
                        BadgeColor = "#153D70",
                        Description = "All platform operations plus Admin Management, System Settings, and Audit Logs."
                    },
                    new()
                    {
                        Name = "Normal Admin",
                        Badge = "Operations",
                        BadgeColor = "#0288D1",
                        Description = "Manages students, posts, reports, library lessons, FAQs, notifications, support tickets, and Todo Analytics."
                    },
                    new()
                    {
                        Name = "Student (user)",
                        Badge = "Mobile App Only",
                        BadgeColor = "#5E7184",
                        Description = "Accesses the EduNest Flutter mobile app. Blocked from signing into this Admin Portal."
                    }
                },
                Faqs = await _firebaseService.GetFaqs()
            };

            return View(model);
        }

        [HttpPost]
        [ValidateAntiForgeryToken]
        public async Task<IActionResult> Create(string question, string answer)
        {
            if (string.IsNullOrWhiteSpace(question) || string.IsNullOrWhiteSpace(answer))
            {
                TempData["FaqError"] = "Question and answer are required.";
                return RedirectToAction(nameof(Index));
            }

            var id = await _firebaseService.CreateFaq(new FaqItem
            {
                question = question.Trim(),
                answer = answer.Trim()
            });

            await _adminAuth.WriteAuditLogAsync(
                User.FindFirstValue(ClaimTypes.NameIdentifier) ?? "",
                User.FindFirstValue(ClaimTypes.Name) ?? "Admin",
                action: "FAQ_CREATED",
                targetType: "faq",
                targetId: id,
                targetLabel: question.Trim(),
                details: "Added a new FAQ entry.");

            TempData["FaqSuccess"] = "FAQ added successfully.";
            return RedirectToAction(nameof(Index));
        }

        [HttpPost]
        [ValidateAntiForgeryToken]
        public async Task<IActionResult> Edit(string id, string question, string answer)
        {
            if (string.IsNullOrWhiteSpace(id) || string.IsNullOrWhiteSpace(question) || string.IsNullOrWhiteSpace(answer))
            {
                TempData["FaqError"] = "Question and answer are required.";
                return RedirectToAction(nameof(Index));
            }

            await _firebaseService.UpdateFaq(id, question, answer);

            await _adminAuth.WriteAuditLogAsync(
                User.FindFirstValue(ClaimTypes.NameIdentifier) ?? "",
                User.FindFirstValue(ClaimTypes.Name) ?? "Admin",
                action: "FAQ_UPDATED",
                targetType: "faq",
                targetId: id,
                targetLabel: question.Trim(),
                details: "Updated FAQ question/answer.");

            TempData["FaqSuccess"] = "FAQ updated successfully.";
            return RedirectToAction(nameof(Index));
        }

        [HttpPost]
        [ValidateAntiForgeryToken]
        public async Task<IActionResult> Delete(string id)
        {
            if (!string.IsNullOrWhiteSpace(id))
            {
                await _firebaseService.DeleteFaq(id);
                await _adminAuth.WriteAuditLogAsync(
                    User.FindFirstValue(ClaimTypes.NameIdentifier) ?? "",
                    User.FindFirstValue(ClaimTypes.Name) ?? "Admin",
                    action: "FAQ_DELETED",
                    targetType: "faq",
                    targetId: id,
                    targetLabel: id,
                    details: "Deleted FAQ entry.");
                TempData["FaqSuccess"] = "FAQ deleted.";
            }

            return RedirectToAction(nameof(Index));
        }
    }
}
