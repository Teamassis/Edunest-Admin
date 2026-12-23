using CloudinaryDotNet;
using CloudinaryDotNet.Actions;
using EduNestAdmin.Models;
using EduNestAdmin.Services;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using System.Text.RegularExpressions;

namespace EduNestAdmin.Controllers
{
    [Authorize(Roles = "admin,super_admin")]
    public class LibraryController : Controller
    {
        private readonly FirebaseService _firebase;
        private readonly IConfiguration _configuration;

        private const long MaxPdfBytes = 50L * 1024 * 1024;   // 50 MB
        private const long MaxImageBytes = 10L * 1024 * 1024; // 10 MB

        private static readonly HashSet<string> AllowedImageExtensions = new(StringComparer.OrdinalIgnoreCase)
        {
            ".jpg", ".jpeg", ".png", ".webp", ".gif"
        };

        public LibraryController(
            FirebaseService firebase,
            IConfiguration configuration)
        {
            _firebase = firebase;
            _configuration = configuration;
        }

        // =========================================================
        // SUBJECT / DEPARTMENTS (Dynamic)
        // =========================================================

        [HttpGet]
        public async Task<IActionResult> Index()
        {
            var libraries = (await _firebase.GetLibraries())
                .OrderBy(l => l.Category, StringComparer.OrdinalIgnoreCase)
                .ToList();

            var statsList = await Task.WhenAll(
                libraries.Select(async l =>
                {
                    var id = l.Id ?? "";
                    var lessons = string.IsNullOrWhiteSpace(id)
                        ? new List<LessonViewModel>()
                        : await _firebase.GetLessons(id);

                    int docCount = lessons.Count;
                    int subjectCount = lessons
                        .Select(x => x.SubjectName?.Trim())
                        .Where(x => !string.IsNullOrWhiteSpace(x))
                        .Distinct(StringComparer.OrdinalIgnoreCase)
                        .Count();

                    long bytes = lessons.Sum(x => x.FileSizeBytes ?? 0);
                    DateTime? latest = lessons
                        .Where(x => x.CreatedAt.HasValue)
                        .Select(x => x.CreatedAt!.Value)
                        .DefaultIfEmpty()
                        .Max();

                    if (latest == DateTime.MinValue) latest = null;

                    return (Id: id, DocCount: docCount, SubjectCount: subjectCount, Bytes: bytes, Latest: latest);
                }));

            string FormatBytes(long bytes)
            {
                if (bytes <= 0) return "0 MB";
                if (bytes < 1024 * 1024) return $"{Math.Max(1, bytes / 1024.0):0} KB";
                if (bytes < 1024L * 1024 * 1024) return $"{bytes / 1024.0 / 1024.0:0.0} MB";
                return $"{bytes / 1024.0 / 1024.0 / 1024.0:0.00} GB";
            }

            ViewBag.LessonCounts = statsList.ToDictionary(x => x.Id, x => x.DocCount);
            ViewBag.SubjectCounts = statsList.ToDictionary(x => x.Id, x => x.SubjectCount);
            ViewBag.StorageLabels = statsList.ToDictionary(x => x.Id, x => FormatBytes(x.Bytes));
            ViewBag.LatestDates = statsList.ToDictionary(x => x.Id, x => x.Latest);

            ViewBag.ActiveCount = statsList.Count(x => x.DocCount > 0);
            ViewBag.TotalStorageLabel = FormatBytes(statsList.Sum(x => x.Bytes));

            ViewBag.FirstLibraryId = libraries
                .FirstOrDefault(l => !string.IsNullOrWhiteSpace(l.Id) && statsList.Any(s => s.Id == l.Id && s.DocCount > 0))?.Id
                ?? libraries.FirstOrDefault()?.Id;

            return View(libraries);
        }

        [HttpGet]
        public IActionResult Create()
        {
            return View(new LibraryViewModel());
        }

