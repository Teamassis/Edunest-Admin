using System.ComponentModel.DataAnnotations;

namespace EduNestAdmin.Models
{
    public class LibraryViewModel
    {
        public string Id { get; set; } = "";

        [Required]
        public string Category { get; set; } = "";

        public string Image { get; set; } = "";
    }
}