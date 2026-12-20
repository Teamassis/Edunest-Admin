using EduNestAdmin.Models;
using EduNestAdmin.Services;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;

namespace EduNestAdmin.Controllers
{
    [Authorize(Roles = "admin,super_admin")]
    public class TodoController : Controller
    {
        private readonly FirebaseService _firebaseService;

        public TodoController(FirebaseService firebaseService)
        {
            _firebaseService = firebaseService;
        }

        public async Task<IActionResult> Index()
        {
            try
            {
                var model = await _firebaseService.GetTodoDashboardData();
                return View(model);
            }
            catch (Exception ex)
            {
                var fallback = new TodoViewModel
                {
                    LoadError = $"Unable to load To-Do List telemetry from Firestore: {ex.Message}"
                };
                return View(fallback);
            }
        }
    }
}