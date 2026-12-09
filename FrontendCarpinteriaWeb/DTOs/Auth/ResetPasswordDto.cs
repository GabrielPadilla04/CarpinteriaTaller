namespace FrontendCarpinteriaWeb.DTOs.Auth
{
    public class ResetPasswordDto
    {
        public string Email { get; set; } = string.Empty;
        public string CodigoOtp { get; set; } = string.Empty;
        public string NuevaPassword { get; set; } = string.Empty;
    }
}