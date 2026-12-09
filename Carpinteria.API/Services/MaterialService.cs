using Carpinteria.API.DTOs.Material.Response;
using Microsoft.EntityFrameworkCore;
using System.Security.Claims;
using TP5_Servicios_API_REST.Data;
using TP5_Servicios_API_REST.DTOs.Material.Request;
using TP5_Servicios_API_REST.Excepciones;
using TP5_Servicios_API_REST.Models;

namespace TP5_Servicios_API_REST.Services
{
    public class MaterialService
    {
        private readonly AppDbContext _context;
        private readonly BitacoraService _bitacoraService;
        private readonly NotificacionService _notificacionService;
        private readonly IHttpContextAccessor _httpContextAccessor;

        public MaterialService(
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

        public async Task<List<MaterialListadoResponse>> ObtenerTodos(int page = 1, int pageSize = 10)
        {
            try
            {
                return await _context.Materiales
                    .Include(m => m.CategoriaMaterial)
                    .Skip((page - 1) * pageSize)
                    .Take(pageSize)
                    .Select(m => new MaterialListadoResponse(
                        m.MaterialId,
                        m.CategoriaId,
                        m.MarcaProveedor,
                        m.NombreColorDiseno,
                        m.Acabado,
                        m.EspesorDisponible,
                        m.CategoriaMaterial != null ? m.CategoriaMaterial.NombreCategoria : "Sin categoría",
                        m.ImagenUrl,
                        m.Stock))
                    .ToListAsync();
            }
            catch (Exception ex)
            {
                throw new BaseDeDatosException($"Error al obtener los materiales: {ex.Message}");
            }
        }

        public async Task<MaterialResponse> ObtenerPorId(int id)
        {
            try
            {
                var material = await _context.Materiales
                    .Include(m => m.CategoriaMaterial)
                    .FirstOrDefaultAsync(m => m.MaterialId == id);

                if (material == null)
                {
                    throw new RecursoNoExisteException($"No se encontró el material con ID {id}.");
                }

                return new MaterialResponse(
                    material.MaterialId,
                    material.CategoriaId,
                    material.CategoriaMaterial?.NombreCategoria,
                    material.MarcaProveedor,
                    material.NombreColorDiseno,
                    material.Acabado,
                    material.EspesorDisponible,
                    material.ImagenUrl,
                    material.Stock);
            }
            catch (RecursoNoExisteException) { throw; }
            catch (Exception ex)
            {
                throw new BaseDeDatosException($"Error al obtener el material: {ex.Message}");
            }
        }

        public async Task<MaterialListadoResponse> Crear(CrearMaterialRequest dto)
        {
            try
            {
                var categoria = await _context.CategoriasMaterial.FirstOrDefaultAsync(c => c.CategoriaId == dto.CategoriaId);
                if (categoria == null)
                {
                    throw new RecursoNoExisteException($"La categoría de material con ID {dto.CategoriaId} no existe.");
                }

                string nombreLimpio = dto.NombreColorDiseno.Trim();
                string marcaLimpia = dto.MarcaProveedor.Trim();

                Material nuevoMaterial = new Material
                {
                    CategoriaId = dto.CategoriaId,
                    MarcaProveedor = marcaLimpia,
                    NombreColorDiseno = nombreLimpio,
                    Acabado = dto.Acabado?.Trim(),
                    EspesorDisponible = dto.EspesorDisponible?.Trim(),
                    ImagenUrl = dto.ImagenUrl?.Trim()
                };

                _context.Materiales.Add(nuevoMaterial);
                await _context.SaveChangesAsync();

                int usuarioIdActual = ObtenerUsuarioIdActual();

                var extra = new List<string> { $"marca '{marcaLimpia}'", $"categoría '{categoria.NombreCategoria}'" };
                if (!string.IsNullOrWhiteSpace(nuevoMaterial.Acabado)) extra.Add($"acabado '{nuevoMaterial.Acabado}'");
                if (!string.IsNullOrWhiteSpace(nuevoMaterial.EspesorDisponible)) extra.Add($"espesor '{nuevoMaterial.EspesorDisponible}'");

                await _bitacoraService.RegistrarAccionAsync(
                    usuarioId: usuarioIdActual,
                    accion: $"Se creó el material '{nombreLimpio}' ({string.Join(", ", extra)}).",
                    modulo: "Materiales"
                );

                await _notificacionService.EnviarNotificacionAsync(
                    usuarioId: usuarioIdActual,
                    titulo: "Material Creado",
                    mensaje: $"Creaste el material '{nombreLimpio}' de {marcaLimpia}."
                );

                return new MaterialListadoResponse(
                    nuevoMaterial.MaterialId,
                    nuevoMaterial.CategoriaId,
                    nuevoMaterial.MarcaProveedor,
                    nuevoMaterial.NombreColorDiseno,
                    nuevoMaterial.Acabado,
                    nuevoMaterial.EspesorDisponible,
                    categoria.NombreCategoria,
                    nuevoMaterial.ImagenUrl,
                    nuevoMaterial.Stock);
            }
            catch (RecursoNoExisteException) { throw; }
            catch (DbUpdateException ex)
            {
                string mensajeInner = ex.InnerException != null ? ex.InnerException.Message : ex.Message;
                throw new BaseDeDatosException($"Error exacto de Base de Datos: {mensajeInner}");
            }
            catch (Exception ex)
            {
                throw new BaseDeDatosException($"Error al crear el material: {ex.Message}");
            }
        }

        public async Task Actualizar(int id, ActualizarMaterialRequest dto)
        {
            try
            {
                var material = await _context.Materiales
                    .Include(m => m.CategoriaMaterial)
                    .FirstOrDefaultAsync(m => m.MaterialId == id);

                if (material == null)
                {
                    throw new RecursoNoExisteException($"No se encontró el material con ID {id}.");
                }

                string categoriaAnterior = material.CategoriaMaterial?.NombreCategoria ?? $"Categoría #{material.CategoriaId}";
                string categoriaNueva = categoriaAnterior;

                if (material.CategoriaId != dto.CategoriaId)
                {
                    var catNueva = await _context.CategoriasMaterial.FirstOrDefaultAsync(c => c.CategoriaId == dto.CategoriaId);
                    if (catNueva == null)
                    {
                        throw new RecursoNoExisteException($"La nueva categoría con ID {dto.CategoriaId} no existe.");
                    }
                    categoriaNueva = catNueva.NombreCategoria;
                }

                string nombreAnterior = material.NombreColorDiseno;
                string marcaAnterior = material.MarcaProveedor;
                string acabadoAnterior = material.Acabado ?? string.Empty;
                string espesorAnterior = material.EspesorDisponible ?? string.Empty;
                string imagenAnterior = material.ImagenUrl ?? string.Empty;

                string nombreNuevo = dto.NombreColorDiseno.Trim();
                string marcaNueva = dto.MarcaProveedor.Trim();
                string? acabadoNuevo = dto.Acabado?.Trim();
                string? espesorNuevo = dto.EspesorDisponible?.Trim();
                string? imagenNueva = dto.ImagenUrl?.Trim();

                var cambios = new List<string>();
                if (!string.Equals(nombreAnterior, nombreNuevo, StringComparison.Ordinal))
                    cambios.Add($"nombre de '{nombreAnterior}' a '{nombreNuevo}'");
                if (!string.Equals(marcaAnterior, marcaNueva, StringComparison.Ordinal))
                    cambios.Add($"marca de '{marcaAnterior}' a '{marcaNueva}'");
                if (material.CategoriaId != dto.CategoriaId)
                    cambios.Add($"categoría de '{categoriaAnterior}' a '{categoriaNueva}'");
                if (!string.Equals(acabadoAnterior, acabadoNuevo ?? string.Empty, StringComparison.Ordinal))
                    cambios.Add($"acabado de '{(string.IsNullOrWhiteSpace(acabadoAnterior) ? "-" : acabadoAnterior)}' a '{(string.IsNullOrWhiteSpace(acabadoNuevo) ? "-" : acabadoNuevo)}'");
                if (!string.Equals(espesorAnterior, espesorNuevo ?? string.Empty, StringComparison.Ordinal))
                    cambios.Add($"espesor de '{(string.IsNullOrWhiteSpace(espesorAnterior) ? "-" : espesorAnterior)}' a '{(string.IsNullOrWhiteSpace(espesorNuevo) ? "-" : espesorNuevo)}'");
                if (!string.Equals(imagenAnterior, imagenNueva ?? string.Empty, StringComparison.Ordinal))
                    cambios.Add("imagen actualizada");

                material.CategoriaId = dto.CategoriaId;
                material.MarcaProveedor = marcaNueva;
                material.NombreColorDiseno = nombreNuevo;
                material.Acabado = acabadoNuevo;
                material.EspesorDisponible = espesorNuevo;
                material.ImagenUrl = imagenNueva;

                _context.Materiales.Update(material);
                await _context.SaveChangesAsync();

                int usuarioIdActual = ObtenerUsuarioIdActual();

                string accionBitacora = cambios.Count > 0
                    ? $"Se actualizó el material '{nombreNuevo}': {string.Join("; ", cambios)}."
                    : $"Se actualizó el material '{nombreNuevo}' sin cambios en sus datos.";

                await _bitacoraService.RegistrarAccionAsync(
                    usuarioId: usuarioIdActual,
                    accion: accionBitacora,
                    modulo: "Materiales"
                );

                await _notificacionService.EnviarNotificacionAsync(
                    usuarioId: usuarioIdActual,
                    titulo: "Material Actualizado",
                    mensaje: $"Actualizaste el material '{nombreNuevo}'."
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
                throw new BaseDeDatosException($"Error al actualizar el material: {ex.Message}");
            }
        }

        public async Task Eliminar(int id)
        {
            try
            {
                var material = await _context.Materiales.FindAsync(id);

                if (material == null)
                {
                    throw new RecursoNoExisteException($"No se encontró el material con ID {id}.");
                }

                bool estaEnProyectos = await _context.ProyectosMateriales.AnyAsync(pm => pm.MaterialId == id);
                if (estaEnProyectos)
                {
                    throw new DatosLlegaronErradosException($"No se puede eliminar el material '{material.NombreColorDiseno}' porque está asociado a uno o más proyectos de carpintería.");
                }

                string nombreMaterial = material.NombreColorDiseno;

                _context.Materiales.Remove(material);
                await _context.SaveChangesAsync();

                int usuarioIdActual = ObtenerUsuarioIdActual();

                await _bitacoraService.RegistrarAccionAsync(
                    usuarioId: usuarioIdActual,
                    accion: $"Se eliminó el material '{nombreMaterial}'.",
                    modulo: "Materiales"
                );

                await _notificacionService.EnviarNotificacionAsync(
                    usuarioId: usuarioIdActual,
                    titulo: "Material Eliminado",
                    mensaje: $"Eliminaste el material '{nombreMaterial}'."
                );
            }
            catch (RecursoNoExisteException) { throw; }
            catch (DatosLlegaronErradosException) { throw; }
            catch (DbUpdateException ex)
            {
                string mensajeInner = ex.InnerException != null ? ex.InnerException.Message : ex.Message;
                throw new BaseDeDatosException($"Error exacto de Base de Datos: {mensajeInner}");
            }
            catch (Exception ex)
            {
                throw new BaseDeDatosException($"Error al eliminar el material: {ex.Message}");
            }
        }
    }
}