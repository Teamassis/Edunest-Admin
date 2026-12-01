using Google.Cloud.Firestore;

namespace EduNestAdmin.Models
{
    [FirestoreData]
    public class ReportModel
    {
        [FirestoreDocumentId]
        public string? Id { get; set; }

        [FirestoreProperty("reporterId")]
        public string ReporterId { get; set; } = string.Empty;

        [FirestoreProperty("targetId")]
        public string TargetId { get; set; } = string.Empty;

        // "post" or "comment"
        [FirestoreProperty("targetType")]
        public string TargetType { get; set; } = string.Empty;

        // NEW: uid of the post/comment's author, sent directly by the app
        // at report time. Avoids an expensive Collection Group lookup
        // (and its required Firestore index) on the admin side.
        // Nullable so older reports saved before this field existed
        // still deserialize fine.
        [FirestoreProperty("targetAuthorId")]
        public string? TargetAuthorId { get; set; }

        [FirestoreProperty("reason")]
        public string Reason { get; set; } = string.Empty;

        [FirestoreProperty("description")]
        public string Description { get; set; } = string.Empty;

        // "pending", "reviewed", "dismissed", "resolved"
        [FirestoreProperty("status")]
        public string Status { get; set; } = "pending";

        [FirestoreProperty("createdAt")]
        public Timestamp CreatedAt { get; set; }
    }
}