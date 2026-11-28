using System;
using System.Text.Json.Serialization;

namespace PlayerSupportClient.Models
{
    public class ComplaintDto
    {
        public int Id { get; set; }
        public int AuthorId { get; set; }
        public int? AssigneeId { get; set; }
        public int CategoryId { get; set; }
        public int StatusId { get; set; }
        public string Description { get; set; } = string.Empty;
        public DateTime CreatedAt { get; set; }

        // Отображаемые поля для UI (не отправляются в JSON на сервер)
        [JsonIgnore]
        public string CategoryName { get; set; } = string.Empty;

        [JsonIgnore]
        public string StatusName { get; set; } = string.Empty;

        [JsonIgnore]
        public string AuthorDisplay { get; set; } = string.Empty;

        [JsonIgnore]
        public bool IsClosed { get; set; }

        [JsonIgnore]
        public string StatusBadgeBackground { get; set; } = "#FFF0F5";

        [JsonIgnore]
        public string StatusBadgeForeground { get; set; } = "#FF93A8";
    }
}
