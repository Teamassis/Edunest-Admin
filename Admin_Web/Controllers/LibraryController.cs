using CloudinaryDotNet;
using CloudinaryDotNet.Actions;
using EduNestAdmin.Models;
using EduNestAdmin.Services;
using Microsoft.AspNetCore.Mvc;

using Microsoft.AspNetCore.Authorization;

namespace EduNestAdmin.Controllers
{
    [Authorize(Roles = "admin,super_admin")]
    public class LibraryController : Controller
    {
        private readonly FirebaseService _firebase;
        private readonly IConfiguration _configuration;

        public LibraryController(
            FirebaseService firebase,
            IConfiguration configuration)
        {
            _firebase = firebase;
            _configuration = configuration;
        }

        // =========================================================
        // SUBJECT
        // =========================================================

        [HttpGet]
        public async Task<IActionResult> Index()
        {
            var libraries = await _firebase.GetLibraries();

            // Number of lessons (PDFs/files) per department, shown on each card.
            var counts = await Task.WhenAll(
                libraries.Select(async l =>
                    (l.Id, Count: (await _firebase.GetLessons(l.Id)).Count)));

            ViewBag.LessonCounts = counts.ToDictionary(x => x.Id, x => x.Count);

            return View(libraries);
        }

        [HttpGet]
        public IActionResult Create()
        {
            return View();
        }

        [HttpPost]
        [ValidateAntiForgeryToken]
        public async Task<IActionResult> Create(LibraryViewModel model)
        {
            if (!ModelState.IsValid)
            {
                return View(model);
            }

            await _firebase.CreateLibrary(model);
            return RedirectToAction(nameof(Index));
        }

        [HttpGet]
        public async Task<IActionResult> Edit(string id)
        {
            if (string.IsNullOrWhiteSpace(id))
            {
                return NotFound();
            }

            var library = await _firebase.GetLibrary(id);

            if (library == null)
            {
                return NotFound();
            }

            return View(library);
        }

        [HttpPost]
        [ValidateAntiForgeryToken]
        public async Task<IActionResult> Edit(LibraryViewModel model)
        {
            if (!ModelState.IsValid)
            {
                return View(model);
            }

            var existing = await _firebase.GetLibrary(model.Id);

            if (existing == null)
            {
                return NotFound();
            }

            await _firebase.UpdateLibrary(model);
            return RedirectToAction(nameof(Index));
        }

        [HttpPost]
        [ValidateAntiForgeryToken]
        public async Task<IActionResult> Delete(string id)
        {
            if (string.IsNullOrWhiteSpace(id))
            {
                return NotFound();
            }

            await _firebase.DeleteLibrary(id);
            return RedirectToAction(nameof(Index));
        }


        // =========================================================
        // LESSON LIST
        // =========================================================

        [HttpGet]
        public async Task<IActionResult> Lessons(string subjectId)
        {
            if (string.IsNullOrWhiteSpace(subjectId))
            {
                return NotFound();
            }

            var subject = await _firebase.GetLibrary(subjectId);

            if (subject == null)
            {
                return NotFound();
            }

            var lessons = await _firebase.GetLessons(subjectId);
            EnsureImageUrls(lessons);

            // Needed so the Lessons view can render the
            // department tabs across ALL subjects, not just this one.
            var allLibraries = await _firebase.GetLibraries();

            ViewBag.SubjectId = subjectId;
            ViewBag.CategoryName = subject.Category;
            ViewBag.AllLibraries = allLibraries;

            PopulateExistingLists(lessons);

            return View(lessons);
        }


        // =========================================================
        // CREATE / EDIT LESSON
        // =========================================================

        [HttpGet]
        public async Task<IActionResult> CreateLesson(
            string subjectId,
            string? id)
        {
            if (string.IsNullOrWhiteSpace(subjectId))
            {
                return NotFound();
            }

            var subject = await _firebase.GetLibrary(subjectId);

            if (subject == null)
            {
                return NotFound();
            }

            ViewBag.SubjectId = subjectId;
            ViewBag.CategoryName = subject.Category;

            var lessons = await _firebase.GetLessons(subjectId);
            EnsureImageUrls(lessons);

            PopulateExistingLists(lessons);

            if (string.IsNullOrWhiteSpace(id))
            {
                return View("CreateLesson", new LessonViewModel
                {
                    LessonType = "Image"
                });
            }

            var lesson = lessons.FirstOrDefault(x => x.Id == id);

            if (lesson == null)
            {
                return NotFound();
            }

            return View("EditLesson", lesson);
        }


