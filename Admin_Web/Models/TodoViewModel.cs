namespace EduNestAdmin.Models
{
    public class DailyPerformancePoint
    {
        public string DayLabel { get; set; } = "";
        public string FullDateLabel { get; set; } = "";
        public int ScorePercent { get; set; }
        public int TasksCount { get; set; }
        public int OnTimeCount { get; set; }
        public int LateOrOverdueCount { get; set; }
    }

    /// <summary>
    /// Privacy-safe per-account summary of To-Do List usage, regularity,
    /// streaks, and schedule adherence. Contains zero user-authored task text.
    /// </summary>
    public class UserTodoSummaryViewModel
    {
        public string Uid { get; set; } = "";
        public string Name { get; set; } = "";
        public string Email { get; set; } = "";
        public string Department { get; set; } = "";
        public string ProfileImageUrl { get; set; } = "";
        public string Initials { get; set; } = "?";

        // Usage counts (no task titles or descriptions)
        public int TotalTasks { get; set; }
        public int CompletedTasks { get; set; }
        public int PendingTasks { get; set; }
        public bool HasUsedTodo => TotalTasks > 0;

        public int CompletionPercent =>
            TotalTasks == 0
                ? 0
                : (int)Math.Round(CompletedTasks * 100.0 / TotalTasks);

        // Regularity & streak metrics
        public int ActiveDaysLast7Days { get; set; }
        public int ActiveDaysLast30Days { get; set; }
        public int TotalActiveDays { get; set; }
        public int CurrentStreakDays { get; set; }
        public int LongestStreakDays { get; set; }
        public int DaysSinceLastActivity { get; set; }
        public DateTime? FirstActivityAt { get; set; }
        public DateTime? LastActivityAt { get; set; }
        public string RegularityStatus { get; set; } = "Never Used"; // Regular, Occasional, Inactive, Never Used

        // Drop-off / overdue risk indicator
        public bool IsAtRisk { get; set; }
        public string RiskReason { get; set; } = "";

        // Schedule respect / adherence metrics
        public int ScheduledTasksCount { get; set; }
        public int UnscheduledTasksCount { get; set; }
        public int OnTimeCompletedCount { get; set; }
        public int LateCompletedCount { get; set; }
        public int OverdueCount { get; set; }
        public int UpcomingOnTrackCount { get; set; }
        public int? ScheduleAdherencePercent { get; set; }
        public string ScheduleStatus { get; set; } = "No Schedule";

        // Daily performance series for 7D and 30D charts
        public List<DailyPerformancePoint> WeeklyPerformance { get; set; } = new();
        public List<DailyPerformancePoint> MonthlyPerformance { get; set; } = new();
    }

    public class DepartmentTodoInsight
    {
        public string Department { get; set; } = "";
        public int TotalAccounts { get; set; }
        public int ActiveAccounts { get; set; }
        public int RegularAccounts { get; set; }
        public int AdherencePercent { get; set; }
    }

    public class TodoViewModel
    {
        public int TotalUsers { get; set; }
        public int ActiveTodoUsers { get; set; }
        public int AdoptionPercent =>
            TotalUsers == 0
                ? 0
                : (int)Math.Round(ActiveTodoUsers * 100.0 / TotalUsers);

        // Regularity & risk summary across accounts
        public int RegularUsersCount { get; set; }
        public int OccasionalUsersCount { get; set; }
        public int InactiveUsersCount { get; set; }
        public int AtRiskUsersCount { get; set; }
        public int TopStreakDays { get; set; }

        // Schedule compliance summary across accounts
        public int ScheduleCompliantUsersCount { get; set; }
        public int ScheduleNeedsAttentionUsersCount { get; set; }
        public int OverallScheduleAdherencePercent { get; set; }

        // Aggregate task counts (pure numbers, zero content)
        public int TotalTasksCount { get; set; }
        public int CompletedTasksCount { get; set; }
        public int OverdueTasksCount { get; set; }

        public List<string> AvailableDepartments { get; set; } = new();
        public List<DepartmentTodoInsight> DepartmentInsights { get; set; } = new();
        public List<UserTodoSummaryViewModel> TopConsistentUsers { get; set; } = new();
        public List<UserTodoSummaryViewModel> UserSummaries { get; set; } = new();

        public string DataSourceSummary { get; set; } = "Firestore · Privacy-Safe Telemetry";
        public string? LoadError { get; set; }
    }
}