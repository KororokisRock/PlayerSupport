namespace PlayerSupportClient.Models
{
    public class TokenResponseDto
    {
        public string? RefreshToken { get; set; }
        public string? AccessToken { get; set; }
        public UserDto? User { get; set; }
    }
}
