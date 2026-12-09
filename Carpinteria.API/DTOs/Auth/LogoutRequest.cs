using System.ComponentModel.DataAnnotations;

namespace TP5_Servicios_API_REST.DTOs.Auth
{
    public class LogoutRequest
    {
        [Required]
        public string RefreshToken { get; set; } = string.Empty;
    }
}