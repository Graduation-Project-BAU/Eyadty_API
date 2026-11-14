namespace Eyadty_API.DTOs.Auth
{
    public class LoginResponseDto
    {
        public string Token { get; set; } = string.Empty;

        public string Role { get; set; } = string.Empty;
    }
}