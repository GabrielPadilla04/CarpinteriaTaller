using System.ComponentModel.DataAnnotations;
using System.ComponentModel.DataAnnotations.Schema;

namespace TP5_Servicios_API_REST.Models
{
    [Table("compras_detalle")]
    public class CompraDetalle
    {
        [Key]
        [Column("compra_detalle_id")]
        public int CompraDetalleId { get; set; }

        [Required]
        [Column("compra_id")]
        public int CompraId { get; set; }

        [ForeignKey(nameof(CompraId))]
        public Compra? Compra { get; set; }

        [Required]
        [Column("material_id")]
        public int MaterialId { get; set; }

        [ForeignKey(nameof(MaterialId))]
        public Material? Material { get; set; }

        [Required]
        [Column("cantidad")]
        public int Cantidad { get; set; }

        [Required]
        [Column("precio_unitario", TypeName = "decimal(18,2)")]
        public decimal PrecioUnitario { get; set; }
    }
}