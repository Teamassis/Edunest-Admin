using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Mvc.ModelBinding;
using System.ComponentModel.DataAnnotations;

namespace EduNestAdmin.Models
{
    public class LessonViewModel
    {
        public string? Id { get; set; }

        [Display(Name = "Generation")]
        public string? Generation { get; set; }

        [Required(ErrorMessage = "Type is required.")]
        [Display(Name = "Document Type")]
        public string Type { get; set; } = "";

        [Required(ErrorMessage = "Lesson Type is required.")]
        [Display(Name = "Format")]
        public string LessonType { get; set; } = "PDF";

        [Display(Name = "Lesson Detail")]
        public string? DetailText { get; set; }

        public string? ExistingDetailUrl { get; set; }

        [Display(Name = "Upload File")]
        public IFormFile? UploadFile { get; set; }

        [Required(ErrorMessage = "Please enter a lesson title.")]
        public string? Title { get; set; }

        /// <summary>ឈ្មោះមុខវិជ្ជា (ឧ. SAD, Software Engineering) សម្រាប់បង្ហាញលើ Web & Flutter App។</summary>
        [Display(Name = "Subject Name")]
        public string? SubjectName { get; set; }

        /// <summary>ឈ្មោះដេប៉ាតឺម៉ង់ (IT, Account, Management, English, Law, General)។</summary>
        [Display(Name = "Department")]
        public string? Department { get; set; }

        [Display(Name = "Author / Group")]
        public string? Author { get; set; }

        public long? FileSizeBytes { get; set; }

        public DateTime? CreatedAt { get; set; }

        // ---------- Multiple images ----------

        [BindNever]
        public List<string> ExistingImageUrls { get; set; } = new();

        public List<IFormFile>? UploadImages { get; set; }

        public List<string>? RemoveImageUrls { get; set; }

        // ---------- Synced Aliases for Flutter App ----------

        [BindNever]
        public string DocType => Type;

        [BindNever]
        public string? AuthorOrGroup => Author;

        [BindNever]
        public string FileUrl => !string.IsNullOrWhiteSpace(ExistingDetailUrl)
            ? ExistingDetailUrl
            : (DetailText ?? "");

        [BindNever]
        public string FileSizeLabel
        {
            get
            {
                if (!FileSizeBytes.HasValue || FileSizeBytes.Value <= 0)
                    return "";

                if (FileSizeBytes.Value < 1024 * 1024)
                    return $"{Math.Max(1, FileSizeBytes.Value / 1024.0):0} KB";

                return $"{FileSizeBytes.Value / 1024.0 / 1024.0:0.0} MB";
            }
        }
    }
}