using System.Security.Claims;
using EduNestAdmin.Models;
using EduNestAdmin.Services;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;

namespace EduNestAdmin.Controllers
{
    [Authorize(Roles = "admin,super_admin")]
    public class PostsController : Controller
    {
        private readonly FirebaseService _firebase;
        private readonly AdminAuthService _adminAuth;

        public PostsController(FirebaseService firebase, AdminAuthService adminAuth)
        {
            _firebase = firebase;
            _adminAuth = adminAuth;
        }

        [HttpGet]
        public async Task<IActionResult> Index(string? search = null, string? media = null, string? status = null)
        {
            var users = await _firebase.GetUsers();
            var userLookup = users.ToDictionary(u => u.Uid, u => u);

            var reports = await _firebase.GetAllReportsAsync();
            var reportCounts = reports
                .Where(r => r.TargetType == "post" && !string.IsNullOrWhiteSpace(r.TargetId))
                .GroupBy(r => r.TargetId)
                .ToDictionary(g => g.Key, g => g.Count());

            var allPosts = await _firebase.GetPostsAsync(userLookup, reportCounts);

            var filtered = allPosts.AsEnumerable();
            if (!string.IsNullOrWhiteSpace(search))
            {
                var q = search.Trim().ToLowerInvariant();
                filtered = filtered.Where(p =>
                    p.Text.ToLowerInvariant().Contains(q) ||
                    p.AuthorName.ToLowerInvariant().Contains(q) ||
                    p.AuthorEmail.ToLowerInvariant().Contains(q) ||
                    p.Id.ToLowerInvariant().Contains(q));
            }

            if (!string.IsNullOrWhiteSpace(media))
            {
                filtered = filtered.Where(p => string.Equals(p.MediaType, media, StringComparison.OrdinalIgnoreCase));
            }

            if (status == "active") filtered = filtered.Where(p => !p.IsDeleted);
            if (status == "removed") filtered = filtered.Where(p => p.IsDeleted);
            if (status == "reported") filtered = filtered.Where(p => p.ReportCount > 0);

            var vm = new PostsIndexViewModel
            {
                Posts = filtered.ToList(),
                Search = search ?? "",
                MediaFilter = media ?? "",
                StatusFilter = status ?? "",
                TotalPosts = allPosts.Count,
                ActivePosts = allPosts.Count(p => !p.IsDeleted),
                RemovedPosts = allPosts.Count(p => p.IsDeleted),
                TotalComments = allPosts.Sum(p => p.CommentsCount)
            };

            return View(vm);
        }

        [HttpGet]
        public async Task<IActionResult> Details(string id)
        {
            if (string.IsNullOrWhiteSpace(id)) return NotFound();

            var post = await _firebase.GetPostAsync(id);
            if (post == null) return NotFound();

            return View(post);
        }

        [HttpPost]
        [ValidateAntiForgeryToken]
        public async Task<IActionResult> SoftDelete(string id, string? returnTo)
        {
            if (string.IsNullOrWhiteSpace(id)) return NotFound();

            var actorUid = User.FindFirstValue(ClaimTypes.NameIdentifier) ?? "";
            var actorName = User.FindFirstValue(ClaimTypes.Name) ?? "Admin";

            await _firebase.SoftDeletePostAsync(id, actorUid);
            await _adminAuth.WriteAuditLogAsync(
                actorUid, actorName,
                action: "POST_REMOVED",
                targetType: "post",
                targetId: id,
                targetLabel: $"Post {id}",
                details: "Soft-deleted post for moderation (isDeleted = true).");

            TempData["Success"] = "Post has been removed from student feeds.";
            return returnTo == "details" ? RedirectToAction(nameof(Details), new { id }) : RedirectToAction(nameof(Index));
        }

        [HttpPost]
        [ValidateAntiForgeryToken]
        public async Task<IActionResult> Restore(string id, string? returnTo)
        {
            if (string.IsNullOrWhiteSpace(id)) return NotFound();

            await _firebase.RestorePostAsync(id);
            await _adminAuth.WriteAuditLogAsync(
                User.FindFirstValue(ClaimTypes.NameIdentifier) ?? "",
                User.FindFirstValue(ClaimTypes.Name) ?? "Admin",
                action: "POST_RESTORED",
                targetType: "post",
                targetId: id,
                targetLabel: $"Post {id}",
                details: "Restored moderated post (isDeleted = false).");

            TempData["Success"] = "Post has been restored.";
            return returnTo == "details" ? RedirectToAction(nameof(Details), new { id }) : RedirectToAction(nameof(Index));
        }

        [HttpPost]
        [ValidateAntiForgeryToken]
        public async Task<IActionResult> DeletePermanent(string id)
        {
            if (string.IsNullOrWhiteSpace(id)) return NotFound();

            await _firebase.DeletePostPermanentlyAsync(id);
            await _adminAuth.WriteAuditLogAsync(
                User.FindFirstValue(ClaimTypes.NameIdentifier) ?? "",
                User.FindFirstValue(ClaimTypes.Name) ?? "Admin",
                action: "POST_DELETED_PERMANENT",
                targetType: "post",
                targetId: id,
                targetLabel: $"Post {id}",
                details: "Permanently deleted post document from Firestore.");

            TempData["Success"] = "Post permanently deleted.";
            return RedirectToAction(nameof(Index));
        }

        [HttpPost]
        [ValidateAntiForgeryToken]
        public async Task<IActionResult> DeleteComment(string postId, string commentId)
        {
            if (string.IsNullOrWhiteSpace(postId) || string.IsNullOrWhiteSpace(commentId))
                return BadRequest();

            var removed = await _firebase.DeleteCommentFromPostAsync(postId, commentId);
            if (removed)
            {
                await _adminAuth.WriteAuditLogAsync(
                    User.FindFirstValue(ClaimTypes.NameIdentifier) ?? "",
                    User.FindFirstValue(ClaimTypes.Name) ?? "Admin",
                    action: "COMMENT_REMOVED",
                    targetType: "comment",
                    targetId: commentId,
                    targetLabel: $"Comment on post {postId}",
                    details: "Removed inappropriate comment or reply from post.");

                TempData["Success"] = "Comment removed.";
            }
            else
            {
                TempData["Error"] = "Comment could not be found.";
            }

            return RedirectToAction(nameof(Details), new { id = postId });
        }
    }
}
