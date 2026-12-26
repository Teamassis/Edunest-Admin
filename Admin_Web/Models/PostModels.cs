namespace EduNestAdmin.Models
{
    public class PostCommentViewModel
    {
        public string Id { get; set; } = "";
        public string PostId { get; set; } = "";
        public string UserId { get; set; } = "";
        public string UserName { get; set; } = "Student";
        public string? UserImageUrl { get; set; }
        public string? ImageUrl { get; set; }
        public string Text { get; set; } = "";
        public DateTime? Timestamp { get; set; }
        public int ReactionsCount { get; set; }
        public List<PostCommentViewModel> Replies { get; set; } = new();
    }

    public class PostModerationViewModel
    {
        public string Id { get; set; } = "";
        public string UserId { get; set; } = "";
        public string AuthorName { get; set; } = "";
        public string AuthorEmail { get; set; } = "";
        public string AuthorPhotoUrl { get; set; } = "";
        public string Text { get; set; } = "";
        public List<string> ImageUrls { get; set; } = new();
        public string? VideoUrl { get; set; }
        public string? VideoThumbnailUrl { get; set; }
        public string MediaType { get; set; } = "text";
        public string Privacy { get; set; } = "public";
        public DateTime? Timestamp { get; set; }
        public int LikesCount { get; set; }
        public int CommentsCount { get; set; }
        public int ShareCount { get; set; }
        public int ReportCount { get; set; }
        public bool IsDeleted { get; set; }
        public DateTime? DeletedAt { get; set; }
        public string? DeletedBy { get; set; }
        public List<PostCommentViewModel> Comments { get; set; } = new();
    }

    public class PostsIndexViewModel
    {
        public List<PostModerationViewModel> Posts { get; set; } = new();
        public string Search { get; set; } = "";
        public string MediaFilter { get; set; } = "";
        public string StatusFilter { get; set; } = "";
        public int TotalPosts { get; set; }
        public int ActivePosts { get; set; }
        public int RemovedPosts { get; set; }
        public int TotalComments { get; set; }
    }
}
