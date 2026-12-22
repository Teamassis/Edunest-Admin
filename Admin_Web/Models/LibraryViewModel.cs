using Microsoft.AspNetCore.Mvc.ModelBinding;
using System.ComponentModel.DataAnnotations;

namespace EduNestAdmin.Models
{
    public class LibraryViewModel
    {
        public string? Id { get; set; }

        [Required(ErrorMessage = "Please enter a department name.")]
        [Display(Name = "Department")]
        public string Category { get; set; } = "";

        [Display(Name = "Image URL")]
        public string? Image { get; set; }

        [BindNever]
        public string Department => Category;
    }
}