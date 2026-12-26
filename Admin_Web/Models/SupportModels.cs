namespace EduNestAdmin.Models
{
    public class SupportMessageViewModel
    {
        public string Id { get; set; } = "";
        public string SenderId { get; set; } = "";
        public string SenderName { get; set; } = "";
        public string SenderRole { get; set; } = "student"; // "student" | "admin"
        public string Body { get; set; } = "";
        public DateTime? CreatedAt { get; set; }
    }

    public class SupportTicketViewModel
    {
        public string Id { get; set; } = "";
        public string StudentUid { get; set; } = "";
        public string StudentName { get; set; } = "";
        public string StudentEmail { get; set; } = "";
        public string Subject { get; set; } = "";
        public string Category { get; set; } = "General";
        public string Status { get; set; } = "open"; // open | in_progress | resolved | closed
        public string Priority { get; set; } = "normal"; // low | normal | high | urgent
        public string LastMessagePreview { get; set; } = "";
        public DateTime? CreatedAt { get; set; }
        public DateTime? UpdatedAt { get; set; }
        public string? AssignedAdminName { get; set; }
        public List<SupportMessageViewModel> Messages { get; set; } = new();
    }

    public class SupportIndexViewModel
    {
        public List<SupportTicketViewModel> Tickets { get; set; } = new();
        public string StatusFilter { get; set; } = "";
        public string PriorityFilter { get; set; } = "";
        public string Search { get; set; } = "";
        public int OpenCount { get; set; }
        public int InProgressCount { get; set; }
        public int ResolvedCount { get; set; }
        public int UrgentCount { get; set; }
    }

    public class ChatViewModel
    {
        public int TotalConversations { get; set; }
        public int GroupChats { get; set; }
        public int DirectChats { get; set; }
        public int ChatsActiveLast7Days { get; set; }
        public int ChatReportsCount { get; set; }
    }
}
