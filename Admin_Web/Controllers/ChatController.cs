using EduNestAdmin.Models;
using EduNestAdmin.Services;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;

namespace Admin_Web.Controllers
{
<<<<<<< HEAD
    // Chat usage statistics only. No message content is read or shown.
=======
    [Authorize(Roles = "admin,super_admin")]
>>>>>>> 5718e9728ba137e6a5ce11a6fffeb9ac586518d0
    public class ChatController : Controller
    {
        private readonly ChatService _chat;

        public ChatController(ChatService chat)
        {
            _chat = chat;
        }

        // GET /Chat/Index?tab=rooms&period=30d&q=&type=&status=&sort=&page=1
        public async Task<IActionResult> Index(
            string? period, string? q, string? type, string? status,
            string? sort, string? tab, int page = 1, bool refresh = false)
        {
            ChatViewModel model = await _chat.GetStatsAsync(
                period, q, type, status, sort, page, refresh);

            model.Tab = tab == "rooms" ? "rooms" : "overview";

            return View(model);
        }
    }
}