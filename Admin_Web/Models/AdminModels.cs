using System.ComponentModel.DataAnnotations;

namespace EduNestAdmin.Models
{
    public static class AdminRoles
    {
        public const string User = "user";
        public const string Admin = "admin";
        public const string SuperAdmin = "super_admin";

        public static bool IsValidAdminRole(string? role) =>
            role == Admin || role == SuperAdmin;

        public static string DisplayName(string? role) => role switch
        {
            SuperAdmin => "Super Admin",
            Admin => "Normal Admin",
            _ => "Student / User"
        };
    }

    public static class AdminStatuses
    {
        public const string Active = "active";
        public const string Suspended = "suspended";
        public const string Inactive = "inactive";

        public static bool IsValid(string? status) =>
            status == Active || status == Suspended || status == Inactive;
    }

    public class AdminSessionValidationResult
    {
        public bool IsValid { get; set; }
        public string Uid { get; set; } = "";
        public string Email { get; set; } = "";
        public string Name { get; set; } = "";
        public string Role { get; set; } = "";
        public string Status { get; set; } = "";
        public string? ErrorMessage { get; set; }
    }

    public class AdminAccountViewModel
    {
        public string Uid { get; set; } = "";
        public string Email { get; set; } = "";
        public string Name { get; set; } = "";
        public string FirestoreRole { get; set; } = "";
        public string AuthClaimRole { get; set; } = "";
        public string EffectiveRole => AdminRoles.IsValidAdminRole(AuthClaimRole) ? AuthClaimRole : "";
        public bool AuthDisabled { get; set; }
        public bool AuthRecordExists { get; set; }
        public bool HasRoleMismatch =>
            AuthRecordExists &&
            !string.Equals(FirestoreRole, AuthClaimRole, StringComparison.Ordinal);
        public string Status { get; set; } = AdminStatuses.Active;
        public DateTime? CreatedAt { get; set; }
        public DateTime? UpdatedAt { get; set; }
        public DateTime? LastLoginAt { get; set; }
    }

    public class AdminManagementPageViewModel
    {
        public List<AdminAccountViewModel> Admins { get; set; } = new();
        public string CurrentAdminUid { get; set; } = "";
        public string Search { get; set; } = "";
        public string RoleFilter { get; set; } = "";
        public string StatusFilter { get; set; } = "";
        public int TotalCount { get; set; }
        public int SuperAdminCount { get; set; }
        public int NormalAdminCount { get; set; }
        public int ActiveCount { get; set; }
        public int InactiveCount { get; set; }
    }

    public class CreateAdminViewModel
    {
        [Required(ErrorMessage = "Full name is required.")]
        [StringLength(100, MinimumLength = 2)]
        public string Name { get; set; } = "";

        [Required(ErrorMessage = "Email address is required.")]
        [EmailAddress(ErrorMessage = "Enter a valid email address.")]
        public string Email { get; set; } = "";

        [Required(ErrorMessage = "Temporary password is required.")]
        [StringLength(128, MinimumLength = 8, ErrorMessage = "Password must be at least 8 characters.")]
        public string Password { get; set; } = "";

        [Required]
        public string Role { get; set; } = AdminRoles.Admin;
    }

    public class AuditLogViewModel
    {
        public string Id { get; set; } = "";
        public string ActorUid { get; set; } = "";
        public string ActorName { get; set; } = "";
        public string Action { get; set; } = "";
        public string TargetType { get; set; } = "";
        public string TargetId { get; set; } = "";
        public string TargetLabel { get; set; } = "";
        public string Details { get; set; } = "";
        public DateTime? CreatedAt { get; set; }
    }

    public class AuditLogsPageViewModel
    {
        public List<AuditLogViewModel> Logs { get; set; } = new();
        public List<string> AvailableActions { get; set; } = new();
        public string Search { get; set; } = "";
        public string ActionFilter { get; set; } = "";
    }

    public class PlatformSettingsViewModel
    {
        [Range(2, 50, ErrorMessage = "Report threshold must be between 2 and 50.")]
        [Display(Name = "Report Auto-Flag Threshold")]
        public int ReportAutoFlagThreshold { get; set; } = 5;

        [EmailAddress(ErrorMessage = "Please enter a valid support email address.")]
        [StringLength(120)]
        [Display(Name = "Support Contact Email")]
        public string SupportContactEmail { get; set; } = "support@edunest.edu";

        [Required]
        [StringLength(80)]
        [Display(Name = "Announcement Sender Label")]
        public string AnnouncementSenderLabel { get; set; } = "EduNest Admin";

        [StringLength(300)]
        [Display(Name = "Default Student Suspension Reason")]
        public string DefaultSuspensionReason { get; set; } = "Violation of EduNest community guidelines.";

        [Display(Name = "Enable Admin Maintenance Notice")]
        public bool MaintenanceBannerEnabled { get; set; }

        [StringLength(240)]
        [Display(Name = "Maintenance Notice Text")]
        public string MaintenanceBannerText { get; set; } = "";

        public DateTime? UpdatedAt { get; set; }
        public string UpdatedByName { get; set; } = "";

        // Read-only runtime health indicators (no secrets!)
        public string FirebaseProjectId { get; set; } = "";
        public bool FirestoreConnected { get; set; }
        public bool FirebaseAuthInitialized { get; set; }
        public bool FirebaseWebApiConfigured { get; set; }
        public bool CloudinaryConfigured { get; set; }
    }

    public class LoginViewModel
    {
        [Required(ErrorMessage = "Email is required.")]
        [EmailAddress(ErrorMessage = "Please enter a valid email address.")]
        public string Email { get; set; } = "";

        [Required(ErrorMessage = "Password is required.")]
        public string Password { get; set; } = "";

        public bool RememberMe { get; set; }
        public string? ReturnUrl { get; set; }
    }

    public class ForgotPasswordViewModel
    {
        [Required(ErrorMessage = "Email is required.")]
        [EmailAddress(ErrorMessage = "Please enter a valid email address.")]
        public string Email { get; set; } = "";
    }

    public class ProfileViewModel
    {
        public string Uid { get; set; } = "";
        public string Email { get; set; } = "";
        [Required(ErrorMessage = "Display name is required.")]
        [StringLength(100, MinimumLength = 2)]
        public string Name { get; set; } = "";
        public string Role { get; set; } = "";
        public string Status { get; set; } = "";
        public DateTime? CreatedAt { get; set; }
        public DateTime? UpdatedAt { get; set; }
        public DateTime? LastLoginAt { get; set; }
    }
}
