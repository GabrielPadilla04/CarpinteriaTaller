using System.Text.Json.Serialization;

namespace FrontendCarpinteriaWeb.DTOs.Login
{
    public class LoginResponse
    {
        [JsonPropertyName("token")]
        public string Token { get; set; } = string.Empty;

        [JsonPropertyName("refreshToken")]
        public string? RefreshToken { get; set; }

        [JsonPropertyName("rolesId")]
        public int RolesId { get; set; }

        [JsonPropertyName("mensaje")]
        public string? Mensaje { get; set; }
    }
}