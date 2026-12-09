using Microsoft.EntityFrameworkCore;
using System.Security.Claims;
using TP5_Servicios_API_REST.Data;
using TP5_Servicios_API_REST.DTOs.Compra;
using TP5_Servicios_API_REST.Excepciones;
using TP5_Servicios_API_REST.Models;

namespace TP5_Servicios_API_REST.Services
{
    public class CompraService
    {
        private readonly AppDbContext _context;
        private readonly BitacoraService _bitacoraService;
        private readonly IHttpContextAccessor _httpContextAccessor;

        public CompraService(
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

        private static CompraResponseDto MapearAResponseDto(Compra compra)
        {
            return new CompraResponseDto
            {
                CompraId = compra.CompraId,
                ProveedorId = compra.ProveedorId,
                NombreProveedor = compra.Proveedor?.RazonSocial ?? $"Proveedor #{compra.ProveedorId}",
                TipoComprobante = compra.TipoComprobante,
                NumeroComprobante = compra.NumeroComprobante,
                FechaCompra = compra.FechaCompra,
                Total = compra.Total,
                Detalles = compra.Detalles.Select(d => new CompraDetalleResponseDto
                {
                    CompraDetalleId = d.CompraDetalleId,
                    MaterialId = d.MaterialId,
                    NombreMaterial = d.Material?.NombreColorDiseno ?? $"Material #{d.MaterialId}",
                    Cantidad = d.Cantidad,
                    PrecioUnitario = d.PrecioUnitario
                }).ToList()
            };
        }

        public async Task<List<CompraResponseDto>> ObtenerTodas()
        {
            try
            {
                var compras = await _context.Compras
                    .AsNoTracking()
                    .Include(c => c.Proveedor)
                    .Include(c => c.Detalles)
                        .ThenInclude(d => d.Material)
                    .OrderByDescending(c => c.FechaCompra)
                    .ThenByDescending(c => c.CompraId)
                    .ToListAsync();

                return compras.Select(MapearAResponseDto).ToList();
            }
            catch (Exception ex)
            {
                throw new BaseDeDatosException($"Error al obtener el historial de compras: {ex.Message}");
            }
        }

        public async Task<CompraResponseDto> ObtenerPorId(int id)
        {
            try
            {
                var compra = await _context.Compras
                    .AsNoTracking()
                    .Include(c => c.Proveedor)
                    .Include(c => c.Detalles)
                        .ThenInclude(d => d.Material)
                    .FirstOrDefaultAsync(c => c.CompraId == id);

                if (compra == null)
                {
                    throw new RecursoNoExisteException($"No se encontró el registro de compra con ID {id}.");
                }

                return MapearAResponseDto(compra);
            }
            catch (RecursoNoExisteException) { throw; }
            catch (Exception ex)
            {
                throw new BaseDeDatosException($"Error al obtener la compra #{id}: {ex.Message}");
            }
        }

        public async Task<CompraResponseDto> Registrar(RegistrarCompraRequestDto request)
        {
            await using var transaction = await _context.Database.BeginTransactionAsync();

            try
            {
                if (request.Detalles == null || request.Detalles.Count == 0)
                {
                    throw new BaseDeDatosException("Debe incluir al menos un material en el detalle de la compra.");
                }

                var tipoComprobante = (request.TipoComprobante ?? string.Empty).Trim();
                var numeroComprobante = (request.NumeroComprobante ?? string.Empty).Trim();

                if (string.IsNullOrWhiteSpace(tipoComprobante))
                {
                    throw new BaseDeDatosException("El tipo de comprobante es obligatorio.");
                }

                if (string.IsNullOrWhiteSpace(numeroComprobante))
                {
                    throw new BaseDeDatosException("El número de comprobante es obligatorio.");
                }

                var proveedor = await _context.Proveedores.FindAsync(request.ProveedorId);
                if (proveedor == null || !proveedor.Estado)
                {
                    throw new BaseDeDatosException("El proveedor especificado no existe o se encuentra inactivo.");
                }

                bool existeComprobante = await _context.Compras.AnyAsync(c =>
                    c.ProveedorId == request.ProveedorId &&
                    c.TipoComprobante == tipoComprobante &&
                    c.NumeroComprobante == numeroComprobante);

                if (existeComprobante)
                {
                    throw new BaseDeDatosException(
                        $"Ya existe el comprobante {tipoComprobante} N° {numeroComprobante} para el proveedor '{proveedor.RazonSocial}'.");
                }

                var materialesIds = request.Detalles.Select(d => d.MaterialId).Distinct().ToList();
                var materialesDiccionario = await _context.Materiales
                    .Where(m => materialesIds.Contains(m.MaterialId))
                    .ToDictionaryAsync(m => m.MaterialId);

                var relacionesProveedorMaterial = await _context.ProveedoresMateriales
                    .Where(pm => pm.IdProveedor == request.ProveedorId && materialesIds.Contains(pm.IdMaterial))
                    .ToDictionaryAsync(pm => pm.IdMaterial);

                var fechaCompra = request.FechaCompra == default ? DateTime.Now : request.FechaCompra;

                var nuevaCompra = new Compra
                {
                    ProveedorId = request.ProveedorId,
                    TipoComprobante = tipoComprobante,
                    NumeroComprobante = numeroComprobante,
                    FechaCompra = fechaCompra,
                    Total = 0m
                };

                decimal totalCalculado = 0m;

                foreach (var item in request.Detalles)
                {
                    if (item.Cantidad <= 0)
                    {
                        throw new BaseDeDatosException("La cantidad de cada material debe ser mayor a cero.");
                    }

                    if (item.PrecioUnitario < 0)
                    {
                        throw new BaseDeDatosException("El precio unitario no puede ser negativo.");
                    }

                    if (!materialesDiccionario.TryGetValue(item.MaterialId, out var material))
                    {
                        throw new BaseDeDatosException($"El material con ID {item.MaterialId} no existe en el catálogo.");
                    }

                    material.Stock += item.Cantidad;
                    totalCalculado += item.Cantidad * item.PrecioUnitario;

                    string? codigoProv = string.IsNullOrWhiteSpace(item.CodigoProductoProveedor)
                        ? null
                        : item.CodigoProductoProveedor.Trim();

                    string? unidadCompra = string.IsNullOrWhiteSpace(item.UnidadCompra)
                        ? null
                        : item.UnidadCompra.Trim();

                    if (relacionesProveedorMaterial.TryGetValue(item.MaterialId, out var relacionExistente))
                    {
                        relacionExistente.PrecioCompra = item.PrecioUnitario;
                        relacionExistente.FechaActualizacion = fechaCompra.Date;

                        if (codigoProv != null)
                            relacionExistente.CodigoProductoProveedor = codigoProv;

                        if (unidadCompra != null)
                            relacionExistente.UnidadCompra = unidadCompra;
                    }
                    else
                    {
                        var nuevaRelacion = new ProveedorMaterial
                        {
                            IdProveedor = request.ProveedorId,
                            IdMaterial = item.MaterialId,
                            PrecioCompra = item.PrecioUnitario,
                            FechaActualizacion = fechaCompra.Date,
                            CodigoProductoProveedor = codigoProv,
                            UnidadCompra = unidadCompra
                        };

                        _context.ProveedoresMateriales.Add(nuevaRelacion);
                        relacionesProveedorMaterial[item.MaterialId] = nuevaRelacion;
                    }

                    nuevaCompra.Detalles.Add(new CompraDetalle
                    {
                        MaterialId = item.MaterialId,
                        Cantidad = item.Cantidad,
                        PrecioUnitario = item.PrecioUnitario
                    });
                }

                nuevaCompra.Total = totalCalculado;

                _context.Compras.Add(nuevaCompra);
                await _context.SaveChangesAsync();

                int usuarioId = ObtenerUsuarioIdActual();
                if (usuarioId > 0)
                {
                    string resumenItems = string.Join(", ", nuevaCompra.Detalles.Select(d =>
                    {
                        var mat = materialesDiccionario[d.MaterialId];
                        string nombreMat = mat.NombreColorDiseno ?? $"Material #{mat.MaterialId}";
                        return $"{d.Cantidad}x '{nombreMat}' (stock: {mat.Stock})";
                    }));

                    await _bitacoraService.RegistrarAccionAsync(
                        usuarioId: usuarioId,
                        accion: $"Se registró {tipoComprobante} {numeroComprobante} del proveedor '{proveedor.RazonSocial}' por ${nuevaCompra.Total:N2} [{resumenItems}].",
                        modulo: "Compras"
                    );
                }

                await transaction.CommitAsync();

                return await ObtenerPorId(nuevaCompra.CompraId);
            }
            catch (RecursoNoExisteException)
            {
                await transaction.RollbackAsync();
                throw;
            }
            catch (BaseDeDatosException)
            {
                await transaction.RollbackAsync();
                throw;
            }
            catch (DbUpdateException ex)
            {
                await transaction.RollbackAsync();
                string mensajeInner = ex.InnerException != null ? ex.InnerException.Message : ex.Message;

                if (mensajeInner.Contains("UX_compras_proveedor_tipo_numero", StringComparison.OrdinalIgnoreCase) ||
                    mensajeInner.Contains("Duplicate entry", StringComparison.OrdinalIgnoreCase))
                {
                    throw new BaseDeDatosException(
                        $"Comprobante duplicado: ya existe {request.TipoComprobante} N° {request.NumeroComprobante} para este proveedor.");
                }

                throw new BaseDeDatosException($"Error de base de datos al registrar la compra: {mensajeInner}");
            }
            catch (Exception ex)
            {
                await transaction.RollbackAsync();
                throw new BaseDeDatosException($"Error inesperado al registrar la compra: {ex.Message}");
            }
        }
    }
}