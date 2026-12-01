using Microsoft.AspNetCore.Http;
using System.ComponentModel.DataAnnotations;

namespace EduNestAdmin.Models
{
    public class LessonViewModel
    {
        public string? Id { get; set; }

        [Display(Name = "Generation")]
        public string? Generation { get; set; }

        [Required]
        [Display(Name = "Type")]
        public string Type { get; set; } = "";

        [Required]
        [Display(Name = "Lesson Type")]
        public string LessonType { get; set; } = "Image";

        [Display(Name = "Lesson Detail")]
        public string? DetailText { get; set; }

        public string? ExistingDetailUrl { get; set; }

        [Display(Name = "Upload File")]
        public IFormFile? UploadFile { get; set; }

        [Required(ErrorMessage = "Please enter a lesson title.")]
        public string? Title { get; set; }

        // =========================================================
        // NEW (added for the redesigned Library page)
        // =========================================================

        /// <summary>Optional. Shown as "Author / Contributor: ..." on the library card.</summary>
        [Display(Name = "Author / Contributor")]
        public string? Author { get; set; }

        /// <summary>Size of the uploaded file in bytes, captured automatically on upload.</summary>
        public long? FileSizeBytes { get; set; }

        /// <summary>When the lesson/document was first created (read back from Firestore).</summary>
        public DateTime? CreatedAt { get; set; }

        /// <summary>Human-readable size, e.g. "18.4 MB". Empty string if unknown.</summary>
        public string FileSizeLabel =>
            FileSizeBytes.HasValue && FileSizeBytes.Value > 0
                ? $"{FileSizeBytes.Value / 1024.0 / 1024.0:0.0} MB"
                : "";
    }
}
