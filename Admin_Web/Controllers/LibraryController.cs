using CloudinaryDotNet;
using CloudinaryDotNet.Actions;
using EduNestAdmin.Models;
using EduNestAdmin.Services;
using Microsoft.AspNetCore.Mvc;

namespace EduNestAdmin.Controllers
{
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

            // NEW: needed so the Lessons view can render the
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

            bool isFileType =
                model.LessonType == "Image" ||
                model.LessonType == "PDF";

            bool canKeepExistingFile =
                existing != null &&
                existing.LessonType == model.LessonType &&
                !string.IsNullOrWhiteSpace(existing.ExistingDetailUrl);

            model.ExistingDetailUrl =
                canKeepExistingFile ? existing!.ExistingDetailUrl : "";

            // NEW: carry over the previous file size when keeping the
            // existing file (so "18.4 MB" doesn't disappear on edit).
            if (canKeepExistingFile)
            {
                model.FileSizeBytes = existing!.FileSizeBytes;
            }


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

            if (isFileType &&
                model.UploadFile == null &&
                !canKeepExistingFile)
            {
                ModelState.AddModelError(
                    nameof(model.UploadFile),
                    $"Please upload a {model.LessonType} file.");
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
            else if (isFileType)
            {
                if (model.UploadFile != null)
                {
                    try
                    {
                        finalDetail = await UploadToCloudinary(
                            model.UploadFile,
                            model.LessonType);

                        // NEW: capture the real file size of the
                        // upload just made.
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