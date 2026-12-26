namespace EduNestAdmin.Models
{
    public class ReportRowViewModel
    {
        public ReportModel Report { get; set; } = null!;

        // How many DIFFERENT users reported this same target
        public int ReporterCount { get; set; }

        // Reporter profile details when resolvable
        public string? ReporterName { get; set; }
        public string? ReporterEmail { get; set; }

        // The account (uid) this report ultimately points to, if resolvable
        public string? AccountUid { get; set; }
        public string? AccountName { get; set; }
        public string? AccountEmail { get; set; }

        // Current accountStatus of that user: "active", "normal", "warning",
        // "pending" (auto-flagged), "suspended", or "disabled"
        public string AccountStatus { get; set; } = "active";
    }
}
