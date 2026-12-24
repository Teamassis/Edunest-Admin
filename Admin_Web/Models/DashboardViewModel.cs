namespace EduNestAdmin.Models
{
    public class DashboardViewModel
    {
        // ---------- ព័ត៌មានទូទៅ & KPI ខាងលើ ----------
        public int TotalUsers { get; set; }
        public int ActiveUsers { get; set; }
        public double ActiveUsersGrowthPercent { get; set; }

        public int TotalPosts { get; set; }
        public int TotalComments { get; set; }

        // Library Files
        public int TotalLibraryItems { get; set; }
        public int DepartmentsTracked { get; set; }
        public int ActiveDepartmentsCount { get; set; }

        // Open Reports
        public int TotalReports { get; set; }
        public int ActiveReportsInQueue { get; set; }
        public int ReportCasesCount { get; set; }
        public int FrequentAccountsCount { get; set; }
        public int ReportThreshold { get; set; } = 2;

        // To-Do Adoption & Respect Rate
        public int TodoAdoptionPercent { get; set; }
        public int TodoActiveUsers { get; set; }
        public int ScheduleRespectRatePercent { get; set; }
        public int ScheduleCompliantUsersCount { get; set; }
        public int AtRiskUsersCount { get; set; }
        public int RegularUsersCount { get; set; }
        public int OccasionalUsersCount { get; set; }
        public int TotalTodoTasksCount { get; set; }
        public int CompletedTodoTasksCount { get; set; }

        // System Status
        public double SystemUptimePercent { get; set; } = 99.9;
        public DateTime LastSyncUtc { get; set; } = DateTime.UtcNow;

        // ---------- Report from User Preview ----------
        public DashboardReportPreview? LatestReportCase { get; set; }

        // ---------- User Support Snapshot ----------
        public int SupportTotalTickets { get; set; }
        public int SupportOpenTickets { get; set; }
        public int SupportResolvedTickets { get; set; }
        public DashboardSupportPreview? LatestSupportTicket { get; set; }

        // ---------- Chat Management (Mon–Sun) ----------
        public int ChatActiveRooms { get; set; } = 4;
        public int ChatPrivateUsers { get; set; }
        public int ChatPrivateMessages7d { get; set; }
        public int ChatGroupUsers { get; set; }
        public int ChatGroupMessages7d { get; set; }
        public int ChatWeeklyTotalMessages => ChatPrivateMessages7d + ChatGroupMessages7d;
        public string ChatPeakDayLabel { get; set; } = "Thu";
        public int ChatPeakDayMessages { get; set; }
        public List<ChatDayMetric> ChatWeeklySeries { get; set; } = new();

        // ---------- Library Insights ----------
        public List<DepartmentActivityItem> DepartmentActivity { get; set; } = new();

        // ---------- To-Do Usage & Compliance Preview ----------
        public List<DashboardTodoUserRow> TodoUserRows { get; set; } = new();

        // ---------- Storage & Admin Info ----------
        public double StorageUsedGb { get; set; }
        public double StorageTotalGb { get; set; } = 100;
        public string AdminName { get; set; } = "Admin";
        public string AdminEmail { get; set; } = "";
    }

    public class DepartmentActivityItem
    {
        public string Name { get; set; } = "";
        public string Code { get; set; } = "";
        public int DocumentCount { get; set; }
        public int SharePercent { get; set; }
        public int ProgressPercent { get; set; }
    }

    public class DashboardReportPreview
    {
        public string Status { get; set; } = "open";
        public string TargetType { get; set; } = "POST";
        public string TargetId { get; set; } = "";
        public string PrimaryReason { get; set; } = "Other";
        public int TotalReportsForTarget { get; set; }
        public int ActiveReportsForTarget { get; set; }
        public string MaskedUid { get; set; } = "";
        public string AccountStatus { get; set; } = "active";
    }

    public class DashboardSupportPreview
    {
        public string TicketId { get; set; } = "";
        public string Subject { get; set; } = "";
        public string Status { get; set; } = "Open";
        public string UserName { get; set; } = "";
        public string Category { get; set; } = "";
        public string SummaryNote { get; set; } = "";
    }

    public class ChatDayMetric
    {
        public string DayShort { get; set; } = "";
        public string DayKhmer { get; set; } = "";
        public int PrivateMsgs { get; set; }
        public int GroupMsgs { get; set; }
        public int TotalMsgs => PrivateMsgs + GroupMsgs;
    }

    public class DashboardTodoUserRow
    {
        public string MaskedName { get; set; } = "";
        public int StreakDays { get; set; }
        public int? RespectPercent { get; set; }
        public int DoneCount { get; set; }
    }
}