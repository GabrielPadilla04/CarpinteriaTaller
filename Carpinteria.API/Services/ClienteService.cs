using Microsoft.EntityFrameworkCore;
using System.Security.Claims;
using TP5_Servicios_API_REST.Data;
using TP5_Servicios_API_REST.DTOs.Cliente.Request;
using TP5_Servicios_API_REST.DTOs.Cliente.Response;
using TP5_Servicios_API_REST.Excepciones;
using TP5_Servicios_API_REST.Models;

namespace TP5_Servicios_API_REST.Services
{
    public class ClienteService
    {
        private readonly AppDbContext _context;
        private readonly BitacoraService _bitacoraService;
        private readonly NotificacionService _notificacionService;
        private readonly IHttpContextAccessor _httpContextAccessor;

        public ClienteService(
            AppDbContext context,
            BitacoraService bitacoraService,
            NotificacionService notificacionService,
            IHttpContextAccessor httpContextAccessor)
        {
            _context = context;
            _bitacoraService = bitacoraService;
            _notificacionService = notificacionService;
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

            throw new UnauthorizedAccessException("No se pudo obtener el ID del usuario desde el token JWT.");
        }

        public async Task<List<ClienteResponse>> ObtenerTodos(int page, int pageSize)
        {
            try
            {
                return await _context.Clientes
                    .Skip((page - 1) * pageSize)
                    .Take(pageSize)
                    .Select(c => new ClienteResponse(c.ClienteId, c.NombreApellido, c.Telefono, c.DireccionObra))
                    .ToListAsync();
            }
            catch (Exception ex)
            {
                throw new BaseDeDatosException($"Error al obtener los clientes: {ex.Message}");
            }
        }

        public async Task<ClienteResponse> ObtenerPorId(int id)
        {
            try
            {
                var cliente = await _context.Clientes.FindAsync(id);

                if (cliente == null)
                {
                    throw new RecursoNoExisteException($"No se encontró el cliente con ID {id}.");
                }

                return new ClienteResponse(cliente.ClienteId, cliente.NombreApellido, cliente.Telefono, cliente.DireccionObra);
            }
            catch (RecursoNoExisteException) { throw; }
            catch (Exception ex)
            {
                throw new BaseDeDatosException($"Error al obtener el cliente: {ex.Message}");
            }
        }

        public async Task<ClienteResponse> Crear(CrearClienteRequest dto)
        {
            try
            {
                string nombreLimpio = dto.NombreApellido.Trim();
                string telefonoLimpio = (dto.Telefono ?? string.Empty).Trim();
                string direccionLimpia = (dto.DireccionObra ?? string.Empty).Trim();

                Cliente nuevoCliente = new Cliente
                {
                    NombreApellido = nombreLimpio,
                    Telefono = telefonoLimpio,
                    DireccionObra = direccionLimpia
                };

                _context.Clientes.Add(nuevoCliente);
                await _context.SaveChangesAsync();

                int usuarioIdActual = ObtenerUsuarioIdActual();

                var extra = new List<string>();
                if (!string.IsNullOrWhiteSpace(telefonoLimpio)) extra.Add($"tel: '{telefonoLimpio}'");
                if (!string.IsNullOrWhiteSpace(direccionLimpia)) extra.Add($"obra: '{direccionLimpia}'");
                string detalleExtra = extra.Count > 0 ? $" ({string.Join(", ", extra)})" : string.Empty;

                await _bitacoraService.RegistrarAccionAsync(
                    usuarioId: usuarioIdActual,
                    accion: $"Se registró el cliente '{nombreLimpio}'{detalleExtra}.",
                    modulo: "Clientes"
                );

                await _notificacionService.EnviarNotificacionAsync(
                    usuarioId: usuarioIdActual,
                    titulo: "Cliente Registrado",
                    mensaje: $"Registraste al cliente '{nombreLimpio}' exitosamente."
                );

                return new ClienteResponse(nuevoCliente.ClienteId, nuevoCliente.NombreApellido, nuevoCliente.Telefono, nuevoCliente.DireccionObra);
            }
            catch (Exception ex)
            {
                throw new BaseDeDatosException($"Error al crear el cliente: {ex.Message}");
            }
        }

