using EduNestAdmin.Services;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;

namespace EduNestAdmin.Controllers
{
    [Authorize(Roles = "admin,super_admin")]
    public class ChatController : Controller
    {
        private readonly FirebaseService _firebaseService;

        public ChatController(FirebaseService firebaseService)
        {
            _firebaseService = firebaseService;
        }

        [HttpGet]
        public async Task<IActionResult> Index()
        {
            var model = await _firebaseService.GetChatSummaryAsync();
            return View(model);
        }
    }
}
