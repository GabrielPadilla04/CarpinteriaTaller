using System.ComponentModel.DataAnnotations;
using System.ComponentModel.DataAnnotations.Schema;

namespace TP5_Servicios_API_REST.Models
{
    [Table("compras")]
    public class Compra
    {
        [Key]
        [Column("compra_id")]
        public int CompraId { get; set; }

        [Required]
        [Column("proveedor_id")]
        public int ProveedorId { get; set; }

        [ForeignKey(nameof(ProveedorId))]
        public Proveedor? Proveedor { get; set; }

        [Required]
        [MaxLength(30)]
        [Column("tipo_comprobante")]
        public string TipoComprobante { get; set; } = "Factura A";

        [Required]
        [MaxLength(50)]
        [Column("numero_comprobante")]
        public string NumeroComprobante { get; set; } = string.Empty;

        [Column("fecha_compra")]
        public DateTime FechaCompra { get; set; } = DateTime.Now;

        [Column("total", TypeName = "decimal(18,2)")]
        public decimal Total { get; set; }

        public List<CompraDetalle> Detalles { get; set; } = new();
    }
}