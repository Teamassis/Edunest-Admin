namespace EduNestAdmin.Models
{
    public class DashboardViewModel
    {
        // ---------- Your existing fields (kept as-is) ----------

        public int TotalUsers { get; set; }

        public int TotalPosts { get; set; }

        public int TotalComments { get; set; }

        public int TotalReports { get; set; }

        public int TotalLibraryItems { get; set; }

        // ---------- New fields for the redesigned dashboard ----------

        /// <summary>Number of users currently active (e.g. online / active this session).
        /// Shown as "ActiveUsers / TotalUsers" in the "3 / 5" style card.</summary>
        public int ActiveUsers { get; set; }

        /// <summary>Percentage growth of active users this month, e.g. 12 for "+12%".</summary>
        public double ActiveUsersGrowthPercent { get; set; }

        /// <summary>Number of distinct departments/subjects that have library files.</summary>
        public int DepartmentsTracked { get; set; }

        /// <summary>System uptime / health, e.g. 99.9 for "99.9%".</summary>
        public double SystemUptimePercent { get; set; } = 99.9;

        /// <summary>Per-department document counts for the "Department Repository Activity" panel.</summary>
        public List<DepartmentActivityItem> DepartmentActivity { get; set; } = new();

        // ---------- Storage usage (sidebar footer) ----------

        public double StorageUsedGb { get; set; }
        public double StorageTotalGb { get; set; } = 100;

        // ---------- Current admin (top-right avatar) ----------

        public string AdminName { get; set; } = "Admin";
        public string AdminEmail { get; set; } = "";
    }

    public class DepartmentActivityItem
    {
        public string Name { get; set; } = "";
        public string Code { get; set; } = "";
        public int DocumentCount { get; set; }

        /// <summary>0-100, used to size the progress bar relative to the busiest department.</summary>
        public int ProgressPercent { get; set; }
    }
}