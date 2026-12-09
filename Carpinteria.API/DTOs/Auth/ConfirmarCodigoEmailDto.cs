using System.ComponentModel.DataAnnotations;

namespace TP5_Servicios_API_REST.DTOs.Auth
{
    public class ConfirmarCodigoEmailDto
    {
        [Required(ErrorMessage = "El correo electrónico es obligatorio.")]
        [EmailAddress(ErrorMessage = "Ingresá un correo electrónico válido.")]
        public string Email { get; set; } = string.Empty;

        [Required(ErrorMessage = "El código de verificación es obligatorio.")]
        [StringLength(6, MinimumLength = 6, ErrorMessage = "El código debe tener 6 dígitos.")]
        public string CodigoOtp { get; set; } = string.Empty;
    }
}