using Microsoft.EntityFrameworkCore;
using System.Security.Claims;
using TP5_Servicios_API_REST.Data;
using TP5_Servicios_API_REST.DTOs.Medicion.Request;
using TP5_Servicios_API_REST.DTOs.Medicion.Response;
using TP5_Servicios_API_REST.Excepciones;
using TP5_Servicios_API_REST.Models;

namespace TP5_Servicios_API_REST.Services
{
    public class MedicionService
    {
        private readonly AppDbContext _context;
        private readonly BitacoraService _bitacoraService;
        private readonly NotificacionService _notificacionService;
        private readonly IHttpContextAccessor _httpContextAccessor;

        public MedicionService(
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

        private async Task<string> DescribirAmbienteAsync(int ambienteId)
        {
            var ambiente = await _context.Ambientes
                .AsNoTracking()
                .Include(a => a.Proyecto)
                .FirstOrDefaultAsync(a => a.AmbienteId == ambienteId);

            if (ambiente == null)
                return $"ambiente #{ambienteId}";

            return ambiente.Proyecto != null && !string.IsNullOrWhiteSpace(ambiente.Proyecto.NombreProyecto)
                ? $"ambiente '{ambiente.NombreAmbiente}' (proyecto '{ambiente.Proyecto.NombreProyecto}')"
                : $"ambiente '{ambiente.NombreAmbiente}'";
        }

        public async Task<List<MedicionResponse>> ObtenerTodas()
        {
            try
            {
                return await _context.Mediciones
                    .Select(m => new MedicionResponse(
                        m.MedicionId,
                        m.AmbienteId,
                        m.EtiquetaModulo,
                        m.AltoMm,
                        m.AnchoMm,
                        m.ProfundidadMm,
                        m.UbicacionModulo,
                        m.NotesModulo))
                    .ToListAsync();
            }
            catch (Exception ex)
            {
                throw new BaseDeDatosException($"Error al obtener las mediciones: {ex.Message}");
            }
        }

        public async Task<List<MedicionResponse>> ObtenerPorAmbiente(int ambienteId, int page = 1, int pageSize = 10)
        {
            try
            {
                return await _context.Mediciones
                    .Where(m => m.AmbienteId == ambienteId)
                    .Skip((page - 1) * pageSize)
                    .Take(pageSize)
                    .Select(m => new MedicionResponse(
                        m.MedicionId,
                        m.AmbienteId,
                        m.EtiquetaModulo,
                        m.AltoMm,
                        m.AnchoMm,
                        m.ProfundidadMm,
                        m.UbicacionModulo,
                        m.NotesModulo))
                    .ToListAsync();
            }
            catch (Exception ex)
            {
                throw new BaseDeDatosException($"Error al obtener las mediciones: {ex.Message}");
            }
        }

        public async Task<MedicionResponse> ObtenerPorId(int id)
        {
            try
            {
                var m = await _context.Mediciones.FindAsync(id);
                if (m == null)
                {
                    throw new RecursoNoExisteException($"No se encontró la medición con ID {id}.");
                }

                return new MedicionResponse(
                    m.MedicionId,
                    m.AmbienteId,
                    m.EtiquetaModulo,
                    m.AltoMm,
                    m.AnchoMm,
                    m.ProfundidadMm,
                    m.UbicacionModulo,
                    m.NotesModulo);
            }
            catch (RecursoNoExisteException) { throw; }
            catch (Exception ex)
            {
                throw new BaseDeDatosException($"Error al obtener la medición: {ex.Message}");
            }
        }

        public async Task<MedicionResponse> Crear(CrearMedicionRequest dto)
        {
            try
            {
                var ambienteExiste = await _context.Ambientes.AnyAsync(a => a.AmbienteId == dto.AmbienteId);
                if (!ambienteExiste)
                {
                    throw new RecursoNoExisteException("El ambiente especificado no existe.");
                }

                string etiquetaLimpia = dto.EtiquetaModulo.Trim();
                string? ubicacionLimpia = dto.UbicacionModulo?.Trim();
                string? notasLimpias = dto.NotesModulo?.Trim();

                var nuevaMedicion = new Medicion
                {
                    AmbienteId = dto.AmbienteId,
                    EtiquetaModulo = etiquetaLimpia,
                    AltoMm = dto.AltoMm,
                    AnchoMm = dto.AnchoMm,
                    ProfundidadMm = dto.ProfundidadMm,
                    UbicacionModulo = ubicacionLimpia,
                    NotesModulo = notasLimpias
                };

                _context.Mediciones.Add(nuevaMedicion);
                await _context.SaveChangesAsync();

                int usuarioIdActual = ObtenerUsuarioIdActual();
                string contextoAmbiente = await DescribirAmbienteAsync(dto.AmbienteId);
                string medidasTexto = $"{dto.AltoMm}x{dto.AnchoMm}x{dto.ProfundidadMm} mm";
                string extraUbicacion = !string.IsNullOrWhiteSpace(ubicacionLimpia) ? $", ubicación '{ubicacionLimpia}'" : string.Empty;

                await _bitacoraService.RegistrarAccionAsync(
                    usuarioId: usuarioIdActual,
                    accion: $"Se registró la medición '{etiquetaLimpia}' ({medidasTexto}{extraUbicacion}) en el {contextoAmbiente}.",
                    modulo: "Mediciones"
                );

                await _notificacionService.EnviarNotificacionAsync(
                    usuarioId: usuarioIdActual,
                    titulo: "Medición Registrada",
                    mensaje: $"Registraste la medición '{etiquetaLimpia}' ({medidasTexto}) en el {contextoAmbiente}."
                );

                return new MedicionResponse(
                    nuevaMedicion.MedicionId,
                    nuevaMedicion.AmbienteId,
                    nuevaMedicion.EtiquetaModulo,
                    nuevaMedicion.AltoMm,
                    nuevaMedicion.AnchoMm,
                    nuevaMedicion.ProfundidadMm,
                    nuevaMedicion.UbicacionModulo,
                    nuevaMedicion.NotesModulo);
            }
            catch (Exception ex) when (ex is not RecursoNoExisteException)
            {
                throw new BaseDeDatosException($"Error al registrar la medición: {ex.Message}");
            }
        }

        public async Task Actualizar(int id, ActualizarMedicionRequest dto)
        {
            try
            {
                var medicion = await _context.Mediciones.FindAsync(id);
                if (medicion == null)
                {
                    throw new RecursoNoExisteException($"No se encontró la medición con ID {id}.");
                }

                var ambienteExiste = await _context.Ambientes.AnyAsync(a => a.AmbienteId == dto.AmbienteId);
                if (!ambienteExiste)
                {
                    throw new RecursoNoExisteException("El ambiente especificado no existe.");
                }

                int ambienteIdAnterior = medicion.AmbienteId;
                string etiquetaAnterior = medicion.EtiquetaModulo;
                var altoAnterior = medicion.AltoMm;
                var anchoAnterior = medicion.AnchoMm;
                var profAnterior = medicion.ProfundidadMm;
                string ubicacionAnterior = medicion.UbicacionModulo ?? string.Empty;
                string notasAnteriores = medicion.NotesModulo ?? string.Empty;

                string etiquetaNueva = dto.EtiquetaModulo.Trim();
                string? ubicacionNueva = dto.UbicacionModulo?.Trim();
                string? notasNuevas = dto.NotesModulo?.Trim();

                var cambios = new List<string>();
                if (!string.Equals(etiquetaAnterior, etiquetaNueva, StringComparison.Ordinal))
                    cambios.Add($"módulo de '{etiquetaAnterior}' a '{etiquetaNueva}'");
                if (ambienteIdAnterior != dto.AmbienteId)
                {
                    string descAnt = await DescribirAmbienteAsync(ambienteIdAnterior);
                    string descNue = await DescribirAmbienteAsync(dto.AmbienteId);
                    cambios.Add($"ambiente de {descAnt} a {descNue}");
                }
                if (altoAnterior != dto.AltoMm || anchoAnterior != dto.AnchoMm || profAnterior != dto.ProfundidadMm)
                    cambios.Add($"medidas de {altoAnterior}x{anchoAnterior}x{profAnterior} mm a {dto.AltoMm}x{dto.AnchoMm}x{dto.ProfundidadMm} mm");
                if (!string.Equals(ubicacionAnterior, ubicacionNueva ?? string.Empty, StringComparison.Ordinal))
                    cambios.Add($"ubicación de '{(string.IsNullOrWhiteSpace(ubicacionAnterior) ? "-" : ubicacionAnterior)}' a '{(string.IsNullOrWhiteSpace(ubicacionNueva) ? "-" : ubicacionNueva)}'");
                if (!string.Equals(notasAnteriores, notasNuevas ?? string.Empty, StringComparison.Ordinal))
                    cambios.Add("notas actualizadas");

                medicion.AmbienteId = dto.AmbienteId;
                medicion.EtiquetaModulo = etiquetaNueva;
                medicion.AltoMm = dto.AltoMm;
                medicion.AnchoMm = dto.AnchoMm;
                medicion.ProfundidadMm = dto.ProfundidadMm;
                medicion.UbicacionModulo = ubicacionNueva;
                medicion.NotesModulo = notasNuevas;

                _context.Mediciones.Update(medicion);
                await _context.SaveChangesAsync();

                int usuarioIdActual = ObtenerUsuarioIdActual();
                string contextoAmbiente = await DescribirAmbienteAsync(dto.AmbienteId);

                string accionBitacora = cambios.Count > 0
                    ? $"Se actualizó la medición '{etiquetaNueva}' en el {contextoAmbiente}: {string.Join("; ", cambios)}."
                    : $"Se actualizó la medición '{etiquetaNueva}' en el {contextoAmbiente} sin cambios.";

                await _bitacoraService.RegistrarAccionAsync(
                    usuarioId: usuarioIdActual,
                    accion: accionBitacora,
                    modulo: "Mediciones"
                );

                await _notificacionService.EnviarNotificacionAsync(
                    usuarioId: usuarioIdActual,
                    titulo: "Medición Actualizada",
                    mensaje: $"Actualizaste la medición '{etiquetaNueva}' en el {contextoAmbiente}."
                );
            }
            catch (RecursoNoExisteException) { throw; }
            catch (Exception ex)
            {
                throw new BaseDeDatosException($"Error al actualizar la medición: {ex.Message}");
            }
        }

        public async Task Eliminar(int id)
        {
            try
            {
                var medicion = await _context.Mediciones.FindAsync(id);
                if (medicion == null)
                {
                    throw new RecursoNoExisteException($"No se encontró la medición con ID {id}.");
                }

                string etiquetaModulo = medicion.EtiquetaModulo;
                string contextoAmbiente = await DescribirAmbienteAsync(medicion.AmbienteId);
                string medidasTexto = $"{medicion.AltoMm}x{medicion.AnchoMm}x{medicion.ProfundidadMm} mm";

                _context.Mediciones.Remove(medicion);
                await _context.SaveChangesAsync();

                int usuarioIdActual = ObtenerUsuarioIdActual();

                await _bitacoraService.RegistrarAccionAsync(
                    usuarioId: usuarioIdActual,
                    accion: $"Se eliminó la medición '{etiquetaModulo}' ({medidasTexto}) del {contextoAmbiente}.",
                    modulo: "Mediciones"
                );

                await _notificacionService.EnviarNotificacionAsync(
                    usuarioId: usuarioIdActual,
                    titulo: "Medición Eliminada",
                    mensaje: $"Eliminaste la medición '{etiquetaModulo}' del {contextoAmbiente}."
                );
            }
            catch (RecursoNoExisteException) { throw; }
            catch (Exception ex)
            {
                throw new BaseDeDatosException($"Error al eliminar la medición: {ex.Message}");
            }
        }
    }
}