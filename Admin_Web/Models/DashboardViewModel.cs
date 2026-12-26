namespace EduNestAdmin.Models
{
    public class DashboardViewModel
    {
        // Real platform KPIs
        public int TotalUsers { get; set; }
        public int SuspendedUsers { get; set; }
        public int TotalPosts { get; set; }
        public int TotalComments { get; set; }
        public int TotalLibraryCategories { get; set; }
        public int TotalLibraryItems { get; set; }
        public int PendingReports { get; set; }
        public int TotalReports { get; set; }
        public int OpenSupportTickets { get; set; }
        public int TotalFaqs { get; set; }

        // Super Admin only KPIs
        public bool IsSuperAdmin { get; set; }
        public int TotalAdmins { get; set; }
        public int ActiveAdmins { get; set; }
        public int SuperAdminCount { get; set; }
        public int RecentAuditCount { get; set; }

        // Real chart & list datasets
        public List<MonthlyUserData> UserGrowth { get; set; } = new();
        public List<DepartmentActivityItem> DepartmentActivity { get; set; } = new();
        public List<ReportRowViewModel> RecentReports { get; set; } = new();
        public List<SupportTicketViewModel> RecentTickets { get; set; } = new();
        public List<AuditLogViewModel> RecentActivity { get; set; } = new();

        public string AdminName { get; set; } = "Admin";
        public string AdminEmail { get; set; } = "";
        public string AdminRole { get; set; } = AdminRoles.Admin;
    }

    public class DepartmentActivityItem
    {
        public string Id { get; set; } = "";
        public string Name { get; set; } = "";
        public string Code { get; set; } = "";
        public int DocumentCount { get; set; }
        public int ProgressPercent { get; set; }
    }
}
