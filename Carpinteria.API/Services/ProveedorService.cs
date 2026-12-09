using Microsoft.EntityFrameworkCore;
using System.Security.Claims;
using TP5_Servicios_API_REST.Data;
using TP5_Servicios_API_REST.Excepciones;
using TP5_Servicios_API_REST.Models;

namespace TP5_Servicios_API_REST.Services
{
    public class ProveedorService
    {
        private readonly AppDbContext _context;
        private readonly BitacoraService _bitacoraService;
        private readonly IHttpContextAccessor _httpContextAccessor;

        public ProveedorService(
            AppDbContext context,
            BitacoraService bitacoraService,
            IHttpContextAccessor httpContextAccessor)
        {
            _context = context;
            _bitacoraService = bitacoraService;
            _httpContextAccessor = httpContextAccessor;
        }

        private int ObtenerUsuarioIdActual()
        {
            var userIdClaim = _httpContextAccessor.HttpContext?.User?.FindFirst(ClaimTypes.NameIdentifier)
                              ?? _httpContextAccessor.HttpContext?.User?.FindFirst("id");

            if (userIdClaim != null && int.TryParse(userIdClaim.Value, out int usuarioId))
            {
                return usuarioId;
            }

            return 0;
        }

        private static string FormatearEstado(bool estado) => estado ? "Habilitado" : "Deshabilitado";

        public async Task<List<Proveedor>> ObtenerTodos(bool soloActivos = false)
        {
            try
            {
                var query = _context.Proveedores.AsQueryable();
                if (soloActivos)
                {
                    query = query.Where(p => p.Estado);
                }

                return await query.OrderBy(p => p.RazonSocial).ToListAsync();
            }
            catch (Exception ex)
            {
                throw new BaseDeDatosException($"Error al obtener los proveedores: {ex.Message}");
            }
        }

        public async Task<Proveedor> ObtenerPorId(int id)
        {
            var proveedor = await _context.Proveedores.FindAsync(id);
            if (proveedor == null)
            {
                throw new RecursoNoExisteException($"No se encontró el proveedor con ID {id}.");
            }
            return proveedor;
        }

        public async Task<Proveedor> Crear(Proveedor proveedor)
        {
            try
            {
                string razonSocialLimpia = proveedor.RazonSocial.Trim();
                string cuitLimpio = proveedor.Cuit.Trim();

                bool existeCuit = await _context.Proveedores.AnyAsync(p => p.Cuit == cuitLimpio);
                if (existeCuit)
                {
                    throw new BaseDeDatosException($"Ya existe un proveedor registrado con el CUIT {cuitLimpio}.");
                }

                proveedor.RazonSocial = razonSocialLimpia;
                proveedor.Cuit = cuitLimpio;
                proveedor.Estado = true;

                _context.Proveedores.Add(proveedor);
                await _context.SaveChangesAsync();

                int usuarioId = ObtenerUsuarioIdActual();
                if (usuarioId > 0)
                {
                    await _bitacoraService.RegistrarAccionAsync(
                        usuarioId: usuarioId,
                        accion: $"Se creó el proveedor '{proveedor.RazonSocial}' (CUIT {proveedor.Cuit}, estado: Habilitado).",
                        modulo: "Proveedores"
                    );
                }

                return proveedor;
            }
            catch (BaseDeDatosException) { throw; }
            catch (DbUpdateException ex)
            {
                string mensajeInner = ex.InnerException != null ? ex.InnerException.Message : ex.Message;
                throw new BaseDeDatosException($"Error de base de datos al crear el proveedor: {mensajeInner}");
            }
        }

