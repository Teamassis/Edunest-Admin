using System;
using System.Collections.Generic;
using Google.Cloud.Firestore;

namespace EduNestAdmin.Models
{
    public static class ModerationConstants
    {
        public const int DefaultReportThreshold = 2;
        public const int MinReportThreshold = 1;
        public const int MaxReportThreshold = 100;
        public const int HistoryRetentionYears = 1;

        public const string TargetPost = "post";
        public const string TargetComment = "comment";
        public const string TargetAccount = "account";

        public const string StatusPending = "pending";
        public const string StatusReviewed = "reviewed";
        public const string StatusDismissed = "dismissed";
        public const string StatusResolved = "resolved";

        public const string AccountNormal = "normal";
        public const string AccountWarning = "warning";
        public const string AccountDisabled = "disabled";
        public const string AccountDeleted = "deleted";

        public static readonly HashSet<string> AllowedTargetTypes = new(StringComparer.OrdinalIgnoreCase)
        {
            TargetPost,
            TargetComment,
            TargetAccount
        };

        public static readonly HashSet<string> AllowedReportStatuses = new(StringComparer.OrdinalIgnoreCase)
        {
            StatusPending,
            StatusReviewed,
            StatusDismissed,
            StatusResolved
        };

        public static readonly HashSet<string> ActiveReportStatuses = new(StringComparer.OrdinalIgnoreCase)
        {
            StatusPending,
            StatusReviewed
        };

        public static readonly HashSet<string> AllowedAccountStatuses = new(StringComparer.OrdinalIgnoreCase)
        {
            AccountNormal,
            AccountWarning,
            AccountDisabled
        };

        public static readonly string[] StandardReportReasons =
        {
            "Spam",
            "Harassment or bullying",
            "Hate speech",
            "Inappropriate content",
            "False information",
            "Violence or threats",
            "Scam or fraud",
            "Other"
        };

        public static string Normalize(string? value) =>
            (value ?? string.Empty).Trim().ToLowerInvariant();
    }

    [FirestoreData]
    public class ReportModel
    {
        [FirestoreDocumentId]
        public string? Id { get; set; }

        [FirestoreProperty("reporterId")]
        public string ReporterId { get; set; } = string.Empty;

        [FirestoreProperty("targetId")]
        public string TargetId { get; set; } = string.Empty;

        // "post", "comment", or "account"
        [FirestoreProperty("targetType")]
        public string TargetType { get; set; } = string.Empty;

        [FirestoreProperty("targetAuthorId")]
        public string? TargetAuthorId { get; set; }

        [FirestoreProperty("reason")]
        public string Reason { get; set; } = string.Empty;

        [FirestoreProperty("description")]
        public string Description { get; set; } = string.Empty;

        // "pending", "reviewed", "dismissed", "resolved"
        [FirestoreProperty("status")]
        public string Status { get; set; } = ModerationConstants.StatusPending;

        [FirestoreProperty("createdAt")]
        public Timestamp CreatedAt { get; set; }

        [FirestoreProperty("parentPostId")]
        public string? ParentPostId { get; set; }

        [FirestoreProperty("syncedToHistory")]
        public bool? SyncedToHistory { get; set; }
    }
}
