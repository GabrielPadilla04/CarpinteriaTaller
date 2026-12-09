namespace FrontendCarpinteriaWeb.DTOs.Proveedor.Response
{
    public class ProveedorResponse
    {
        public int Id { get; set; }
        public int IdProveedor { get; set; }
        public string RazonSocial { get; set; } = string.Empty;
        public string Cuit { get; set; } = string.Empty;
        public string? NombreContacto { get; set; }
        public string? Telefono { get; set; }
        public string? Email { get; set; }
        public string? Direccion { get; set; }
        public string? Localidad { get; set; }
        public string? Provincia { get; set; }
        public string? TipoProveedor { get; set; }
        public bool Estado { get; set; } = true;

        public int EffectiveId => Id > 0 ? Id : IdProveedor;
    }
}