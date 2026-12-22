using Google.Cloud.Firestore;

namespace EduNestAdmin.Models
{
    [FirestoreData]
    public class Library
    {
        [FirestoreDocumentId]
        public string Id { get; set; } = "";

        [FirestoreProperty]
        public string Title { get; set; } = "";

        [FirestoreProperty]
        public string Description { get; set; } = "";

        [FirestoreProperty]
        public string Subject { get; set; } = "";

        [FirestoreProperty]
        public string SubjectName { get; set; } = "";

        [FirestoreProperty]
        public string Department { get; set; } = "";

        [FirestoreProperty]
        public string Generation { get; set; } = "";

        [FirestoreProperty]
        public string Type { get; set; } = "";

        [FirestoreProperty]
        public string DocType { get; set; } = "";

        [FirestoreProperty]
        public string LessonType { get; set; } = "PDF";

        [FirestoreProperty]
        public string? AuthorOrGroup { get; set; }

        [FirestoreProperty]
        public string? FileUrl { get; set; }

        [FirestoreProperty]
        public List<string> ImageUrls { get; set; } = new();

        [FirestoreProperty]
        public long? FileSizeBytes { get; set; }

        [FirestoreProperty]
        public Timestamp CreatedAt { get; set; }
    }
}