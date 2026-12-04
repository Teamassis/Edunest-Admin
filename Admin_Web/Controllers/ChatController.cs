using Admin_Web.Models;
using EduNestAdmin.Models;
using EduNestAdmin.Services;
using Microsoft.AspNetCore.Mvc;

namespace EduNestAdmin.Controllers
{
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
