using System.ComponentModel.DataAnnotations;

namespace FrontendCarpinteria.DTOs.Auth
{
    public class RefreshTokenRequest
    {
        [Required]
        public string RefreshToken { get; set; } = string.Empty;
    }
}