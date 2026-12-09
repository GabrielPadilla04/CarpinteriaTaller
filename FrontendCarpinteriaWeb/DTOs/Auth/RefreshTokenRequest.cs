using System.ComponentModel.DataAnnotations;

namespace FrontendCarpinteriaWeb.DTOs.Auth
{
    public class RefreshTokenRequest
    {
        [Required]
        public string RefreshToken { get; set; } = string.Empty;
    }
}