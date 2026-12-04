namespace EduNestAdmin.Models
{
    public class FaqItem
    {
        public string Id { get; set; } = "";
        public string question { get; set; } = "";
        public string answer { get; set; } = "";
        public DateTime CreatedAt { get; set; }
    }

    public class RoleItem
    {
        public string Name { get; set; } = "";
        public string Badge { get; set; } = "";
        public string BadgeColor { get; set; } = "#6366f1";
        public string Description { get; set; } = "";
    }

    public class FaqViewModel
    {
        public List<RoleItem> Roles { get; set; } = new();
        public List<FaqItem> Faqs { get; set; } = new();
    }
}