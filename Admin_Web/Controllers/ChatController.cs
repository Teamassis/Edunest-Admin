using Admin_Web.Models;
using EduNestAdmin.Models;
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
 
        public IActionResult Index()
        {
            var model = new ChatViewModel();
            return View(model);
        }
    }
}
