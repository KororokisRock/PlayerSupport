using System.Net;

namespace PlayerSupportClient.Models
{
    public class ApiActionResult
    {
        public bool Success { get; set; }
        public HttpStatusCode? StatusCode { get; set; }
        public string? ErrorCode { get; set; }
        public string? ErrorMessage { get; set; }

        public static ApiActionResult Ok(HttpStatusCode statusCode = HttpStatusCode.OK) => new()
        {
            Success = true,
            StatusCode = statusCode
        };

        public static ApiActionResult Fail(string errorMessage, HttpStatusCode? statusCode = null, string? errorCode = null) => new()
        {
            Success = false,
            StatusCode = statusCode,
            ErrorCode = errorCode,
            ErrorMessage = errorMessage
        };
    }
}
