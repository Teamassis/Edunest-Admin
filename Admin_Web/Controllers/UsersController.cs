using EduNestAdmin.Services;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;

namespace EduNestAdmin.Controllers
{
    [Authorize(Roles = "admin,super_admin")]
    public class UsersController : Controller
    {
        private readonly FirebaseService _firebaseServices;

        public UsersController(FirebaseService firebaseServices)
        {
            _firebaseServices = firebaseServices;
        }

        public async Task<IActionResult> Index()
        {
            var users = await _firebaseServices.GetUsers();
            return View(users);
        }

        [HttpPost]
        [ValidateAntiForgeryToken]
        public async Task<IActionResult> Delete(string uid)
        {
            if (!string.IsNullOrEmpty(uid))
                await _firebaseServices.DeleteUser(uid);

            return RedirectToAction(nameof(Index));
        }
    }
}