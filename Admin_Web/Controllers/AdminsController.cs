using FirebaseAdmin.Auth;
using Google.Cloud.Firestore;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;

namespace EduNestAdmin.Controllers
{
    [Authorize(Roles = "super_admin")]
    public class AdminsController : Controller
    {
        private readonly FirebaseServiceCompat _firebaseCompat;

        public AdminsController(EduNestAdmin.Services.FirebaseService firebase)
        {
            _firebaseCompat = new FirebaseServiceCompat(firebase.Firestore);
        }

        public async Task<IActionResult> Index()
        {
            var snapshot = await _firebaseCompat.Firestore.Collection("admins").GetSnapshotAsync();
            var administrators = snapshot.Documents.Where(d => d.Exists).Select(d =>
            {
                var data = d.ToDictionary();
                return new
                {
                    Uid = d.Id,
                    Email = data.TryGetValue("email", out var email) ? email?.ToString() ?? "" : "",
                    Name = data.TryGetValue("name", out var name) ? name?.ToString() ?? "" : "",
                    Role = data.TryGetValue("role", out var role) ? role?.ToString() ?? "" : "",
                    Status = data.TryGetValue("status", out var status) ? status?.ToString() ?? "inactive" : "inactive"
                };
            }).ToList();

            ViewBag.Administrators = administrators;
            return View();
        }

        [HttpPost]
        [ValidateAntiForgeryToken]
        public async Task<IActionResult> Create(string email, string password, string name, string role)
        {
            if (string.IsNullOrWhiteSpace(email) ||
                string.IsNullOrWhiteSpace(password) ||
                (role != "admin" && role != "super_admin"))
            {
                TempData["Error"] = "A valid email, password, name, and role are required.";
                return RedirectToAction(nameof(Index));
            }

            try
            {
                var user = await FirebaseAuth.DefaultInstance.CreateUserAsync(new UserRecordArgs
                {
                    Email = email.Trim(),
                    Password = password,
                    DisplayName = name?.Trim(),
                    EmailVerified = false,
                    Disabled = false
                });

                await FirebaseAuth.DefaultInstance.SetCustomUserClaimsAsync(
                    user.Uid,
                    new Dictionary<string, object> { ["role"] = role });

                await _firebaseCompat.Firestore.Collection("admins").Document(user.Uid).SetAsync(
                    new Dictionary<string, object>
                    {
                        ["uid"] = user.Uid,
                        ["email"] = email.Trim(),
                        ["name"] = name?.Trim() ?? "",
                        ["role"] = role,
                        ["status"] = "active",
                        ["createdAt"] = Timestamp.GetCurrentTimestamp()
                    });

                await AddAuditAsync("created_administrator", user.Uid);
            }
            catch (Exception ex)
            {
                TempData["Error"] = ex.Message;
            }

            return RedirectToAction(nameof(Index));
        }

        [HttpPost]
        [ValidateAntiForgeryToken]
        public async Task<IActionResult> Update(string uid, string role, string status)
        {
            if (string.IsNullOrWhiteSpace(uid) ||
                (role != "admin" && role != "super_admin") ||
                (status != "active" && status != "inactive" && status != "suspended"))
            {
                TempData["Error"] = "Invalid administrator update.";
                return RedirectToAction(nameof(Index));
            }

            await FirebaseAuth.DefaultInstance.SetCustomUserClaimsAsync(
                uid,
                new Dictionary<string, object> { ["role"] = role });

            await FirebaseAuth.DefaultInstance.UpdateUserAsync(new UserRecordArgs
            {
                Uid = uid,
                Disabled = status != "active"
            });

            await _firebaseCompat.Firestore.Collection("admins").Document(uid).SetAsync(
                new Dictionary<string, object>
                {
                    ["role"] = role,
                    ["status"] = status,
                    ["updatedAt"] = Timestamp.GetCurrentTimestamp()
                },
                SetOptions.MergeAll);

            await AddAuditAsync("updated_administrator", uid);
            return RedirectToAction(nameof(Index));
        }

        private async Task AddAuditAsync(string action, string targetUid)
        {
            await _firebaseCompat.Firestore.Collection("adminAuditLogs").AddAsync(
                new Dictionary<string, object>
                {
                    ["action"] = action,
                    ["targetUid"] = targetUid,
                    ["adminUid"] = User.FindFirst(System.Security.Claims.ClaimTypes.NameIdentifier)?.Value ?? "",
                    ["adminName"] = User.Identity?.Name ?? "",
                    ["createdAt"] = Timestamp.GetCurrentTimestamp()
                });
        }

        private sealed class FirebaseServiceCompat
        {
            public FirebaseServiceCompat(FirestoreDb firestore)
            {
                Firestore = firestore;
            }

            public FirestoreDb Firestore { get; }
        }
    }
}