        [HttpPost]
        [ValidateAntiForgeryToken]
        public async Task<IActionResult> CreateLesson(
            string subjectId,
            LessonViewModel model)
        {
            if (string.IsNullOrWhiteSpace(subjectId))
            {
                return NotFound();
            }

            var subject = await _firebase.GetLibrary(subjectId);

            if (subject == null)
            {
                return NotFound();
            }

            ViewBag.SubjectId = subjectId;
            ViewBag.CategoryName = subject.Category;

            var lessons = await _firebase.GetLessons(subjectId);
            EnsureImageUrls(lessons);

            PopulateExistingLists(lessons);


            bool isNewLesson = string.IsNullOrWhiteSpace(model.Id);
            string viewName = isNewLesson ? "CreateLesson" : "EditLesson";

            LessonViewModel? existing = null;

            if (!isNewLesson)
            {
                existing = lessons.FirstOrDefault(x => x.Id == model.Id);

                if (existing == null)
                {
                    return NotFound();
                }
            }

            bool isImage = model.LessonType == "Image";
            bool isPdf = model.LessonType == "PDF";

            // Only a PDF keeps a single existing file; images are a list (below).
            bool canKeepExistingFile =
                isPdf &&
                existing != null &&
                existing.LessonType == "PDF" &&
                !string.IsNullOrWhiteSpace(existing.ExistingDetailUrl);

            model.ExistingDetailUrl =
                canKeepExistingFile ? existing!.ExistingDetailUrl : "";

            // Carry over the previous file size when keeping the existing PDF.
            if (canKeepExistingFile)
            {
                model.FileSizeBytes = existing!.FileSizeBytes;
            }

            // ---- Images (several per lesson) ----

            // Used to re-render the thumbnails if validation fails.
            model.ExistingImageUrls = existing?.ExistingImageUrls ?? new List<string>();

            // Images already saved on this lesson, minus the ones the admin removed.
            var keptImageUrls = new List<string>();

            if (isImage && existing != null && existing.LessonType == "Image")
            {
                var removed = new HashSet<string>(model.RemoveImageUrls ?? new List<string>());

                keptImageUrls = existing.ExistingImageUrls
                    .Where(u => !removed.Contains(u))
                    .ToList();
            }

            var newImages = (model.UploadImages ?? new List<IFormFile>())
                .Where(f => f != null && f.Length > 0)
                .ToList();


            // -----------------------------------------------------
            // Validation
            // -----------------------------------------------------

            model.Title = model.Title?.Trim() ?? "";

            // Generation is optional: store an empty string when not provided.
            model.Generation = model.Generation?.Trim() ?? "";

            if (string.IsNullOrWhiteSpace(model.Title))
            {
                ModelState.AddModelError(
                    nameof(model.Title),
                    "Please enter a lesson title.");
            }

            if (string.IsNullOrWhiteSpace(model.Type))
            {
                ModelState.AddModelError(
                    nameof(model.Type),
                    "Type is required.");
            }

            if (string.IsNullOrWhiteSpace(model.LessonType))
            {
                ModelState.AddModelError(
                    nameof(model.LessonType),
                    "Lesson Type is required.");
            }

            if (model.LessonType == "Text" &&
                string.IsNullOrWhiteSpace(model.DetailText))
            {
                ModelState.AddModelError(
                    nameof(model.DetailText),
                    "Please enter lesson text.");
            }

            if (isPdf &&
                model.UploadFile == null &&
                !canKeepExistingFile)
            {
                ModelState.AddModelError(
                    nameof(model.UploadFile),
                    "Please upload a PDF file.");
            }

            if (isImage &&
                keptImageUrls.Count == 0 &&
                newImages.Count == 0)
            {
                ModelState.AddModelError(
                    nameof(model.UploadImages),
                    "Please upload at least one image.");
            }

            if (isImage &&
                newImages.Any(f => !f.ContentType.StartsWith("image/", StringComparison.OrdinalIgnoreCase)))
            {
                ModelState.AddModelError(
                    nameof(model.UploadImages),
                    "Only image files are allowed.");
            }

            if (model.LessonType == "PDF" &&
                model.UploadFile != null &&
                !Path.GetExtension(model.UploadFile.FileName)
                    .Equals(".pdf", StringComparison.OrdinalIgnoreCase))
            {
                ModelState.AddModelError(
                    nameof(model.UploadFile),
                    "Only .pdf files are allowed.");
            }

            if (!ModelState.IsValid)
            {
                return View(viewName, model);
            }


            // -----------------------------------------------------
            // Build the final "Detail" value
            // -----------------------------------------------------

            string finalDetail = "";

            if (model.LessonType == "Text")
            {
                finalDetail = model.DetailText ?? "";
            }
            else if (isPdf)
            {
                if (model.UploadFile != null)
                {
                    try
                    {
                        finalDetail = await UploadToCloudinary(
                            model.UploadFile,
                            model.LessonType);

                        // Capture the real file size of the upload just made.
                        model.FileSizeBytes = model.UploadFile.Length;
                    }
                    catch (Exception ex)
                    {
                        ModelState.AddModelError(
                            string.Empty,
                            "Upload failed: " + ex.Message);

                        return View(viewName, model);
                    }
                }
                else
                {
                    finalDetail = model.ExistingDetailUrl ?? "";
                }
            }
            else if (isImage)
            {
                var finalImageUrls = new List<string>(keptImageUrls);

                try
                {
                    foreach (var image in newImages)
                    {
                        var url = await UploadToCloudinary(image, "Image");

                        if (!string.IsNullOrWhiteSpace(url))
                        {
                            finalImageUrls.Add(url);
                        }
                    }
                }
                catch (Exception ex)
                {
                    ModelState.AddModelError(
                        string.Empty,
                        "Upload failed: " + ex.Message);

                    return View(viewName, model);
                }

                model.ExistingImageUrls = finalImageUrls;

                if (newImages.Count > 0)
                {
                    long keptSize = keptImageUrls.Count > 0
                        ? (existing?.FileSizeBytes ?? 0)
                        : 0;

                    model.FileSizeBytes = keptSize + newImages.Sum(f => f.Length);
                }
                else
                {
                    model.FileSizeBytes = existing?.FileSizeBytes;
                }

                // "Detail" keeps the first image so anything that still
                // reads the old single-URL field keeps working.
                finalDetail = finalImageUrls.FirstOrDefault() ?? "";
            }

            model.DetailText = finalDetail;
            model.ExistingDetailUrl = finalDetail;


            if (isNewLesson)
            {
                await _firebase.CreateLesson(subjectId, model);
            }
            else
            {
                await _firebase.UpdateLesson(subjectId, model);
            }

            return RedirectToAction(
                nameof(Lessons),
                new { subjectId = subjectId });
        }


