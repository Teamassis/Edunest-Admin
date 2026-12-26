namespace EduNestAdmin.Models
{
    public class UserViewModel
    {
        public string Uid { get; set; } = "";
        public string Name { get; set; } = "";
        public string Email { get; set; } = "";
        public string Department { get; set; } = "";
        public string ProfileImageUrl { get; set; } = "";
        public int FollowersCount { get; set; }

        public string Initials =>
            string.IsNullOrWhiteSpace(Name)
                ? "?"
                : Name.Trim().Substring(0, Math.Min(2, Name.Trim().Length)).ToUpper();
    }
}