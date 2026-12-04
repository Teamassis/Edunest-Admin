using EduNestAdmin.Models;
using EduNestAdmin.Services;
using Microsoft.AspNetCore.Mvc;

namespace EduNestAdmin.Controllers
{
    public class TodoController : Controller
    {
        private readonly FirebaseService _firebaseService;
        public TodoController(FirebaseService firebaseService)
        {
            _firebaseService = firebaseService;
        }
        public IActionResult Index()
        {
            var model = new TodoViewModel();
            return View(model);
        }
    }
}