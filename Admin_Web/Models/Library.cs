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
        public string Type { get; set; } = "";

        [FirestoreProperty]
        public string? FileUrl { get; set; }

        [FirestoreProperty]
        public Timestamp CreatedAt { get; set; }
    }
}