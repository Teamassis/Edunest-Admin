using System.ComponentModel.DataAnnotations;

namespace EduNestAdmin.Models
{
    public class NotificationComposeViewModel
    {
        [Required(ErrorMessage = "Title is required.")]
        [StringLength(120, ErrorMessage = "Title cannot exceed 120 characters.")]
        public string Title { get; set; } = "";

        [Required(ErrorMessage = "Message is required.")]
        [StringLength(1000, ErrorMessage = "Message cannot exceed 1000 characters.")]
        public string Message { get; set; } = "";

        [Required]
        public string RecipientMode { get; set; } = "all"; // "all" | "selected"

        public List<string> SelectedUserIds { get; set; } = new();

        public string NotificationType { get; set; } = "announcement"; // announcement | reminder | warning | info
    }

    public class NotificationHistoryGroup
    {
        public string Title { get; set; } = "";
        public string Message { get; set; } = "";
        public string Type { get; set; } = "announcement";
        public string SenderId { get; set; } = "";
        public int RecipientCount { get; set; }
        public int ReadCount { get; set; }
        public DateTime? SentAt { get; set; }
    }

    public class NotificationsPageViewModel
    {
        public NotificationComposeViewModel Compose { get; set; } = new();
        public List<UserViewModel> Students { get; set; } = new();
        public List<NotificationHistoryGroup> History { get; set; } = new();
        public int TotalSentCount { get; set; }
        public string SenderLabel { get; set; } = "EduNest Admin";
    }
}
