namespace EduNestAdmin.Models
{
    public class ChatSeries
    {
        public List<string> Labels { get; set; } = new();
        public List<int> Values { get; set; } = new();
    }

    public class ChatCharts
    {
        // "Hour" when the period is Today, otherwise "Day".
        public string DayLabel { get; set; } = "Day";

        public ChatSeries MessagesDay { get; set; } = new();
        public ChatSeries MessagesWeek { get; set; } = new();
        public ChatSeries MessagesMonth { get; set; } = new();

        public ChatSeries RoomsCreated { get; set; } = new();
        public ChatSeries ActiveRooms { get; set; } = new();
    }

    // One chat room. Counts and dates only, never message content.
    public class ChatRoomRow
    {
        public string Id { get; set; } = "";
        public string Type { get; set; } = "Private";   // Private | Group
        public int ParticipantCount { get; set; }
        public int TotalMessages { get; set; }
        public int MessagesInPeriod { get; set; }
        public DateTime? FirstMessageUtc { get; set; }
        public DateTime? LastActivityUtc { get; set; }
        public bool IsActive { get; set; }
    }

    public class ChatViewModel
    {
        // today | 7d | 30d | all
        public string Period { get; set; } = "30d";

        // overview | rooms (which tab is shown when the page loads)
        public string Tab { get; set; } = "overview";

        // ----- cards -----
        public int TotalRooms { get; set; }
        public int PrivateRooms { get; set; }
        public int GroupRooms { get; set; }
        public int ActiveRooms { get; set; }
        public int TotalMessages { get; set; }
        public int TotalUsers { get; set; }
        public int ActiveDays { get; set; } = 30;
        public int UnknownTimeMessages { get; set; }
        public int SystemMessages { get; set; }

        // ----- charts -----
        public ChatCharts Charts { get; set; } = new();

        // ----- most active rooms (selected period) -----
        public List<ChatRoomRow> MostActive { get; set; } = new();

        // ----- room overview table -----
        public List<ChatRoomRow> Rooms { get; set; } = new();
        public string? Search { get; set; }
        public string Type { get; set; } = "all";       // all | private | group
        public string Status { get; set; } = "all";     // all | active | inactive
        public string Sort { get; set; } = "last_desc";
        public int Page { get; set; } = 1;
        public int PageSize { get; set; } = 10;
        public int TotalItems { get; set; }
        public int TotalPages { get; set; } = 1;

        public DateTime LoadedAtUtc { get; set; } = DateTime.UtcNow;
        public string? Error { get; set; }
    }
}