using System.ComponentModel.DataAnnotations;

namespace FrontendCarpinteria.DTOs.Auth
{
    public class LogoutRequest
    {
        [Required]
        public string RefreshToken { get; set; } = string.Empty;
    }
}