        // =========================================================
        // RENAME GENERATION / TYPE
        // (fixes typos like "Slided" -> "Slide" across all lessons
        // in this subject that currently use the old value)
        // =========================================================

        [HttpPost]
        [ValidateAntiForgeryToken]
        public async Task<IActionResult> RenameGeneration(
            string subjectId,
            string oldValue,
            string newValue)
        {
            newValue = newValue?.Trim() ?? "";

            if (!string.IsNullOrWhiteSpace(oldValue) &&
                !string.IsNullOrWhiteSpace(newValue) &&
                oldValue != newValue)
            {
                await _firebase.RenameLessonField(subjectId, "Generation", oldValue, newValue);
            }

            return RedirectToAction(nameof(Lessons), new { subjectId });
        }

        [HttpPost]
        [ValidateAntiForgeryToken]
        public async Task<IActionResult> RenameType(
            string subjectId,
            string oldValue,
            string newValue)
        {
            newValue = newValue?.Trim() ?? "";

            if (!string.IsNullOrWhiteSpace(oldValue) &&
                !string.IsNullOrWhiteSpace(newValue) &&
                oldValue != newValue)
            {
                await _firebase.RenameLessonField(subjectId, "Type", oldValue, newValue);
            }

            return RedirectToAction(nameof(Lessons), new { subjectId });
        }


        // =========================================================
        // DELETE LESSON
        // =========================================================

