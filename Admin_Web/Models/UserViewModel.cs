namespace EduNestAdmin.Models
{
    public class UserViewModel
    {
        public string Uid { get; set; } = "";
        public string Name { get; set; } = "";
        public string Email { get; set; } = "";
        public string PhotoUrl { get; set; } = "";
        public string Major { get; set; } = "";
        public string University { get; set; } = "";
        public string Year { get; set; } = "";
        public string Semester { get; set; } = "";
        public string PhoneNumber { get; set; } = "";
        public string Bio { get; set; } = "";
        public string Role { get; set; } = "user";
        public string AccountStatus { get; set; } = "active";
        public bool IsSuspended { get; set; }
        public string? SuspensionReason { get; set; }
        public DateTime? SuspendedAt { get; set; }
        public DateTime? SuspendedUntil { get; set; }
        public DateTime? CreatedAt { get; set; }
        public int FollowersCount { get; set; }
        public int FollowingCount { get; set; }

        public bool IsCurrentlySuspended =>
            IsSuspended && (!SuspendedUntil.HasValue || SuspendedUntil.Value > DateTime.UtcNow);

        public string EffectiveStatus
        {
            get
            {
                if (IsCurrentlySuspended) return "suspended";
                var normalized = (AccountStatus ?? "active").ToLowerInvariant();
                return normalized == "normal" ? "active" : normalized;
            }
        }

        public string Initials
        {
            get
            {
                if (string.IsNullOrWhiteSpace(Name)) return "?";
                var parts = Name.Trim().Split(' ', StringSplitOptions.RemoveEmptyEntries);
                return parts.Length >= 2
                    ? $"{char.ToUpperInvariant(parts[0][0])}{char.ToUpperInvariant(parts[1][0])}"
                    : parts[0][..Math.Min(2, parts[0].Length)].ToUpperInvariant();
            }
        }
    }

    public class UserDetailViewModel
    {
        public UserViewModel User { get; set; } = new();
        public int PostCount { get; set; }
        public int ReportCount { get; set; }
        public int SupportTicketCount { get; set; }
        public string DefaultSuspensionReason { get; set; } = "Violation of EduNest community guidelines.";
    }
}
