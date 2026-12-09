using Microsoft.EntityFrameworkCore;
using System.Security.Claims;
using TP5_Servicios_API_REST.Data;
using TP5_Servicios_API_REST.DTOs.ProyectoMaterial.Request;
using TP5_Servicios_API_REST.DTOs.ProyectoMaterial.Response;
using TP5_Servicios_API_REST.Excepciones;
using TP5_Servicios_API_REST.Models;

namespace TP5_Servicios_API_REST.Services
{
    public class ProyectoMaterialService
    {
        private readonly AppDbContext _context;
        private readonly BitacoraService _bitacoraService;
        private readonly NotificacionService _notificacionService;
        private readonly IHttpContextAccessor _httpContextAccessor;

        public ProyectoMaterialService(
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

        private async Task<string> ObtenerNombreProyectoAsync(int proyectoId)
        {
            return await _context.Proyectos
                .AsNoTracking()
                .Where(p => p.ProyectoId == proyectoId)
                .Select(p => p.NombreProyecto)
                .FirstOrDefaultAsync() ?? $"Proyecto #{proyectoId}";
        }

        public async Task<List<ProyectoMaterialResponse>> ObtenerPorProyecto(int proyectoId)
        {
            try
            {
                var existeProyecto = await _context.Proyectos.AnyAsync(p => p.ProyectoId == proyectoId);
                if (!existeProyecto)
                {
                    throw new RecursoNoExisteException($"No se encontró el proyecto con ID {proyectoId}.");
                }

                return await _context.ProyectosMateriales
                    .Where(pm => pm.ProyectoId == proyectoId)
                    .Include(pm => pm.Material)
                    .Select(pm => new ProyectoMaterialResponse(
                        pm.ProyectoId,
                        pm.MaterialId,
                        pm.Material.NombreColorDiseno,
                        pm.Material.MarcaProveedor,
                        pm.Material.Acabado ?? "Sin especificar",
                        pm.Cantidad))
                    .ToListAsync();
            }
            catch (RecursoNoExisteException) { throw; }
            catch (Exception ex)
            {
                throw new BaseDeDatosException($"Error al obtener los materiales del proyecto: {ex.Message}");
            }
        }

        public async Task<ProyectoMaterialResponse> AsignarMaterial(AsignarMaterialProyectoRequest dto)
        {
            try
            {
                if (dto.Cantidad <= 0)
                {
                    throw new DatosLlegaronErradosException("La cantidad debe ser mayor a 0.");
                }

                var proyecto = await _context.Proyectos
                    .AsNoTracking()
                    .FirstOrDefaultAsync(p => p.ProyectoId == dto.ProyectoId);

                if (proyecto == null)
                {
                    throw new RecursoNoExisteException($"No se encontró el proyecto con ID {dto.ProyectoId}.");
                }

                var material = await _context.Materiales.FindAsync(dto.MaterialId);
                if (material == null)
                {
                    throw new RecursoNoExisteException($"No se encontró el material con ID {dto.MaterialId}.");
                }

                var asignacionExistente = await _context.ProyectosMateriales
                    .AsNoTracking()
                    .FirstOrDefaultAsync(pm => pm.ProyectoId == dto.ProyectoId && pm.MaterialId == dto.MaterialId);

                if (asignacionExistente != null)
                {
                    throw new RecursoExistenteException("El material ya está asignado a este proyecto. Use PUT para actualizar la cantidad.");
                }

                if (material.Stock < dto.Cantidad)
                {
                    throw new DatosLlegaronErradosException(
                        $"Stock insuficiente para '{material.NombreColorDiseno}'. Disponible: {material.Stock}, solicitado: {dto.Cantidad}.");
                }

                material.Stock -= dto.Cantidad;

                var nuevoPm = new ProyectoMaterial
                {
                    ProyectoId = dto.ProyectoId,
                    MaterialId = dto.MaterialId,
                    Cantidad = dto.Cantidad
                };

                _context.ProyectosMateriales.Add(nuevoPm);
                await _context.SaveChangesAsync();

                int usuarioIdActual = ObtenerUsuarioIdActual();

                await _bitacoraService.RegistrarAccionAsync(
                    usuarioId: usuarioIdActual,
                    accion: $"Se asignó {dto.Cantidad} de '{material.NombreColorDiseno}' al proyecto '{proyecto.NombreProyecto}' (stock restante: {material.Stock}).",
                    modulo: "ProyectosMateriales"
                );

                await _notificacionService.EnviarNotificacionAsync(
                    usuarioId: usuarioIdActual,
                    titulo: "Material Asignado",
                    mensaje: $"Asignaste {dto.Cantidad} de '{material.NombreColorDiseno}' al proyecto '{proyecto.NombreProyecto}'."
                );

                return new ProyectoMaterialResponse(
                    nuevoPm.ProyectoId,
                    nuevoPm.MaterialId,
                    material.NombreColorDiseno,
                    material.MarcaProveedor,
                    material.Acabado ?? "Sin especificar",
                    nuevoPm.Cantidad);
            }
            catch (RecursoNoExisteException) { throw; }
            catch (RecursoExistenteException) { throw; }
            catch (DatosLlegaronErradosException) { throw; }
            catch (Exception ex)
            {
                Console.WriteLine($"[ERROR EN ASIGNAR MATERIAL]: {ex.InnerException?.Message ?? ex.Message}");
                throw new BaseDeDatosException($"Error al asignar el material al proyecto: {ex.Message}");
            }
        }

        public async Task ActualizarCantidad(int proyectoId, int materialId, ActualizarCantidadMaterialRequest dto)
        {
            try
            {
                if (dto.Cantidad <= 0)
                {
                    throw new DatosLlegaronErradosException("La cantidad debe ser mayor a 0.");
                }

                var asignacion = await _context.ProyectosMateriales
                    .FirstOrDefaultAsync(pm => pm.ProyectoId == proyectoId && pm.MaterialId == materialId);

                if (asignacion == null)
                {
                    throw new RecursoNoExisteException("No se encontró la asignación de este material en el proyecto.");
                }

                var material = await _context.Materiales.FindAsync(materialId);
                if (material == null)
                {
                    throw new RecursoNoExisteException($"No se encontró el material con ID {materialId}.");
                }

                int diferencia = dto.Cantidad - asignacion.Cantidad;
                if (diferencia > 0 && material.Stock < diferencia)
                {
                    throw new DatosLlegaronErradosException(
                        $"Stock insuficiente para '{material.NombreColorDiseno}'. Disponible: {material.Stock}, adicional solicitado: {diferencia}.");
                }

                int cantidadAnterior = asignacion.Cantidad;
                material.Stock -= diferencia;
                asignacion.Cantidad = dto.Cantidad;

                await _context.SaveChangesAsync();

                int usuarioIdActual = ObtenerUsuarioIdActual();
                string nombreProyecto = await ObtenerNombreProyectoAsync(proyectoId);

                string detalleCantidad = cantidadAnterior != dto.Cantidad
                    ? $"de {cantidadAnterior} a {dto.Cantidad}"
                    : $"en {dto.Cantidad} (sin cambios)";

                await _bitacoraService.RegistrarAccionAsync(
                    usuarioId: usuarioIdActual,
                    accion: $"Se actualizó la cantidad de '{material.NombreColorDiseno}' en el proyecto '{nombreProyecto}' {detalleCantidad} (stock actual: {material.Stock}).",
                    modulo: "ProyectosMateriales"
                );

                await _notificacionService.EnviarNotificacionAsync(
                    usuarioId: usuarioIdActual,
                    titulo: "Cantidad Actualizada",
                    mensaje: $"Actualizaste la cantidad de '{material.NombreColorDiseno}' en el proyecto '{nombreProyecto}' a {dto.Cantidad}."
                );
            }
            catch (RecursoNoExisteException) { throw; }
            catch (DatosLlegaronErradosException) { throw; }
            catch (Exception ex)
            {
                throw new BaseDeDatosException($"Error al actualizar la cantidad del material: {ex.Message}");
            }
        }

        public async Task RemoverMaterial(int proyectoId, int materialId)
        {
            try
            {
                var asignacion = await _context.ProyectosMateriales
                    .FirstOrDefaultAsync(pm => pm.ProyectoId == proyectoId && pm.MaterialId == materialId);

                if (asignacion == null)
                {
                    throw new RecursoNoExisteException("No se encontró la asignación de este material en el proyecto.");
                }

                var material = await _context.Materiales.FindAsync(materialId);
                int cantidadDevuelta = asignacion.Cantidad;
                string nombreMaterial = material?.NombreColorDiseno ?? $"Material #{materialId}";

                if (material != null)
                {
                    material.Stock += cantidadDevuelta;
                }

                _context.ProyectosMateriales.Remove(asignacion);
                await _context.SaveChangesAsync();

                int usuarioIdActual = ObtenerUsuarioIdActual();
                string nombreProyecto = await ObtenerNombreProyectoAsync(proyectoId);

                string detalleStock = material != null
                    ? $" (se devolvieron {cantidadDevuelta} al stock, actual: {material.Stock})"
                    : $" (cantidad asignada: {cantidadDevuelta})";

                await _bitacoraService.RegistrarAccionAsync(
                    usuarioId: usuarioIdActual,
                    accion: $"Se removió '{nombreMaterial}' del proyecto '{nombreProyecto}'{detalleStock}.",
                    modulo: "ProyectosMateriales"
                );

                await _notificacionService.EnviarNotificacionAsync(
                    usuarioId: usuarioIdActual,
                    titulo: "Material Removido",
                    mensaje: $"Removiste '{nombreMaterial}' del proyecto '{nombreProyecto}'."
                );
            }
            catch (RecursoNoExisteException) { throw; }
            catch (Exception ex)
            {
                throw new BaseDeDatosException($"Error al eliminar el material del proyecto: {ex.Message}");
            }
        }
    }
}