        public async Task<bool> Actualizar(int id, Proveedor proveedorDto)
        {
            try
            {
                var proveedorExistente = await _context.Proveedores.FindAsync(id);
                if (proveedorExistente == null)
                {
                    return false;
                }

                string cuitNuevo = proveedorDto.Cuit.Trim();
                if (!string.Equals(proveedorExistente.Cuit, cuitNuevo, StringComparison.Ordinal))
                {
                    bool existeCuit = await _context.Proveedores.AnyAsync(p => p.Cuit == cuitNuevo && p.IdProveedor != id);
                    if (existeCuit)
                    {
                        throw new BaseDeDatosException($"Ya existe otro proveedor registrado con el CUIT {cuitNuevo}.");
                    }
                }

                string razonAnterior = proveedorExistente.RazonSocial;
                string cuitAnterior = proveedorExistente.Cuit;
                string contactoAnterior = proveedorExistente.NombreContacto ?? string.Empty;
                string telefonoAnterior = proveedorExistente.Telefono ?? string.Empty;
                string emailAnterior = proveedorExistente.Email ?? string.Empty;
                string direccionAnterior = proveedorExistente.Direccion ?? string.Empty;
                string localidadAnterior = proveedorExistente.Localidad ?? string.Empty;
                string provinciaAnterior = proveedorExistente.Provincia ?? string.Empty;
                string tipoAnterior = proveedorExistente.TipoProveedor ?? string.Empty;
                bool estadoAnterior = proveedorExistente.Estado;

                string razonNueva = proveedorDto.RazonSocial.Trim();
                string contactoNuevo = (proveedorDto.NombreContacto ?? string.Empty).Trim();
                string telefonoNuevo = (proveedorDto.Telefono ?? string.Empty).Trim();
                string emailNuevo = (proveedorDto.Email ?? string.Empty).Trim();
                string direccionNueva = (proveedorDto.Direccion ?? string.Empty).Trim();
                string localidadNueva = (proveedorDto.Localidad ?? string.Empty).Trim();
                string provinciaNueva = (proveedorDto.Provincia ?? string.Empty).Trim();
                string tipoNuevo = (proveedorDto.TipoProveedor ?? string.Empty).Trim();

                var cambios = new List<string>();
                if (!string.Equals(razonAnterior, razonNueva, StringComparison.Ordinal))
                    cambios.Add($"razón social de '{razonAnterior}' a '{razonNueva}'");
                if (!string.Equals(cuitAnterior, cuitNuevo, StringComparison.Ordinal))
                    cambios.Add($"CUIT de '{cuitAnterior}' a '{cuitNuevo}'");
                if (!string.Equals(contactoAnterior, contactoNuevo, StringComparison.Ordinal))
                    cambios.Add($"contacto de '{(string.IsNullOrWhiteSpace(contactoAnterior) ? "-" : contactoAnterior)}' a '{(string.IsNullOrWhiteSpace(contactoNuevo) ? "-" : contactoNuevo)}'");
                if (!string.Equals(telefonoAnterior, telefonoNuevo, StringComparison.Ordinal))
                    cambios.Add($"teléfono de '{(string.IsNullOrWhiteSpace(telefonoAnterior) ? "-" : telefonoAnterior)}' a '{(string.IsNullOrWhiteSpace(telefonoNuevo) ? "-" : telefonoNuevo)}'");
                if (!string.Equals(emailAnterior, emailNuevo, StringComparison.Ordinal))
                    cambios.Add($"email de '{(string.IsNullOrWhiteSpace(emailAnterior) ? "-" : emailAnterior)}' a '{(string.IsNullOrWhiteSpace(emailNuevo) ? "-" : emailNuevo)}'");
                if (!string.Equals(direccionAnterior, direccionNueva, StringComparison.Ordinal))
                    cambios.Add($"dirección de '{(string.IsNullOrWhiteSpace(direccionAnterior) ? "-" : direccionAnterior)}' a '{(string.IsNullOrWhiteSpace(direccionNueva) ? "-" : direccionNueva)}'");
                if (!string.Equals(localidadAnterior, localidadNueva, StringComparison.Ordinal))
                    cambios.Add($"localidad de '{(string.IsNullOrWhiteSpace(localidadAnterior) ? "-" : localidadAnterior)}' a '{(string.IsNullOrWhiteSpace(localidadNueva) ? "-" : localidadNueva)}'");
                if (!string.Equals(provinciaAnterior, provinciaNueva, StringComparison.Ordinal))
                    cambios.Add($"provincia de '{(string.IsNullOrWhiteSpace(provinciaAnterior) ? "-" : provinciaAnterior)}' a '{(string.IsNullOrWhiteSpace(provinciaNueva) ? "-" : provinciaNueva)}'");
                if (!string.Equals(tipoAnterior, tipoNuevo, StringComparison.Ordinal))
                    cambios.Add($"tipo de '{(string.IsNullOrWhiteSpace(tipoAnterior) ? "-" : tipoAnterior)}' a '{(string.IsNullOrWhiteSpace(tipoNuevo) ? "-" : tipoNuevo)}'");
                if (estadoAnterior != proveedorDto.Estado)
                    cambios.Add($"estado de {FormatearEstado(estadoAnterior)} a {FormatearEstado(proveedorDto.Estado)}");

                proveedorExistente.RazonSocial = razonNueva;
                proveedorExistente.Cuit = cuitNuevo;
                proveedorExistente.NombreContacto = contactoNuevo;
                proveedorExistente.Telefono = telefonoNuevo;
                proveedorExistente.Email = emailNuevo;
                proveedorExistente.Direccion = direccionNueva;
                proveedorExistente.Localidad = localidadNueva;
                proveedorExistente.Provincia = provinciaNueva;
                proveedorExistente.TipoProveedor = tipoNuevo;
                proveedorExistente.Estado = proveedorDto.Estado;

                _context.Proveedores.Update(proveedorExistente);
                await _context.SaveChangesAsync();

                int usuarioId = ObtenerUsuarioIdActual();
                if (usuarioId > 0)
                {
                    string accionBitacora = cambios.Count > 0
                        ? $"Se actualizó el proveedor '{razonNueva}': {string.Join("; ", cambios)}."
                        : $"Se actualizó el proveedor '{razonNueva}' sin cambios en sus datos.";

                    await _bitacoraService.RegistrarAccionAsync(
                        usuarioId: usuarioId,
                        accion: accionBitacora,
                        modulo: "Proveedores"
                    );
                }

                return true;
            }
            catch (BaseDeDatosException) { throw; }
            catch (DbUpdateException ex)
            {
                string mensajeInner = ex.InnerException != null ? ex.InnerException.Message : ex.Message;
                throw new BaseDeDatosException($"Error de base de datos al actualizar el proveedor: {mensajeInner}");
            }
        }

