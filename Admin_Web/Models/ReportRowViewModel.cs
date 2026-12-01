namespace EduNestAdmin.Models
{
    public class ReportRowViewModel
    {
        public ReportModel Report { get; set; } = null!;

        // How many DIFFERENT users reported this same target
        public int ReporterCount { get; set; }

        // The account (uid) this report ultimately points to, if resolvable
        public string? AccountUid { get; set; }

        // Current accountStatus of that user: "normal", "warning",
        // "pending" (auto-flagged), or "disabled"
        public string AccountStatus { get; set; } = "normal";
    }
}