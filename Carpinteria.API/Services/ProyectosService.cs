using Carpinteria.API.DTOs.Proyecto.Request;
using Microsoft.EntityFrameworkCore;
using System.Security.Claims;
using TP5_Servicios_API_REST.Data;
using TP5_Servicios_API_REST.DTOs.Proyecto.Request;
using TP5_Servicios_API_REST.DTOs.Proyecto.Response;
using TP5_Servicios_API_REST.Excepciones;
using TP5_Servicios_API_REST.Models;

namespace TP5_Servicios_API_REST.Services
{
    public class ProyectoService
    {
        private readonly AppDbContext _context;
        private readonly BitacoraService _bitacoraService;
        private readonly NotificacionService _notificacionService;
        private readonly IHttpContextAccessor _httpContextAccessor;

        public ProyectoService(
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

        private async Task<string> ObtenerNombreClienteAsync(int clienteId)
        {
            return await _context.Clientes
                .AsNoTracking()
                .Where(c => c.ClienteId == clienteId)
                .Select(c => c.NombreApellido)
                .FirstOrDefaultAsync() ?? $"Cliente #{clienteId}";
        }

        private async Task<string> ObtenerNombreUsuarioAsync(int usuarioId)
        {
            return await _context.Usuarios
                .AsNoTracking()
                .Where(u => u.UsuarioId == usuarioId)
                .Select(u => $"{u.Nombre} {u.Apellido}".Trim())
                .FirstOrDefaultAsync() ?? $"Usuario #{usuarioId}";
        }

        private async Task<string> ObtenerNombreEstadoProyectoAsync(int estadoId)
        {
            return await _context.EstadosProyecto
                .AsNoTracking()
                .Where(e => e.EstadoId == estadoId)
                .Select(e => e.NombreEstado)
                .FirstOrDefaultAsync() ?? $"Estado #{estadoId}";
        }

        private async Task<string> ObtenerNombreEstadoTallerAsync(int estadoTallerId)
        {
            return await _context.EstadosTaller
                .AsNoTracking()
                .Where(e => e.EstadoTallerId == estadoTallerId)
                .Select(e => e.NombreEstadoTaller)
                .FirstOrDefaultAsync() ?? $"Estado taller #{estadoTallerId}";
        }

        public async Task<List<ProyectoListadoResponse>> ObtenerTodos(int page = 1, int pageSize = 10)
        {
            try
            {
                return await _context.Proyectos
                    .Include(p => p.Cliente)
                    .Include(p => p.Usuario)
                    .Include(p => p.EstadoProyecto)
                    .Include(p => p.EstadoTaller)
                    .Skip((page - 1) * pageSize)
                    .Take(pageSize)
                    .Select(p => new ProyectoListadoResponse(
                        p.ProyectoId,
                        p.NombreProyecto,
                        p.ClienteId,
                        p.Cliente != null ? p.Cliente.NombreApellido : "Sin cliente",
                        p.UsuarioId,
                        p.Usuario != null ? $"{p.Usuario.Nombre} {p.Usuario.Apellido}" : "Sin asignar",
                        p.EstadoId,
                        p.EstadoProyecto != null ? p.EstadoProyecto.NombreEstado : "Sin estado",
                        p.EstadoTallerId,
                        p.EstadoTaller != null ? p.EstadoTaller.NombreEstadoTaller : "Sin estado de taller",
                        p.FechaCreacion))
                    .ToListAsync();
            }
            catch (Exception ex)
            {
                throw new BaseDeDatosException($"Error al obtener los proyectos: {ex.Message}");
            }
        }

        public async Task<ProyectoResponse> ObtenerPorId(int id)
        {
            try
            {
                var proyecto = await _context.Proyectos
                    .Include(p => p.Cliente)
                    .Include(p => p.Usuario)
                    .Include(p => p.EstadoProyecto)
                    .Include(p => p.EstadoTaller)
                    .FirstOrDefaultAsync(p => p.ProyectoId == id);

                if (proyecto == null)
                {
                    throw new RecursoNoExisteException($"No se encontró el proyecto con ID {id}.");
                }

                return new ProyectoResponse(
                    proyecto.ProyectoId,
                    proyecto.ClienteId,
                    proyecto.Cliente?.NombreApellido,
                    proyecto.UsuarioId,
                    $"{proyecto.Usuario?.Nombre} {proyecto.Usuario?.Apellido}",
                    proyecto.NombreProyecto,
                    proyecto.EstadoId,
                    proyecto.EstadoProyecto?.NombreEstado,
                    proyecto.EstadoTaller?.NombreEstadoTaller,
                    proyecto.Observaciones,
                    proyecto.FechaCreacion);
            }
            catch (RecursoNoExisteException) { throw; }
            catch (Exception ex)
            {
                throw new BaseDeDatosException($"Error al obtener el proyecto: {ex.Message}");
            }
        }

        public async Task<ProyectoListadoResponse> Crear(CrearProyectoRequest dto)
        {
            try
            {
                var cliente = await _context.Clientes.FirstOrDefaultAsync(c => c.ClienteId == dto.ClienteId);
                if (cliente == null)
                {
                    throw new RecursoNoExisteException($"El cliente con ID {dto.ClienteId} no existe.");
                }

                bool usuarioExiste = await _context.Usuarios.AnyAsync(u => u.UsuarioId == dto.UsuarioId);
                if (!usuarioExiste)
                {
                    throw new RecursoNoExisteException($"El usuario responsable con ID {dto.UsuarioId} no existe.");
                }

                var estadoProyecto = await _context.EstadosProyecto.FirstOrDefaultAsync(e => e.EstadoId == dto.EstadoId);
                if (estadoProyecto == null)
                {
                    throw new RecursoNoExisteException($"El estado de proyecto con ID {dto.EstadoId} no existe.");
                }

                var estadoTallerEnEspera = await _context.EstadosTaller
                    .FirstOrDefaultAsync(e => e.NombreEstadoTaller == "En espera");

                int estadoTallerIdDefault = estadoTallerEnEspera != null ? estadoTallerEnEspera.EstadoTallerId : 1;
                string nombreLimpio = dto.NombreProyecto.Trim();

                Proyecto nuevoProyecto = new Proyecto
                {
                    ClienteId = dto.ClienteId,
                    UsuarioId = dto.UsuarioId,
                    NombreProyecto = nombreLimpio,
                    EstadoId = dto.EstadoId,
                    EstadoTallerId = estadoTallerIdDefault,
                    Observaciones = dto.Observaciones?.Trim(),
                    FechaCreacion = DateTime.Now
                };

                _context.Proyectos.Add(nuevoProyecto);
                await _context.SaveChangesAsync();

                HistorialProyecto historial = new HistorialProyecto
                {
                    ProyectoId = nuevoProyecto.ProyectoId,
                    EstadoId = dto.EstadoId,
                    FechaCambio = DateTime.Now
                };
                _context.HistorialProyectos.Add(historial);
                await _context.SaveChangesAsync();

                await _context.Entry(nuevoProyecto).Reference(p => p.Cliente!).LoadAsync();
                await _context.Entry(nuevoProyecto).Reference(p => p.Usuario!).LoadAsync();
                await _context.Entry(nuevoProyecto).Reference(p => p.EstadoProyecto!).LoadAsync();
                await _context.Entry(nuevoProyecto).Reference(p => p.EstadoTaller!).LoadAsync();

                int usuarioIdActual = ObtenerUsuarioIdActual();

                await _bitacoraService.RegistrarAccionAsync(
                    usuarioId: usuarioIdActual,
                    accion: $"Se creó el proyecto '{nombreLimpio}' para el cliente '{cliente.NombreApellido}' (estado: '{estadoProyecto.NombreEstado}').",
                    modulo: "Proyectos"
                );

                await _notificacionService.EnviarNotificacionAsync(
                    usuarioId: usuarioIdActual,
                    titulo: "Proyecto Creado",
                    mensaje: $"Creaste el proyecto '{nombreLimpio}' exitosamente."
                );

                return new ProyectoListadoResponse(
                    nuevoProyecto.ProyectoId,
                    nuevoProyecto.NombreProyecto,
                    nuevoProyecto.ClienteId,
                    nuevoProyecto.Cliente?.NombreApellido ?? "",
                    nuevoProyecto.UsuarioId,
                    nuevoProyecto.Usuario != null ? $"{nuevoProyecto.Usuario.Nombre} {nuevoProyecto.Usuario.Apellido}" : "",
                    nuevoProyecto.EstadoId,
                    nuevoProyecto.EstadoProyecto?.NombreEstado ?? "",
                    nuevoProyecto.EstadoTallerId,
                    nuevoProyecto.EstadoTaller?.NombreEstadoTaller ?? "",
                    nuevoProyecto.FechaCreacion);
            }
            catch (RecursoNoExisteException) { throw; }
            catch (DbUpdateException ex)
            {
                string mensajeInner = ex.InnerException != null ? ex.InnerException.Message : ex.Message;
                throw new BaseDeDatosException($"Error exacto de Base de Datos: {mensajeInner}");
            }
            catch (Exception ex)
            {
                throw new BaseDeDatosException($"Error al crear el proyecto: {ex.Message}");
            }
        }

        public async Task Actualizar(int id, ActualizarProyectoRequest dto)
        {
            try
            {
                var proyecto = await _context.Proyectos.FindAsync(id);

                if (proyecto == null)
                {
                    throw new RecursoNoExisteException($"No se encontró el proyecto con ID {id}.");
                }

                if (proyecto.EstadoId != dto.EstadoId)
                {
                    bool estadoExiste = await _context.EstadosProyecto.AnyAsync(e => e.EstadoId == dto.EstadoId);
                    if (!estadoExiste)
                    {
                        throw new RecursoNoExisteException($"El nuevo estado con ID {dto.EstadoId} no existe.");
                    }

                    HistorialProyecto historial = new HistorialProyecto
                    {
                        ProyectoId = id,
                        EstadoId = dto.EstadoId,
                        FechaCambio = DateTime.Now
                    };
                    _context.HistorialProyectos.Add(historial);
                }

                string nombreAnterior = proyecto.NombreProyecto;
                int clienteIdAnterior = proyecto.ClienteId;
                int usuarioIdAnterior = proyecto.UsuarioId;
                int estadoIdAnterior = proyecto.EstadoId;
                int estadoTallerIdAnterior = proyecto.EstadoTallerId;
                string observacionesAnteriores = proyecto.Observaciones ?? string.Empty;

                string nombreNuevo = dto.NombreProyecto.Trim();
                string? observacionesNuevas = dto.Observaciones?.Trim();

                var cambios = new List<string>();
                if (!string.Equals(nombreAnterior, nombreNuevo, StringComparison.Ordinal))
                    cambios.Add($"nombre de '{nombreAnterior}' a '{nombreNuevo}'");
                if (clienteIdAnterior != dto.ClienteId)
                    cambios.Add($"cliente de '{await ObtenerNombreClienteAsync(clienteIdAnterior)}' a '{await ObtenerNombreClienteAsync(dto.ClienteId)}'");
                if (usuarioIdAnterior != dto.UsuarioId)
                    cambios.Add($"responsable de '{await ObtenerNombreUsuarioAsync(usuarioIdAnterior)}' a '{await ObtenerNombreUsuarioAsync(dto.UsuarioId)}'");
                if (estadoIdAnterior != dto.EstadoId)
                    cambios.Add($"estado de '{await ObtenerNombreEstadoProyectoAsync(estadoIdAnterior)}' a '{await ObtenerNombreEstadoProyectoAsync(dto.EstadoId)}'");
                if (estadoTallerIdAnterior != dto.EstadoTallerId)
                    cambios.Add($"estado de taller de '{await ObtenerNombreEstadoTallerAsync(estadoTallerIdAnterior)}' a '{await ObtenerNombreEstadoTallerAsync(dto.EstadoTallerId)}'");
                if (!string.Equals(observacionesAnteriores, observacionesNuevas ?? string.Empty, StringComparison.Ordinal))
                    cambios.Add("observaciones actualizadas");

                proyecto.NombreProyecto = nombreNuevo;
                proyecto.ClienteId = dto.ClienteId;
                proyecto.UsuarioId = dto.UsuarioId;
                proyecto.EstadoId = dto.EstadoId;
                proyecto.EstadoTallerId = dto.EstadoTallerId;
                proyecto.Observaciones = observacionesNuevas;

                _context.Proyectos.Update(proyecto);
                await _context.SaveChangesAsync();

                int usuarioIdActual = ObtenerUsuarioIdActual();

                string accionBitacora = cambios.Count > 0
                    ? $"Se actualizó el proyecto '{nombreNuevo}': {string.Join("; ", cambios)}."
                    : $"Se actualizó el proyecto '{nombreNuevo}' sin cambios en sus datos.";

                await _bitacoraService.RegistrarAccionAsync(
                    usuarioId: usuarioIdActual,
                    accion: accionBitacora,
                    modulo: "Proyectos"
                );

                await _notificacionService.EnviarNotificacionAsync(
                    usuarioId: usuarioIdActual,
                    titulo: "Proyecto Actualizado",
                    mensaje: $"Actualizaste el proyecto '{nombreNuevo}'."
                );
            }
            catch (RecursoNoExisteException) { throw; }
            catch (DbUpdateException ex)
            {
                string mensajeInner = ex.InnerException != null ? ex.InnerException.Message : ex.Message;
                throw new BaseDeDatosException($"Error exacto de Base de Datos: {mensajeInner}");
            }
            catch (Exception ex)
            {
                throw new BaseDeDatosException($"Error al actualizar el proyecto: {ex.Message}");
            }
        }

        public async Task Eliminar(int id)
        {
            try
            {
                var proyecto = await _context.Proyectos
                    .Include(p => p.Ambientes)
                    .Include(p => p.Cliente)
                    .FirstOrDefaultAsync(p => p.ProyectoId == id);

                if (proyecto == null)
                {
                    throw new RecursoNoExisteException($"No se encontró el proyecto con ID {id}.");
                }

                string nombreProyecto = proyecto.NombreProyecto;
                string nombreCliente = proyecto.Cliente?.NombreApellido ?? $"Cliente #{proyecto.ClienteId}";
                int cantidadAmbientes = proyecto.Ambientes.Count;

                _context.Proyectos.Remove(proyecto);
                await _context.SaveChangesAsync();

                int usuarioIdActual = ObtenerUsuarioIdActual();

                string detalleAmbientes = cantidadAmbientes > 0
                    ? $" (incluía {cantidadAmbientes} ambiente(s))"
                    : string.Empty;

                await _bitacoraService.RegistrarAccionAsync(
                    usuarioId: usuarioIdActual,
                    accion: $"Se eliminó el proyecto '{nombreProyecto}' del cliente '{nombreCliente}'{detalleAmbientes}.",
                    modulo: "Proyectos"
                );

                await _notificacionService.EnviarNotificacionAsync(
                    usuarioId: usuarioIdActual,
                    titulo: "Proyecto Eliminado",
                    mensaje: $"Eliminaste el proyecto '{nombreProyecto}'."
                );
            }
            catch (RecursoNoExisteException) { throw; }
            catch (DbUpdateException ex)
            {
                string mensajeInner = ex.InnerException != null ? ex.InnerException.Message : ex.Message;
                throw new BaseDeDatosException($"Error de base de datos al eliminar: {mensajeInner}");
            }
            catch (Exception ex)
            {
                throw new BaseDeDatosException($"Error al eliminar el proyecto: {ex.Message}");
            }
        }
    }
}