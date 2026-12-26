using Admin_Web.Models;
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

        public FaqController(FirebaseService firebaseService)
        {
            _firebaseService = firebaseService;
        }

        public async Task<IActionResult> Index()
        {
            var model = new FaqViewModel
            {
                Roles = new List<RoleItem>
                {
                    new RoleItem
                    {
                        Name = "Superadmin",
                        Badge = "Full Access",
                        BadgeColor = "#10b981",
                        Description = "Complete system control, user deletions, database migrations."
                    },
                    new RoleItem
                    {
                        Name = "Department Head",
                        Badge = "Department Scope",
                        BadgeColor = "#6366f1",
                        Description = "Manage department library generations, approve professor uploads."
                    },
                    new RoleItem
                    {
                        Name = "Student / Viewer",
                        Badge = "Read-Only",
                        BadgeColor = "#f59e0b",
                        Description = "Secure PDF preview reading, download permitted books & slides."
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

            await _firebaseService.CreateFaq(new FaqItem
            {
                question = question,
                answer = answer
            });

            TempData["FaqSuccess"] = "FAQ added.";
            return RedirectToAction(nameof(Index));
        }

        [HttpPost]
        [ValidateAntiForgeryToken]
        public async Task<IActionResult> Delete(string id)
        {
            if (!string.IsNullOrWhiteSpace(id))
            {
                await _firebaseService.DeleteFaq(id);
                TempData["FaqSuccess"] = "FAQ deleted.";
            }

            return RedirectToAction(nameof(Index));
        }
    }
}
