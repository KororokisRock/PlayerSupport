using System;

namespace PlayerSupportClient.Models
{
    public class CommentDto
    {
        public int Id { get; set; }
        public int ComplaintId { get; set; }
        public int AuthorId { get; set; }
        public string Content { get; set; } = string.Empty;
        public DateTime CreatedAt { get; set; }
    }
}