        public async Task<bool> CambiarEstado(int id, bool estado)
        {
            try
            {
                var proveedor = await _context.Proveedores.FindAsync(id);
                if (proveedor == null)
                {
                    return false;
                }

                bool estadoAnterior = proveedor.Estado;
                proveedor.Estado = estado;
                _context.Proveedores.Update(proveedor);
                await _context.SaveChangesAsync();

                int usuarioId = ObtenerUsuarioIdActual();
                if (usuarioId > 0)
                {
                    string accionBitacora = estadoAnterior != estado
                        ? $"Se cambió el estado del proveedor '{proveedor.RazonSocial}' de {FormatearEstado(estadoAnterior)} a {FormatearEstado(estado)}."
                        : $"Se mantuvo el estado {FormatearEstado(estado)} del proveedor '{proveedor.RazonSocial}'.";

                    await _bitacoraService.RegistrarAccionAsync(
                        usuarioId: usuarioId,
                        accion: accionBitacora,
                        modulo: "Proveedores"
                    );
                }

                return true;
            }
            catch (DbUpdateException ex)
            {
                string mensajeInner = ex.InnerException != null ? ex.InnerException.Message : ex.Message;
                throw new BaseDeDatosException($"Error al cambiar el estado del proveedor: {mensajeInner}");
            }
        }

        public async Task<bool> EliminarLogico(int id)
        {
            try
            {
                var proveedor = await _context.Proveedores.FindAsync(id);
                if (proveedor == null || !proveedor.Estado)
                {
                    return false;
                }

                proveedor.Estado = false;
                _context.Proveedores.Update(proveedor);
                await _context.SaveChangesAsync();

                int usuarioId = ObtenerUsuarioIdActual();
                if (usuarioId > 0)
                {
                    await _bitacoraService.RegistrarAccionAsync(
                        usuarioId: usuarioId,
                        accion: $"Se deshabilitó el proveedor '{proveedor.RazonSocial}' (estado: Habilitado a Deshabilitado).",
                        modulo: "Proveedores"
                    );
                }

                return true;
            }
            catch (DbUpdateException ex)
            {
                string mensajeInner = ex.InnerException != null ? ex.InnerException.Message : ex.Message;
                throw new BaseDeDatosException($"Error al realizar el borrado lógico del proveedor: {mensajeInner}");
            }
        }
    }
}