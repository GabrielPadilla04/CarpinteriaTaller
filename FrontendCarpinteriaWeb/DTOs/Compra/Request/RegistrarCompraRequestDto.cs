using System.ComponentModel.DataAnnotations;

namespace FrontendCarpinteriaWeb.DTOs.Compra
{
    public class RegistrarCompraDetalleRequestDto
    {
        [Range(1, int.MaxValue, ErrorMessage = "Debe seleccionar un material válido.")]
        public int MaterialId { get; set; }

        [Range(1, int.MaxValue, ErrorMessage = "La cantidad debe ser mayor a cero.")]
        public int Cantidad { get; set; }

        [Range(0, double.MaxValue, ErrorMessage = "El precio unitario no puede ser negativo.")]
        public decimal PrecioUnitario { get; set; }

        [MaxLength(100, ErrorMessage = "El código de producto del proveedor no puede superar los 100 caracteres.")]
        public string? CodigoProductoProveedor { get; set; }

        [MaxLength(50, ErrorMessage = "La unidad de compra no puede superar los 50 caracteres.")]
        public string? UnidadCompra { get; set; }
    }

    public class RegistrarCompraRequestDto
    {
        [Range(1, int.MaxValue, ErrorMessage = "Debe seleccionar un proveedor válido.")]
        public int ProveedorId { get; set; }

        [Required(ErrorMessage = "El tipo de comprobante es obligatorio.")]
        [MaxLength(30)]
        public string TipoComprobante { get; set; } = "Factura A";

        [Required(ErrorMessage = "El número de comprobante es obligatorio.")]
        [MaxLength(50)]
        public string NumeroComprobante { get; set; } = string.Empty;

        public DateTime FechaCompra { get; set; } = DateTime.Now;

        [MinLength(1, ErrorMessage = "Debe incluir al menos un material en el detalle.")]
        public List<RegistrarCompraDetalleRequestDto> Detalles { get; set; } = new();
    }
}