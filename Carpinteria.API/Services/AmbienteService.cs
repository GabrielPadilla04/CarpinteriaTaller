using Microsoft.EntityFrameworkCore;
using System.Security.Claims;
using TP5_Servicios_API_REST.Data;
using TP5_Servicios_API_REST.DTOs.Ambiente.Request;
using TP5_Servicios_API_REST.DTOs.Ambiente.Response;
using TP5_Servicios_API_REST.Excepciones;
using TP5_Servicios_API_REST.Models;

namespace TP5_Servicios_API_REST.Services
{
    public class AmbienteService
    {
        private readonly AppDbContext _context;
        private readonly BitacoraService _bitacoraService;
        private readonly NotificacionService _notificacionService;
        private readonly IHttpContextAccessor _httpContextAccessor;

        public AmbienteService(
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

        public async Task<List<AmbienteResponse>> ObtenerTodos()
        {
            try
            {
                return await _context.Ambientes
                    .Select(a => new AmbienteResponse(
                        a.AmbienteId,
                        a.ProyectoId,
                        a.NombreAmbiente))
                    .ToListAsync();
            }
            catch (Exception ex)
            {
                throw new BaseDeDatosException($"Error al obtener los ambientes: {ex.Message}");
            }
        }

        public async Task<AmbienteResponse> ObtenerPorId(int id)
        {
            try
            {
                var ambiente = await _context.Ambientes.FindAsync(id);

                if (ambiente == null)
                {
                    throw new RecursoNoExisteException($"No se encontró el ambiente con ID {id}.");
                }

                return new AmbienteResponse(
                    ambiente.AmbienteId,
                    ambiente.ProyectoId,
                    ambiente.NombreAmbiente);
            }
            catch (RecursoNoExisteException) { throw; }
            catch (Exception ex)
            {
                throw new BaseDeDatosException($"Error al obtener el ambiente: {ex.Message}");
            }
        }

        public async Task<AmbienteResponse> Crear(CrearAmbienteRequest dto)
        {
            try
            {
                var proyecto = await _context.Proyectos
                    .FirstOrDefaultAsync(p => p.ProyectoId == dto.ProyectoId);

                if (proyecto == null)
                {
                    throw new RecursoNoExisteException($"El proyecto con ID {dto.ProyectoId} no existe.");
                }

                string nombreLimpio = dto.NombreAmbiente.Trim();

                Ambiente nuevoAmbiente = new Ambiente
                {
                    ProyectoId = dto.ProyectoId,
                    NombreAmbiente = nombreLimpio
                };

                _context.Ambientes.Add(nuevoAmbiente);
                await _context.SaveChangesAsync();

                int usuarioIdActual = ObtenerUsuarioIdActual();

                await _bitacoraService.RegistrarAccionAsync(
                    usuarioId: usuarioIdActual,
                    accion: $"Se creó el ambiente '{nombreLimpio}' en el proyecto '{proyecto.NombreProyecto}'.",
                    modulo: "Ambientes"
                );

                await _notificacionService.EnviarNotificacionAsync(
                    usuarioId: usuarioIdActual,
                    titulo: "Ambiente Creado",
                    mensaje: $"Creaste el ambiente '{nombreLimpio}' en el proyecto '{proyecto.NombreProyecto}'."
                );

                return new AmbienteResponse(
                    nuevoAmbiente.AmbienteId,
                    nuevoAmbiente.ProyectoId,
                    nuevoAmbiente.NombreAmbiente);
            }
            catch (RecursoNoExisteException) { throw; }
            catch (Exception ex)
            {
                throw new BaseDeDatosException($"Error al crear el ambiente: {ex.Message}");
            }
        }

        public async Task Actualizar(int id, ActualizarAmbienteRequest dto)
        {
            try
            {
                var ambiente = await _context.Ambientes.FindAsync(id);
                if (ambiente == null)
                {
                    throw new RecursoNoExisteException($"No se encontró el ambiente con ID {id}.");
                }

                var proyecto = await _context.Proyectos
                    .FirstOrDefaultAsync(p => p.ProyectoId == dto.ProyectoId);

                if (proyecto == null)
                {
                    throw new RecursoNoExisteException($"El proyecto con ID {dto.ProyectoId} no existe.");
                }

                string nombreAnterior = ambiente.NombreAmbiente;
                string nombreNuevo = dto.NombreAmbiente.Trim();

                ambiente.ProyectoId = dto.ProyectoId;
                ambiente.NombreAmbiente = nombreNuevo;

                _context.Ambientes.Update(ambiente);
                await _context.SaveChangesAsync();

                int usuarioIdActual = ObtenerUsuarioIdActual();

                string detalleCambio = !string.Equals(nombreAnterior, nombreNuevo, StringComparison.OrdinalIgnoreCase)
                    ? $"Se corrigió el nombre del ambiente de '{nombreAnterior}' a '{nombreNuevo}' en el proyecto '{proyecto.NombreProyecto}'."
                    : $"Se actualizó el ambiente '{nombreNuevo}' en el proyecto '{proyecto.NombreProyecto}'.";

                await _bitacoraService.RegistrarAccionAsync(
                    usuarioId: usuarioIdActual,
                    accion: detalleCambio,
                    modulo: "Ambientes"
                );

                await _notificacionService.EnviarNotificacionAsync(
                    usuarioId: usuarioIdActual,
                    titulo: "Ambiente Actualizado",
                    mensaje: detalleCambio
                );
            }
            catch (RecursoNoExisteException) { throw; }
            catch (Exception ex)
            {
                throw new BaseDeDatosException($"Error al actualizar el ambiente: {ex.Message}");
            }
        }

        public async Task Eliminar(int id)
        {
            try
            {
                var ambiente = await _context.Ambientes.FindAsync(id);
                if (ambiente == null)
                {
                    throw new RecursoNoExisteException($"No se encontró el ambiente con ID {id}.");
                }

                bool tieneMediciones = await _context.Mediciones.AnyAsync(m => m.AmbienteId == id);
                if (tieneMediciones)
                {
                    throw new BaseDeDatosException($"No se puede eliminar el ambiente '{ambiente.NombreAmbiente}' porque tiene mediciones asignadas.");
                }

                string nombreAmbiente = ambiente.NombreAmbiente;
                string nombreProyecto = await _context.Proyectos
                    .Where(p => p.ProyectoId == ambiente.ProyectoId)
                    .Select(p => p.NombreProyecto)
                    .FirstOrDefaultAsync() ?? $"Proyecto #{ambiente.ProyectoId}";

                _context.Ambientes.Remove(ambiente);
                await _context.SaveChangesAsync();

                int usuarioIdActual = ObtenerUsuarioIdActual();

                await _bitacoraService.RegistrarAccionAsync(
                    usuarioId: usuarioIdActual,
                    accion: $"Se eliminó el ambiente '{nombreAmbiente}' del proyecto '{nombreProyecto}'.",
                    modulo: "Ambientes"
                );

                await _notificacionService.EnviarNotificacionAsync(
                    usuarioId: usuarioIdActual,
                    titulo: "Ambiente Eliminado",
                    mensaje: $"Eliminaste el ambiente '{nombreAmbiente}' del proyecto '{nombreProyecto}'."
                );
            }
            catch (RecursoNoExisteException) { throw; }
            catch (Exception ex)
            {
                throw new BaseDeDatosException($"Error al eliminar el ambiente: {ex.Message}");
            }
        }
    }
}