        public async Task Actualizar(int id, ActualizarClienteRequest dto)
        {
            try
            {
                var cliente = await _context.Clientes.FindAsync(id);

                if (cliente == null)
                {
                    throw new RecursoNoExisteException($"No se encontró el cliente con ID {id}.");
                }

                string nombreAnterior = cliente.NombreApellido;
                string telefonoAnterior = cliente.Telefono ?? string.Empty;
                string direccionAnterior = cliente.DireccionObra ?? string.Empty;

                string nombreNuevo = dto.NombreApellido.Trim();
                string telefonoNuevo = (dto.Telefono ?? string.Empty).Trim();
                string direccionNueva = (dto.DireccionObra ?? string.Empty).Trim();

                var cambios = new List<string>();
                if (!string.Equals(nombreAnterior, nombreNuevo, StringComparison.Ordinal))
                    cambios.Add($"nombre de '{nombreAnterior}' a '{nombreNuevo}'");
                if (!string.Equals(telefonoAnterior, telefonoNuevo, StringComparison.Ordinal))
                    cambios.Add($"teléfono de '{telefonoAnterior}' a '{telefonoNuevo}'");
                if (!string.Equals(direccionAnterior, direccionNueva, StringComparison.Ordinal))
                    cambios.Add($"dirección de obra de '{direccionAnterior}' a '{direccionNueva}'");

                cliente.NombreApellido = nombreNuevo;
                cliente.Telefono = telefonoNuevo;
                cliente.DireccionObra = direccionNueva;

                _context.Clientes.Update(cliente);
                await _context.SaveChangesAsync();

                int usuarioIdActual = ObtenerUsuarioIdActual();

                string accionBitacora = cambios.Count > 0
                    ? $"Se actualizó el cliente '{nombreNuevo}': {string.Join("; ", cambios)}."
                    : $"Se actualizó el cliente '{nombreNuevo}' sin cambios en sus datos.";

                await _bitacoraService.RegistrarAccionAsync(
                    usuarioId: usuarioIdActual,
                    accion: accionBitacora,
                    modulo: "Clientes"
                );

                await _notificacionService.EnviarNotificacionAsync(
                    usuarioId: usuarioIdActual,
                    titulo: "Cliente Actualizado",
                    mensaje: $"Actualizaste los datos del cliente '{nombreNuevo}'."
                );
            }
            catch (RecursoNoExisteException) { throw; }
            catch (Exception ex)
            {
                throw new BaseDeDatosException($"Error al actualizar el cliente: {ex.Message}");
            }
        }

        public async Task Eliminar(int id)
        {
            try
            {
                var cliente = await _context.Clientes.FindAsync(id);

                if (cliente == null)
                {
                    throw new RecursoNoExisteException($"No se encontró el cliente con ID {id}.");
                }

                bool tieneProyectos = await _context.Proyectos.AnyAsync(p => p.ClienteId == id);
                if (tieneProyectos)
                {
                    throw new DatosLlegaronErradosException($"No se puede eliminar el cliente '{cliente.NombreApellido}' porque tiene proyectos activos asociados.");
                }

                string nombreCliente = cliente.NombreApellido;

                _context.Clientes.Remove(cliente);
                await _context.SaveChangesAsync();

                int usuarioIdActual = ObtenerUsuarioIdActual();

                await _bitacoraService.RegistrarAccionAsync(
                    usuarioId: usuarioIdActual,
                    accion: $"Se eliminó al cliente '{nombreCliente}'.",
                    modulo: "Clientes"
                );

                await _notificacionService.EnviarNotificacionAsync(
                    usuarioId: usuarioIdActual,
                    titulo: "Cliente Eliminado",
                    mensaje: $"Eliminaste al cliente '{nombreCliente}'."
                );
            }
            catch (RecursoNoExisteException) { throw; }
            catch (DatosLlegaronErradosException) { throw; }
            catch (Exception ex)
            {
                throw new BaseDeDatosException($"Error al eliminar el cliente: {ex.Message}");
            }
        }
    }
}