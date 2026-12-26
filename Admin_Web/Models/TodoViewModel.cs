namespace EduNestAdmin.Models
{
    public class ChartBucket
    {
        public string Label { get; set; } = "";
        public int Count { get; set; }
        public int Percent { get; set; }
    }

    /// <summary>
    /// Privacy-protected aggregate analytics for student planner/to-do items.
    /// Never stores or exposes task titles, descriptions, or subtask text.
    /// </summary>
    public class TodoViewModel
    {
        public int TotalStudents { get; set; }
        public int ActivePlannerUsers { get; set; }
        public double AdoptionRatePercent =>
            TotalStudents > 0 ? Math.Round(ActivePlannerUsers * 100.0 / TotalStudents, 1) : 0;

        public int TotalTasks { get; set; }
        public int CompletedTasks { get; set; }
        public int PendingTasks => Math.Max(0, TotalTasks - CompletedTasks);
        public double CompletionRatePercent =>
            TotalTasks > 0 ? Math.Round(CompletedTasks * 100.0 / TotalTasks, 1) : 0;

        public int TasksWithReminders { get; set; }
        public double ReminderRatePercent =>
            TotalTasks > 0 ? Math.Round(TasksWithReminders * 100.0 / TotalTasks, 1) : 0;

        public int TotalSubTasks { get; set; }
        public int CompletedSubTasks { get; set; }
        public double SubTaskCompletionRatePercent =>
            TotalSubTasks > 0 ? Math.Round(CompletedSubTasks * 100.0 / TotalSubTasks, 1) : 0;

        public double AvgTasksPerActiveStudent =>
            ActivePlannerUsers > 0 ? Math.Round((double)TotalTasks / ActivePlannerUsers, 1) : 0;

        public List<ChartBucket> TimeOfDayDistribution { get; set; } = new();
        public List<ChartBucket> RepeatDistribution { get; set; } = new();
        public List<ChartBucket> DurationDistribution { get; set; } = new();
        public List<ChartBucket> Last14DaysActivity { get; set; } = new();
    }
}
