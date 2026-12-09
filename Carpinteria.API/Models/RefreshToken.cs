using System.ComponentModel.DataAnnotations;
using System.ComponentModel.DataAnnotations.Schema;

namespace TP5_Servicios_API_REST.Models
{
    [Table("refresh_tokens")]
    public class RefreshToken
    {
        [Key]
        [Column("refresh_token_id")]
        public int RefreshTokenId { get; set; }

        [Column("usuario_id")]
        public int UsuarioId { get; set; }

        [Required]
        [MaxLength(255)]
        [Column("token_hash")]
        public string TokenHash { get; set; } = string.Empty;

        [Column("fecha_creacion")]
        public DateTime FechaCreacion { get; set; } = DateTime.UtcNow;

        [Column("fecha_expiracion")]
        public DateTime FechaExpiracion { get; set; }

        [Column("revocado")]
        public bool Revocado { get; set; } = false;

        [MaxLength(255)]
        [Column("reemplazado_por_hash")]
        public string? ReemplazadoPorHash { get; set; }

        [ForeignKey(nameof(UsuarioId))]
        public Usuario? Usuario { get; set; }
    }
}