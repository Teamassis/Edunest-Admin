using System;
using System.Collections.Generic;

namespace EduNestAdmin.Models
{
    public class ReportRowViewModel
    {
        public ReportModel Report { get; set; } = null!;

        // How many DIFFERENT users currently have active reports on this same target
        public int ReporterCount { get; set; }

        // The account (uid) this report ultimately points to, if resolvable
        public string? AccountUid { get; set; }

        // Current accountStatus of that user: "normal", "warning", "disabled", or "deleted"
        public string AccountStatus { get; set; } = ModerationConstants.AccountNormal;
    }

    public class ReportedContentPreview
    {
        public bool ContentExists { get; set; }
        public string Title { get; set; } = string.Empty;
        public string Text { get; set; } = string.Empty;
        public List<string> ImageUrls { get; set; } = new();
        public string ParentPostText { get; set; } = string.Empty;
        public string ParentPostImageUrl { get; set; } = string.Empty;
        public DateTime? ContentCreatedAt { get; set; }
    }

    public class ReasonBreakdownItem
    {
        public string Reason { get; set; } = string.Empty;
        public int Count { get; set; }
        public int Percentage { get; set; }
    }

    public class ReportSubmissionItem
    {
        public string Id { get; set; } = string.Empty;
        public string ReporterId { get; set; } = string.Empty;
        public string Reason { get; set; } = string.Empty;
        public string Description { get; set; } = string.Empty;
        public string Status { get; set; } = ModerationConstants.StatusPending;
        public DateTime CreatedAt { get; set; }
    }

    public class ReportCaseViewModel
    {
        public string CaseKey { get; set; } = string.Empty;
        public string TargetId { get; set; } = string.Empty;
        public string TargetType { get; set; } = string.Empty;
        public string? ParentPostId { get; set; }
        public string PrimaryReportId { get; set; } = string.Empty;
        public string CaseStatus { get; set; } = ModerationConstants.StatusPending;
        public string PrimaryReason { get; set; } = string.Empty;
        public int TotalReportCount { get; set; }
        public int ActiveReporterCount { get; set; }
        public bool ReachedThreshold { get; set; }
        public DateTime LatestReportAt { get; set; }
        public string? AccountUid { get; set; }
        public string AccountName { get; set; } = string.Empty;
        public string AccountEmail { get; set; } = string.Empty;
        public string AccountStatus { get; set; } = ModerationConstants.AccountNormal;
        public ReportedContentPreview Content { get; set; } = new();
        public List<ReasonBreakdownItem> ReasonBreakdown { get; set; } = new();
        public List<ReportSubmissionItem> Reports { get; set; } = new();
    }

    public class ReportedAccountHistoryEntry
    {
        public string Id { get; set; } = string.Empty;
        public string ReportId { get; set; } = string.Empty;
        public string TargetType { get; set; } = string.Empty;
        public string TargetId { get; set; } = string.Empty;
        public string? ParentPostId { get; set; }
        public string ReporterId { get; set; } = string.Empty;
        public string Reason { get; set; } = string.Empty;
        public string Description { get; set; } = string.Empty;
        public string ActionTaken { get; set; } = string.Empty;
        public DateTime CreatedAt { get; set; }
    }

    public class ReportedAccountHistoryItem
    {
        public string Uid { get; set; } = string.Empty;
        public string UserName { get; set; } = string.Empty;
        public string UserEmail { get; set; } = string.Empty;
        public string AccountStatus { get; set; } = ModerationConstants.AccountNormal;
        public int TotalReportsInYear { get; set; }
        public int PostReportsCount { get; set; }
        public int CommentReportsCount { get; set; }
        public int AccountReportsCount { get; set; }
        public DateTime? LastReportedAt { get; set; }
        public DateTime? CycleStartedAt { get; set; }
        public DateTime? NextClearAt { get; set; }
        public bool IsFrequentlyReported { get; set; }
        public List<ReportedAccountHistoryEntry> HistoryEntries { get; set; } = new();
    }

    public class ReportsPageViewModel
    {
        public int ReportThreshold { get; set; } = ModerationConstants.DefaultReportThreshold;
        public string ActiveTab { get; set; } = "reports";
        public string StatusFilter { get; set; } = "all";
        public string ReasonFilter { get; set; } = "all";
        public string? SelectedCaseKey { get; set; }
        public int ActiveReportsCount { get; set; }
        public int FrequentAccountsCount { get; set; }
        public int ReportedAccountsCount { get; set; }
        public List<string> AvailableReasons { get; set; } = new();
        public List<ReportCaseViewModel> Cases { get; set; } = new();
        public List<ReportRowViewModel> Rows { get; set; } = new();
        public List<ReportedAccountHistoryItem> ReportedAccounts { get; set; } = new();
    }
}
