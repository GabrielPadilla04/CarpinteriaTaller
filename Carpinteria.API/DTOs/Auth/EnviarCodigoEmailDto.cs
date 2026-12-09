using System.ComponentModel.DataAnnotations;

namespace TP5_Servicios_API_REST.DTOs.Auth
{
    public class EnviarCodigoEmailDto
    {
        [Required(ErrorMessage = "El correo electrónico es obligatorio.")]
        [EmailAddress(ErrorMessage = "Ingresá un correo electrónico válido.")]
        public string Email { get; set; } = string.Empty;

        public int? UsuarioId { get; set; }
    }
}