        [HttpPost]
        [ValidateAntiForgeryToken]
        public async Task<IActionResult> Create(LibraryViewModel model)
        {
            model.Category = model.Category?.Trim() ?? "";
            model.Image = model.Image?.Trim() ?? "";

            if (string.IsNullOrWhiteSpace(model.Category) && HasNoError(nameof(model.Category)))
            {
                ModelState.AddModelError(nameof(model.Category), "Please enter a department name.");
            }

            if (!ModelState.IsValid)
            {
                return View(model);
            }

            await _firebase.CreateLibrary(model);
            TempData["SuccessMessage"] = $"Department \"{model.Category}\" created.";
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
            if (string.IsNullOrWhiteSpace(model.Id))
            {
                return NotFound();
            }

            model.Category = model.Category?.Trim() ?? "";
            model.Image = model.Image?.Trim() ?? "";

            if (string.IsNullOrWhiteSpace(model.Category) && HasNoError(nameof(model.Category)))
            {
                ModelState.AddModelError(nameof(model.Category), "Please enter a department name.");
            }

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
            TempData["SuccessMessage"] = $"Department \"{model.Category}\" updated.";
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

            var existing = await _firebase.GetLibrary(id);
            if (existing == null)
            {
                return NotFound();
            }

            await _firebase.DeleteLibrary(id);
            TempData["SuccessMessage"] = $"Department \"{existing.Category}\" deleted.";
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
            await PopulateDynamicListsAsync(lessons);
            NormalizeLessonMetadata(lessons, subject);

            var allLibraries = (await _firebase.GetLibraries())
                .OrderBy(l => l.Category, StringComparer.OrdinalIgnoreCase)
                .ToList();

            var countTasks = allLibraries.Select(async l =>
            {
                if (l.Id == subjectId)
                    return (Id: l.Id ?? "", Count: lessons.Count);

                int cnt = string.IsNullOrWhiteSpace(l.Id)
                    ? 0
                    : (await _firebase.GetLessons(l.Id)).Count;

                return (Id: l.Id ?? "", Count: cnt);
            });
            var countResults = await Task.WhenAll(countTasks);
            ViewBag.LibraryCounts = countResults.ToDictionary(x => x.Id, x => x.Count);

            ViewBag.SubjectId = subjectId;
            ViewBag.CategoryName = subject.Category;
            ViewBag.AllLibraries = allLibraries;

            var ordered = lessons
                .OrderByDescending(x => x.CreatedAt ?? DateTime.MinValue)
                .ThenBy(x => x.Title, StringComparer.OrdinalIgnoreCase)
                .ToList();

            return View(ordered);
        }

        // =========================================================
        // CREATE / EDIT LESSON
        // =========================================================

        [HttpGet]
        public async Task<IActionResult> CreateLesson(string subjectId, string? id)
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
            await PopulateDynamicListsAsync(lessons);
            NormalizeLessonMetadata(lessons, subject);

