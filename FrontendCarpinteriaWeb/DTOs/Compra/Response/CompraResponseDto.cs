namespace FrontendCarpinteriaWeb.DTOs.Compra
{
    public class CompraDetalleResponseDto
    {
        public int CompraDetalleId { get; set; }
        public int MaterialId { get; set; }
        public string NombreMaterial { get; set; } = string.Empty;
        public int Cantidad { get; set; }
        public decimal PrecioUnitario { get; set; }
        public decimal Subtotal => Cantidad * PrecioUnitario;
    }

    public class CompraResponseDto
    {
        public int CompraId { get; set; }
        public int ProveedorId { get; set; }
        public string NombreProveedor { get; set; } = string.Empty;
        public string TipoComprobante { get; set; } = string.Empty;
        public string NumeroComprobante { get; set; } = string.Empty;
        public DateTime FechaCompra { get; set; }
        public decimal Total { get; set; }
        public List<CompraDetalleResponseDto> Detalles { get; set; } = new();
    }
}