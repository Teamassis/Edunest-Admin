using Google.Cloud.Firestore;

namespace EduNestAdmin.Models
{
    public class SupportTicketViewModel
    {
        public string Id { get; set; } = "";
        public string TicketId { get; set; } = "";
        public string UserId { get; set; } = "";
        public string UserName { get; set; } = "";
        public string UserEmail { get; set; } = "";
        public string ProfileImageUrl { get; set; } = "";
        public string Subject { get; set; } = "";
        public string Category { get; set; } = "";
        public string Status { get; set; } = "open";
        public string Priority { get; set; } = "normal";
        public string LastMessage { get; set; } = "";
        public DateTime? CreatedAt { get; set; }
        public DateTime? UpdatedAt { get; set; }
        public bool UnreadByAdmin { get; set; }
        public string? AssignedAdminId { get; set; }
        public string? AssignedAdminName { get; set; }
    }

    public class SupportMessageViewModel
    {
        public string Id { get; set; } = "";
        public string SenderId { get; set; } = "";
        public string SenderRole { get; set; } = "user";
        public string Message { get; set; } = "";
        public List<string> ImageUrls { get; set; } = new();
        public DateTime? CreatedAt { get; set; }
        public bool Read { get; set; }
    }

    public class SupportDashboardViewModel
    {
        public int TotalTickets { get; set; }
        public int NewTickets { get; set; }
        public int OpenTickets { get; set; }
        public int InProgressTickets { get; set; }
        public int WaitingForUserTickets { get; set; }
        public int ResolvedTickets { get; set; }
        public List<SupportTicketViewModel> Tickets { get; set; } = new();
        public SupportTicketViewModel? SelectedTicket { get; set; }
        public List<SupportMessageViewModel> Messages { get; set; } = new();
        public List<SupportMessageViewModel> InternalNotes { get; set; } = new();
    }
}