            if (string.IsNullOrWhiteSpace(id))
            {
                var managedTypes = ViewBag.ManagedTypes as List<string> ?? new List<string>();
                return View("CreateLesson", new LessonViewModel
                {
                    Department = subject.Category,
                    Generation = "All Generations",
                    Type = managedTypes.FirstOrDefault() ?? "",
                    LessonType = "PDF"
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
            await PopulateDynamicListsAsync(lessons);
            NormalizeLessonMetadata(lessons, subject);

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

            model.Title = model.Title?.Trim() ?? "";
            model.SubjectName = model.SubjectName?.Trim() ?? "";
            model.Department = string.IsNullOrWhiteSpace(model.Department)
                ? subject.Category
                : model.Department.Trim();
            model.Generation = string.IsNullOrWhiteSpace(model.Generation)
                ? "All Generations"
                : model.Generation.Trim();
            model.Type = model.Type?.Trim() ?? "";
            model.LessonType = model.LessonType?.Trim() ?? "";
            model.Author = model.Author?.Trim() ?? "";
            model.DetailText = model.DetailText?.Trim();

            bool isImage = string.Equals(model.LessonType, "Image", StringComparison.OrdinalIgnoreCase);
            bool isPdf = string.Equals(model.LessonType, "PDF", StringComparison.OrdinalIgnoreCase);
            bool isText = string.Equals(model.LessonType, "Text", StringComparison.OrdinalIgnoreCase);

            bool canKeepExistingFile =
                isPdf &&
                existing != null &&
                string.Equals(existing.LessonType, "PDF", StringComparison.OrdinalIgnoreCase) &&
                !string.IsNullOrWhiteSpace(existing.ExistingDetailUrl);

            model.ExistingDetailUrl = canKeepExistingFile ? existing!.ExistingDetailUrl : "";
            if (canKeepExistingFile)
            {
                model.FileSizeBytes = existing!.FileSizeBytes;
            }

            model.ExistingImageUrls = isImage && existing != null
                ? new List<string>(existing.ExistingImageUrls)
                : new List<string>();

            var keptImageUrls = new List<string>();
            if (isImage && existing != null &&
                string.Equals(existing.LessonType, "Image", StringComparison.OrdinalIgnoreCase))
            {
                var removed = new HashSet<string>(model.RemoveImageUrls ?? new List<string>());
                keptImageUrls = existing.ExistingImageUrls
                    .Where(u => !removed.Contains(u))
                    .ToList();
            }

            var newImages = (model.UploadImages ?? new List<IFormFile>())
                .Where(f => f != null)
                .ToList();

            // Validation
            if (string.IsNullOrWhiteSpace(model.Title) && HasNoError(nameof(model.Title)))
            {
                ModelState.AddModelError(nameof(model.Title), "Please enter a lesson title.");
            }

            if (string.IsNullOrWhiteSpace(model.Type) && HasNoError(nameof(model.Type)))
            {
                ModelState.AddModelError(nameof(model.Type), "Type is required.");
            }

            if (!isPdf && !isImage && !isText && HasNoError(nameof(model.LessonType)))
            {
                ModelState.AddModelError(nameof(model.LessonType), "Format must be PDF, Image, or Text.");
            }

            if (isText && string.IsNullOrWhiteSpace(model.DetailText))
            {
                ModelState.AddModelError(nameof(model.DetailText), "Please enter lesson text.");
            }

            if (isPdf)
            {
                if (model.UploadFile == null && !canKeepExistingFile)
                {
                    ModelState.AddModelError(nameof(model.UploadFile), "Please upload a PDF file.");
                }
                else if (model.UploadFile != null)
                {
                    if (model.UploadFile.Length <= 0)
                    {
                        ModelState.AddModelError(nameof(model.UploadFile), "Uploaded PDF file is empty (0 bytes).");
                    }
                    else if (model.UploadFile.Length > MaxPdfBytes)
                    {
                        ModelState.AddModelError(nameof(model.UploadFile), "PDF file exceeds the 50 MB limit.");
                    }
                    else if (!Path.GetExtension(model.UploadFile.FileName ?? "")
                        .Equals(".pdf", StringComparison.OrdinalIgnoreCase))
                    {
                        ModelState.AddModelError(nameof(model.UploadFile), "Only .pdf files are allowed.");
                    }
                }
            }

            if (isImage)
            {
                if (newImages.Any(f => f.Length <= 0))
                {
                    ModelState.AddModelError(nameof(model.UploadImages), "One or more selected image files are empty.");
                }
                else if (newImages.Any(f => f.Length > MaxImageBytes))
                {
                    ModelState.AddModelError(nameof(model.UploadImages), "Each image must be 10 MB or smaller.");
                }
                else if (newImages.Any(f =>
                    !f.ContentType.StartsWith("image/", StringComparison.OrdinalIgnoreCase) ||
                    !AllowedImageExtensions.Contains(Path.GetExtension(f.FileName ?? ""))))
                {
                    ModelState.AddModelError(nameof(model.UploadImages), "Only JPG, PNG, WEBP, or GIF image files are allowed.");
                }

                if (keptImageUrls.Count == 0 && newImages.Count == 0 && HasNoError(nameof(model.UploadImages)))
                {
                    ModelState.AddModelError(nameof(model.UploadImages), "Please upload at least one image.");
                }
            }

            if (!ModelState.IsValid)
            {
                return View(viewName, model);
            }

            // Build Detail & Upload to Cloudinary
            string finalDetail = "";

            if (isText)
            {
                finalDetail = model.DetailText ?? "";
                model.ExistingImageUrls = new List<string>();
                model.FileSizeBytes = null;
            }
            else if (isPdf)
            {
                model.ExistingImageUrls = new List<string>();

                if (model.UploadFile != null)
                {
                    try
                    {
                        var cloudinary = CreateCloudinaryClient();
                        finalDetail = await UploadToCloudinary(cloudinary, model.UploadFile, "PDF");
                        model.FileSizeBytes = model.UploadFile.Length;
                    }
                    catch (Exception ex)
                    {
                        ModelState.AddModelError(string.Empty, "Upload failed: " + ex.Message);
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

                if (newImages.Count > 0)
                {
                    try
                    {
                        var cloudinary = CreateCloudinaryClient();
                        foreach (var image in newImages)
                        {
                            var url = await UploadToCloudinary(cloudinary, image, "Image");
                            if (!string.IsNullOrWhiteSpace(url))
                            {
                                finalImageUrls.Add(url);
                            }
                        }
                    }
                    catch (Exception ex)
                    {
                        ModelState.AddModelError(string.Empty, "Upload failed: " + ex.Message);
                        return View(viewName, model);
                    }
                }

                model.ExistingImageUrls = finalImageUrls;

                long newBytes = newImages.Sum(f => f.Length);
                if (keptImageUrls.Count == 0)
                {
                    model.FileSizeBytes = newBytes;
                }
                else if (newBytes > 0)
                {
                    model.FileSizeBytes = (existing?.FileSizeBytes ?? 0) + newBytes;
                }
                else
                {
                    model.FileSizeBytes = existing?.FileSizeBytes;
                }

                finalDetail = finalImageUrls.FirstOrDefault() ?? "";
            }

            model.DetailText = finalDetail;
            model.ExistingDetailUrl = finalDetail;

            if (isNewLesson)
            {
                model.CreatedAt ??= DateTime.UtcNow;
                await _firebase.CreateLesson(subjectId, model);
                TempData["SuccessMessage"] = $"\"{model.Title}\" added successfully.";
            }
            else
            {
                model.CreatedAt ??= existing?.CreatedAt;
                await _firebase.UpdateLesson(subjectId, model);
                TempData["SuccessMessage"] = $"\"{model.Title}\" updated successfully.";
            }

            await _firebase.EnsureLibrarySettingValuesAsync(model.Generation, model.Type);

            return RedirectToAction(nameof(Lessons), new { subjectId });
        }

        // =========================================================
        // DYNAMIC MANAGE: ADD / RENAME / DELETE GENERATIONS & TYPES
        // =========================================================

        [HttpPost]
        [ValidateAntiForgeryToken]
        public async Task<IActionResult> AddGeneration(string subjectId, string newValue)
        {
            if (string.IsNullOrWhiteSpace(subjectId)) return NotFound();

            newValue = newValue?.Trim() ?? "";
            if (!string.IsNullOrWhiteSpace(newValue))
            {
                await _firebase.AddLibrarySettingItemAsync("generations", newValue);
                TempData["SuccessMessage"] = $"Generation \"{newValue}\" added.";
            }
            else
            {
                TempData["ErrorMessage"] = "Please enter a generation name.";
            }

            return RedirectToAction(nameof(Lessons), new { subjectId });
        }

        [HttpPost]
        [ValidateAntiForgeryToken]
        public async Task<IActionResult> RenameGeneration(string subjectId, string oldValue, string newValue)
        {
            if (string.IsNullOrWhiteSpace(subjectId)) return NotFound();

            oldValue = oldValue?.Trim() ?? "";
            newValue = newValue?.Trim() ?? "";

            if (!string.IsNullOrWhiteSpace(oldValue) &&
                !string.IsNullOrWhiteSpace(newValue) &&
                oldValue != newValue)
            {
                await _firebase.RenameLibrarySettingItemAsync("generations", oldValue, newValue);
                TempData["SuccessMessage"] = $"Renamed generation \"{oldValue}\" to \"{newValue}\".";
            }
            else
            {
                TempData["ErrorMessage"] = "Please enter a different generation name.";
            }

            return RedirectToAction(nameof(Lessons), new { subjectId });
        }

        [HttpPost]
        [ValidateAntiForgeryToken]
        public async Task<IActionResult> DeleteGeneration(string subjectId, string value)
        {
            if (string.IsNullOrWhiteSpace(subjectId)) return NotFound();

            value = value?.Trim() ?? "";
            if (!string.IsNullOrWhiteSpace(value))
            {
                await _firebase.DeleteLibrarySettingItemAsync("generations", value);
                TempData["SuccessMessage"] = $"Generation \"{value}\" removed from options.";
            }

            return RedirectToAction(nameof(Lessons), new { subjectId });
        }

        [HttpPost]
        [ValidateAntiForgeryToken]
        public async Task<IActionResult> AddType(string subjectId, string newValue)
        {
            if (string.IsNullOrWhiteSpace(subjectId)) return NotFound();

            newValue = newValue?.Trim() ?? "";
            if (!string.IsNullOrWhiteSpace(newValue))
            {
                await _firebase.AddLibrarySettingItemAsync("docTypes", newValue);
                TempData["SuccessMessage"] = $"Document type \"{newValue}\" added.";
            }
            else
            {
                TempData["ErrorMessage"] = "Please enter a document type name.";
            }

            return RedirectToAction(nameof(Lessons), new { subjectId });
        }

        [HttpPost]
        [ValidateAntiForgeryToken]
        public async Task<IActionResult> RenameType(string subjectId, string oldValue, string newValue)
        {
            if (string.IsNullOrWhiteSpace(subjectId)) return NotFound();

            oldValue = oldValue?.Trim() ?? "";
            newValue = newValue?.Trim() ?? "";

            if (!string.IsNullOrWhiteSpace(oldValue) &&
                !string.IsNullOrWhiteSpace(newValue) &&
                oldValue != newValue)
            {
                await _firebase.RenameLibrarySettingItemAsync("docTypes", oldValue, newValue);
                TempData["SuccessMessage"] = $"Renamed document type \"{oldValue}\" to \"{newValue}\".";
            }
            else
            {
                TempData["ErrorMessage"] = "Please enter a different document type name.";
            }

            return RedirectToAction(nameof(Lessons), new { subjectId });
        }

        [HttpPost]
        [ValidateAntiForgeryToken]
        public async Task<IActionResult> DeleteType(string subjectId, string value)
        {
            if (string.IsNullOrWhiteSpace(subjectId)) return NotFound();

            value = value?.Trim() ?? "";
            if (!string.IsNullOrWhiteSpace(value))
            {
                await _firebase.DeleteLibrarySettingItemAsync("docTypes", value);
                TempData["SuccessMessage"] = $"Document type \"{value}\" removed from options.";
            }

            return RedirectToAction(nameof(Lessons), new { subjectId });
        }

        // =========================================================
        // DELETE LESSON
        // =========================================================

        [HttpPost]
        [ValidateAntiForgeryToken]
        public async Task<IActionResult> DeleteLesson(string subjectId, string lessonId)
        {
            if (string.IsNullOrWhiteSpace(subjectId) || string.IsNullOrWhiteSpace(lessonId))
            {
                return NotFound();
            }

            await _firebase.DeleteLesson(subjectId, lessonId);
            TempData["SuccessMessage"] = "Document deleted successfully.";

            return RedirectToAction(nameof(Lessons), new { subjectId });
        }

        // =========================================================
        // HELPERS
        // =========================================================

        private bool HasNoError(string key) =>
            !ModelState.TryGetValue(key, out var entry) || entry.Errors.Count == 0;

        private static List<string> MergeDistinct(IEnumerable<string> primary, IEnumerable<string?> secondary)
        {
            var seen = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            var result = new List<string>();

            foreach (var item in primary.Concat(secondary))
            {
                var clean = item?.Trim();
                if (!string.IsNullOrWhiteSpace(clean) && seen.Add(clean))
                {
                    result.Add(clean);
                }
            }

            return result;
        }

        private static void NormalizeLessonMetadata(
            IEnumerable<LessonViewModel> lessons,
            LibraryViewModel subject)
        {
            foreach (var lesson in lessons)
            {
                if (string.IsNullOrWhiteSpace(lesson.Department))
                {
                    lesson.Department = subject.Category;
                }

                if (string.IsNullOrWhiteSpace(lesson.Generation))
                {
                    lesson.Generation = "All Generations";
                }
            }
        }

        private static void EnsureImageUrls(IEnumerable<LessonViewModel> lessons)
        {
            foreach (var lesson in lessons)
            {
                if (!string.Equals(lesson.LessonType, "Image", StringComparison.OrdinalIgnoreCase))
                {
                    continue;
                }

                lesson.ExistingImageUrls ??= new List<string>();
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

        private async Task PopulateDynamicListsAsync(List<LessonViewModel> lessons)
        {
            var (settingGens, settingTypes) = await _firebase.GetLibrarySettingsAsync();

            ViewBag.ManagedGenerations = settingGens;
            ViewBag.ManagedTypes = settingTypes;

            ViewBag.ExistingGenerations = MergeDistinct(
                new[] { "All Generations" }.Concat(settingGens),
                lessons.Select(x => x.Generation));

            ViewBag.ExistingTypes = MergeDistinct(
                settingTypes,
                lessons.Select(x => x.Type));

            ViewBag.ExistingSubjects = lessons
                .Select(x => x.SubjectName?.Trim())
                .Where(x => !string.IsNullOrWhiteSpace(x))
                .Distinct(StringComparer.OrdinalIgnoreCase)
                .OrderBy(x => x)
                .ToList();
        }

        // =========================================================
        // CLOUDINARY
        // =========================================================

        private Cloudinary CreateCloudinaryClient()
        {
            var cloudName = _configuration["Cloudinary:CloudName"];
            var apiKey = _configuration["Cloudinary:ApiKey"];
            var apiSecret = _configuration["Cloudinary:ApiSecret"];

            if (string.IsNullOrWhiteSpace(cloudName) ||
                string.IsNullOrWhiteSpace(apiKey) ||
                string.IsNullOrWhiteSpace(apiSecret))
            {
                throw new InvalidOperationException("Cloudinary configuration is missing.");
            }

            var cloudinary = new Cloudinary(new Account(cloudName, apiKey, apiSecret));
            cloudinary.Api.Secure = true;
            return cloudinary;
        }

        private static async Task<string> UploadToCloudinary(
            Cloudinary cloudinary,
            IFormFile file,
            string lessonType)
        {
            using var stream = file.OpenReadStream();

            if (lessonType == "Image")
            {
                var uploadParams = new ImageUploadParams
                {
                    File = new FileDescription(file.FileName, stream),
                    Folder = "edunest/library/images"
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
                var rawName = Path.GetFileNameWithoutExtension(file.FileName ?? "document");
                var safeName = Regex.Replace(rawName, @"[^a-zA-Z0-9_-]", "_").Trim('_');
                if (string.IsNullOrWhiteSpace(safeName))
                {
                    safeName = "document";
                }
                if (safeName.Length > 40)
                {
                    safeName = safeName[..40];
                }

                var uniqueSuffix = $"{DateTime.UtcNow:yyyyMMddHHmmss}_{Guid.NewGuid().ToString("N")[..8]}";

                var uploadParams = new RawUploadParams
                {
                    File = new FileDescription(file.FileName, stream),
                    Folder = "edunest/library/pdfs",
                    PublicId = $"{safeName}_{uniqueSuffix}.pdf"
                };

                var result = await cloudinary.UploadAsync(uploadParams, "raw");
                if (result.Error != null)
                {
                    throw new Exception(result.Error.Message);
                }

                var url = result.SecureUrl?.ToString() ?? "";
                if (!url.Contains("/raw/upload/", StringComparison.OrdinalIgnoreCase))
                {
                    throw new Exception("PDF was not uploaded as raw. URL: " + url);
                }

                return url;
            }

            return "";
        }
    }
}