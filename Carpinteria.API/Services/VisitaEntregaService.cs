using Microsoft.EntityFrameworkCore;
using System.Security.Claims;
using TP5_Servicios_API_REST.Data;
using TP5_Servicios_API_REST.DTOs.VisitaEntrega.Request;
using TP5_Servicios_API_REST.DTOs.VisitaEntrega.Response;
using TP5_Servicios_API_REST.Excepciones;
using TP5_Servicios_API_REST.Models;

namespace TP5_Servicios_API_REST.Services
{
    public class VisitaEntregaService
    {
        private readonly AppDbContext _context;
        private readonly BitacoraService _bitacoraService;
        private readonly NotificacionService _notificacionService;
        private readonly IHttpContextAccessor _httpContextAccessor;

        public VisitaEntregaService(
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

        private async Task<string> ObtenerNombreUsuarioAsync(int usuarioId)
        {
            return await _context.Usuarios
                .AsNoTracking()
                .Where(u => u.UsuarioId == usuarioId)
                .Select(u => $"{u.Nombre} {u.Apellido}".Trim())
                .FirstOrDefaultAsync() ?? $"Usuario #{usuarioId}";
        }

        private static string DescribirEstado(bool? concretada, string? motivo)
        {
            if (concretada == true)
                return "Concretada";

            if (concretada == false)
            {
                var motivoLimpio = string.IsNullOrWhiteSpace(motivo) ? null : motivo.Trim();
                return motivoLimpio is not null
                    ? $"No concretada (Motivo: '{motivoLimpio}')"
                    : "No concretada";
            }

            return "Pendiente";
        }

        public async Task<List<VisitaEntregaListadoResponse>> ObtenerTodos(int page = 1, int pageSize = 10)
        {
            try
            {
                if (page < 1) page = 1;
                if (pageSize < 1) pageSize = 10;

                return await _context.VisitasEntregas
                    .AsNoTracking()
                    .Include(v => v.Proyecto)
                    .Include(v => v.Usuario)
                    .OrderByDescending(v => v.Fecha)
                    .ThenBy(v => v.HoraInicio)
                    .ThenByDescending(v => v.VisitaId)
                    .Skip((page - 1) * pageSize)
                    .Take(pageSize)
                    .Select(v => new VisitaEntregaListadoResponse(
                        v.VisitaId,
                        v.Proyecto != null ? v.Proyecto.NombreProyecto : "Sin proyecto",
                        v.Usuario != null ? $"{v.Usuario.Nombre} {v.Usuario.Apellido}" : "Sin asignar",
                        v.TipoEvento,
                        v.Fecha,
                        v.HoraInicio,
                        v.HoraFin,
                        v.Concretada,
                        v.MotivoNoConcretada))
                    .ToListAsync();
            }
            catch (Exception ex)
            {
                throw new BaseDeDatosException($"Error al obtener las visitas y entregas de la agenda: {ex.Message}");
            }
        }

        public async Task<VisitaEntregaResponse> ObtenerPorId(int id)
        {
            try
            {
                var visita = await _context.VisitasEntregas
                    .AsNoTracking()
                    .Include(v => v.Proyecto)
                    .Include(v => v.Usuario)
                    .FirstOrDefaultAsync(v => v.VisitaId == id);

                if (visita == null)
                {
                    throw new RecursoNoExisteException($"No se encontró la visita/entrega con ID {id}.");
                }

                return new VisitaEntregaResponse(
                    visita.VisitaId,
                    visita.ProyectoId,
                    visita.Proyecto?.NombreProyecto,
                    visita.UsuarioId,
                    $"{visita.Usuario?.Nombre} {visita.Usuario?.Apellido}".Trim(),
                    visita.TipoEvento,
                    visita.Fecha,
                    visita.HoraInicio,
                    visita.HoraFin,
                    visita.Concretada,
                    visita.MotivoNoConcretada);
            }
            catch (RecursoNoExisteException) { throw; }
            catch (Exception ex)
            {
                throw new BaseDeDatosException($"Error al obtener el detalle de la visita: {ex.Message}");
            }
        }

        public async Task<VisitaEntregaListadoResponse> Crear(CrearVisitaEntregaRequest dto)
        {
            try
            {
                if (dto.HoraFin <= dto.HoraInicio)
                {
                    throw new BaseDeDatosException("La hora de fin debe ser posterior a la hora de inicio.");
                }

                var proyecto = await _context.Proyectos
                    .FirstOrDefaultAsync(p => p.ProyectoId == dto.ProyectoId);

                if (proyecto == null)
                {
                    throw new RecursoNoExisteException($"El proyecto con ID {dto.ProyectoId} no existe.");
                }

                var usuario = await _context.Usuarios
                    .FirstOrDefaultAsync(u => u.UsuarioId == dto.UsuarioId);

                if (usuario == null)
                {
                    throw new RecursoNoExisteException($"El operario encargado con ID {dto.UsuarioId} no existe.");
                }

                string tipoEventoLimpio = dto.TipoEvento.Trim();
                string? motivoLimpio = dto.Concretada == false && !string.IsNullOrWhiteSpace(dto.MotivoNoConcretada)
                    ? dto.MotivoNoConcretada.Trim()
                    : null;

                VisitaEntrega nuevaVisita = new VisitaEntrega
                {
                    ProyectoId = dto.ProyectoId,
                    UsuarioId = dto.UsuarioId,
                    TipoEvento = tipoEventoLimpio,
                    Fecha = dto.Fecha,
                    HoraInicio = dto.HoraInicio,
                    HoraFin = dto.HoraFin,
                    Concretada = dto.Concretada,
                    MotivoNoConcretada = motivoLimpio
                };

                _context.VisitasEntregas.Add(nuevaVisita);
                await _context.SaveChangesAsync();

                int usuarioIdActual = ObtenerUsuarioIdActual();
                string tipoMinuscula = tipoEventoLimpio.ToLowerInvariant();
                string encargado = $"{usuario.Nombre} {usuario.Apellido}".Trim();
                string sufijoEstado = dto.Concretada.HasValue
                    ? $" Estado inicial: '{DescribirEstado(dto.Concretada, motivoLimpio)}'."
                    : string.Empty;

                string mensajeLog = $"Se agendó la {tipoMinuscula} para el proyecto '{proyecto.NombreProyecto}' el {dto.Fecha:dd/MM/yyyy} de {dto.HoraInicio:HH\\:mm} a {dto.HoraFin:HH\\:mm} (encargado: {encargado}).{sufijoEstado}";

                await _bitacoraService.RegistrarAccionAsync(
                    usuarioId: usuarioIdActual,
                    accion: mensajeLog,
                    modulo: "VisitasEntregas"
                );

                await _notificacionService.EnviarNotificacionAsync(
                    usuarioId: usuarioIdActual,
                    titulo: "Visita/Entrega Programada",
                    mensaje: mensajeLog
                );

                return new VisitaEntregaListadoResponse(
                    nuevaVisita.VisitaId,
                    proyecto.NombreProyecto,
                    encargado,
                    nuevaVisita.TipoEvento,
                    nuevaVisita.Fecha,
                    nuevaVisita.HoraInicio,
                    nuevaVisita.HoraFin,
                    nuevaVisita.Concretada,
                    nuevaVisita.MotivoNoConcretada);
            }
            catch (RecursoNoExisteException) { throw; }
            catch (BaseDeDatosException) { throw; }
            catch (DbUpdateException ex)
            {
                string mensajeInner = ex.InnerException != null ? ex.InnerException.Message : ex.Message;
                throw new BaseDeDatosException($"Error exacto de Base de Datos: {mensajeInner}");
            }
            catch (Exception ex)
            {
                throw new BaseDeDatosException($"Error al programar la visita/entrega: {ex.Message}");
            }
        }

        public async Task Actualizar(int id, ActualizarVisitaEntregaRequest dto)
        {
            try
            {
                if (dto.HoraFin <= dto.HoraInicio)
                {
                    throw new BaseDeDatosException("La hora de fin debe ser posterior a la hora de inicio.");
                }

                var visita = await _context.VisitasEntregas
                    .Include(v => v.Proyecto)
                    .FirstOrDefaultAsync(v => v.VisitaId == id);

                if (visita == null)
                {
                    throw new RecursoNoExisteException($"No se encontró la visita/entrega con ID {id}.");
                }

                var proyecto = await _context.Proyectos
                    .FirstOrDefaultAsync(p => p.ProyectoId == dto.ProyectoId);

                if (proyecto == null)
                {
                    throw new RecursoNoExisteException($"El proyecto con ID {dto.ProyectoId} no existe.");
                }

                bool usuarioExiste = await _context.Usuarios.AnyAsync(u => u.UsuarioId == dto.UsuarioId);
                if (!usuarioExiste)
                {
                    throw new RecursoNoExisteException($"El operario con ID {dto.UsuarioId} no existe.");
                }

                int proyectoIdAnterior = visita.ProyectoId;
                int usuarioIdAnterior = visita.UsuarioId;
                string tipoEventoAnterior = visita.TipoEvento;
                var fechaAnterior = visita.Fecha;
                var horaInicioAnterior = visita.HoraInicio;
                var horaFinAnterior = visita.HoraFin;
                bool? concretadaAnterior = visita.Concretada;
                string? motivoAnterior = visita.MotivoNoConcretada;

                string tipoEventoNuevo = dto.TipoEvento.Trim();
                string? motivoNuevo = dto.Concretada == false && !string.IsNullOrWhiteSpace(dto.MotivoNoConcretada)
                    ? dto.MotivoNoConcretada.Trim()
                    : null;

                var cambios = new List<string>();
                if (proyectoIdAnterior != dto.ProyectoId)
                    cambios.Add($"proyecto a '{proyecto.NombreProyecto}'");
                if (!string.Equals(tipoEventoAnterior?.Trim(), tipoEventoNuevo, StringComparison.OrdinalIgnoreCase))
                    cambios.Add($"tipo de '{tipoEventoAnterior}' a '{tipoEventoNuevo}'");
                if (fechaAnterior != dto.Fecha || horaInicioAnterior != dto.HoraInicio || horaFinAnterior != dto.HoraFin)
                    cambios.Add($"horario de {fechaAnterior:dd/MM/yyyy} ({horaInicioAnterior:HH\\:mm}-{horaFinAnterior:HH\\:mm}) a {dto.Fecha:dd/MM/yyyy} ({dto.HoraInicio:HH\\:mm}-{dto.HoraFin:HH\\:mm})");
                if (usuarioIdAnterior != dto.UsuarioId)
                    cambios.Add($"encargado de '{await ObtenerNombreUsuarioAsync(usuarioIdAnterior)}' a '{await ObtenerNombreUsuarioAsync(dto.UsuarioId)}'");

                bool cambioEstado =
                    concretadaAnterior != dto.Concretada ||
                    !string.Equals(motivoAnterior?.Trim(), motivoNuevo, StringComparison.Ordinal);

                if (cambioEstado)
                    cambios.Add($"estado de '{DescribirEstado(concretadaAnterior, motivoAnterior)}' a '{DescribirEstado(dto.Concretada, motivoNuevo)}'");

                visita.ProyectoId = dto.ProyectoId;
                visita.UsuarioId = dto.UsuarioId;
                visita.TipoEvento = tipoEventoNuevo;
                visita.Fecha = dto.Fecha;
                visita.HoraInicio = dto.HoraInicio;
                visita.HoraFin = dto.HoraFin;
                visita.Concretada = dto.Concretada;
                visita.MotivoNoConcretada = motivoNuevo;

                _context.VisitasEntregas.Update(visita);
                await _context.SaveChangesAsync();

                int usuarioIdActual = ObtenerUsuarioIdActual();
                string tipoMinuscula = tipoEventoNuevo.ToLowerInvariant();
                string mensajeLog = cambios.Count > 0
                    ? $"Se actualizó la {tipoMinuscula} del proyecto '{proyecto.NombreProyecto}': {string.Join("; ", cambios)}."
                    : $"Se actualizó la {tipoMinuscula} del proyecto '{proyecto.NombreProyecto}' sin cambios.";

                await _bitacoraService.RegistrarAccionAsync(
                    usuarioId: usuarioIdActual,
                    accion: mensajeLog,
                    modulo: "VisitasEntregas"
                );

                await _notificacionService.EnviarNotificacionAsync(
                    usuarioId: usuarioIdActual,
                    titulo: cambioEstado ? "Estado de Visita/Entrega Actualizado" : "Visita/Entrega Actualizada",
                    mensaje: mensajeLog
                );
            }
            catch (RecursoNoExisteException) { throw; }
            catch (BaseDeDatosException) { throw; }
            catch (DbUpdateException ex)
            {
                string mensajeInner = ex.InnerException != null ? ex.InnerException.Message : ex.Message;
                throw new BaseDeDatosException($"Error exacto de Base de Datos: {mensajeInner}");
            }
            catch (Exception ex)
            {
                throw new BaseDeDatosException($"Error al actualizar la visita/entrega: {ex.Message}");
            }
        }

        public async Task Eliminar(int id)
        {
            try
            {
                var visita = await _context.VisitasEntregas
                    .Include(v => v.Proyecto)
                    .FirstOrDefaultAsync(v => v.VisitaId == id);

                if (visita == null)
                {
                    throw new RecursoNoExisteException($"No se encontró la visita/entrega con ID {id}.");
                }

                string tipoMinuscula = visita.TipoEvento.ToLowerInvariant();
                string nombreProyecto = visita.Proyecto?.NombreProyecto ?? $"Proyecto #{visita.ProyectoId}";
                string fechaTexto = visita.Fecha.ToString("dd/MM/yyyy");
                string horarioTexto = $"{visita.HoraInicio:HH\\:mm} a {visita.HoraFin:HH\\:mm}";

                _context.VisitasEntregas.Remove(visita);
                await _context.SaveChangesAsync();

                int usuarioIdActual = ObtenerUsuarioIdActual();
                string mensajeLog = $"Se quitó de la agenda la {tipoMinuscula} del proyecto '{nombreProyecto}' ({fechaTexto}, {horarioTexto}).";

                await _bitacoraService.RegistrarAccionAsync(
                    usuarioId: usuarioIdActual,
                    accion: mensajeLog,
                    modulo: "VisitasEntregas"
                );

                await _notificacionService.EnviarNotificacionAsync(
                    usuarioId: usuarioIdActual,
                    titulo: "Visita/Entrega Eliminada",
                    mensaje: mensajeLog
                );
            }
            catch (RecursoNoExisteException) { throw; }
            catch (Exception ex)
            {
                throw new BaseDeDatosException($"Error al eliminar la visita/entrega de la agenda: {ex.Message}");
            }
        }
    }
}