        [HttpPost]
        [ValidateAntiForgeryToken]
        public async Task<IActionResult> DeleteLesson(
            string subjectId,
            string lessonId)
        {
            if (string.IsNullOrWhiteSpace(subjectId) ||
                string.IsNullOrWhiteSpace(lessonId))
            {
                return NotFound();
            }

            await _firebase.DeleteLesson(subjectId, lessonId);

            return RedirectToAction(
                nameof(Lessons),
                new { subjectId = subjectId });
        }


        // =========================================================
        // HELPERS
        // =========================================================

        // Image lessons saved before multi-image support (or saved by another
        // app) only have a single URL, which may live in ExistingDetailUrl OR
        // in DetailText (the Firestore "Detail" field). Treat it as the first
        // image so it still shows up (and can be kept or removed) on edit.
        private static void EnsureImageUrls(IEnumerable<LessonViewModel> lessons)
        {
            foreach (var lesson in lessons)
            {
                if (lesson.LessonType != "Image")
                {
                    continue;
                }

                lesson.ExistingImageUrls ??= new List<string>();

                // Drop blank entries and duplicates that may come from Firestore.
                lesson.ExistingImageUrls = lesson.ExistingImageUrls
                    .Where(u => !string.IsNullOrWhiteSpace(u))
                    .Select(u => u.Trim())
                    .Distinct()
                    .ToList();

                if (lesson.ExistingImageUrls.Count > 0)
                {
                    continue;
                }

                var fallback = new[] { lesson.ExistingDetailUrl, lesson.DetailText }
                    .FirstOrDefault(u =>
                        !string.IsNullOrWhiteSpace(u) &&
                        u!.Trim().StartsWith("http", StringComparison.OrdinalIgnoreCase));

                if (fallback != null)
                {
                    lesson.ExistingImageUrls.Add(fallback.Trim());
                }
            }
        }

        private void PopulateExistingLists(List<LessonViewModel> lessons)
        {
            ViewBag.ExistingGenerations = lessons
                .Select(x => x.Generation)
                .Where(x => !string.IsNullOrWhiteSpace(x))
                .Select(x => x!.Trim())
                .Distinct()
                .OrderBy(x => x)
                .ToList();

            ViewBag.ExistingTypes = lessons
                .Select(x => x.Type)
                .Where(x => !string.IsNullOrWhiteSpace(x))
                .Select(x => x!.Trim())
                .Distinct()
                .OrderBy(x => x)
                .ToList();
        }


        // =========================================================
        // CLOUDINARY
        // =========================================================

        private async Task<string> UploadToCloudinary(
            IFormFile file,
            string lessonType)
        {
            var cloudName = _configuration["Cloudinary:CloudName"];
            var apiKey = _configuration["Cloudinary:ApiKey"];
            var apiSecret = _configuration["Cloudinary:ApiSecret"];

            if (string.IsNullOrWhiteSpace(cloudName) ||
                string.IsNullOrWhiteSpace(apiKey) ||
                string.IsNullOrWhiteSpace(apiSecret))
            {
                throw new Exception("Cloudinary configuration is missing.");
            }

            var account = new Account(cloudName, apiKey, apiSecret);
            var cloudinary = new Cloudinary(account);
            cloudinary.Api.Secure = true;

            using var stream = file.OpenReadStream();

            if (lessonType == "Image")
            {
                var uploadParams = new ImageUploadParams
                {
                    File = new FileDescription(file.FileName, stream)
                };

                var result = await cloudinary.UploadAsync(uploadParams);

                if (result.Error != null)
                {
                    throw new Exception(result.Error.Message);
                }

                return result.SecureUrl?.ToString() ?? "";
            }

            if (lessonType == "PDF")
            {
                var uploadParams = new RawUploadParams
                {
                    File = new FileDescription(file.FileName, stream),
                    PublicId = $"lesson_pdf_{DateTime.UtcNow.Ticks}.pdf"
                };

                var result = await cloudinary.UploadAsync(uploadParams, "raw");

                if (result.Error != null)
                {
                    throw new Exception(result.Error.Message);
                }

                var url = result.SecureUrl?.ToString() ?? "";

                if (!url.Contains("/raw/upload/"))
                {
                    throw new Exception(
                        "PDF was not uploaded as raw. URL: " + url);
                }

                return url;
            }

            return "";
        }
    }
}