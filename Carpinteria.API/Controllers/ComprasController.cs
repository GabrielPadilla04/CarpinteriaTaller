using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using TP5_Servicios_API_REST.DTOs.Compra;
using TP5_Servicios_API_REST.Excepciones;
using TP5_Servicios_API_REST.Services;

namespace TP5_Servicios_API_REST.Controllers
{
    [Route("api/[controller]")]
    [ApiController]
    [Authorize]
    public class ComprasController : ControllerBase
    {
        private readonly CompraService _compraService;

        public ComprasController(CompraService compraService)
        {
            _compraService = compraService;
        }

        [HttpGet]
        public async Task<ActionResult<List<CompraResponseDto>>> ObtenerTodas()
        {
            try
            {
                var compras = await _compraService.ObtenerTodas();
                return Ok(compras);
            }
            catch (BaseDeDatosException ex)
            {
                return StatusCode(500, new { mensaje = ex.Message });
            }
        }

        [HttpGet("{id}")]
        public async Task<ActionResult<CompraResponseDto>> ObtenerPorId(int id)
        {
            try
            {
                var compra = await _compraService.ObtenerPorId(id);
                return Ok(compra);
            }
            catch (RecursoNoExisteException ex)
            {
                return NotFound(new { mensaje = ex.Message });
            }
            catch (BaseDeDatosException ex)
            {
                return StatusCode(500, new { mensaje = ex.Message });
            }
        }

        [HttpPost]
        public async Task<ActionResult<CompraResponseDto>> Registrar([FromBody] RegistrarCompraRequestDto request)
        {
            try
            {
                var nuevaCompra = await _compraService.Registrar(request);
                return CreatedAtAction(nameof(ObtenerPorId), new { id = nuevaCompra.CompraId }, nuevaCompra);
            }
            catch (RecursoNoExisteException ex)
            {
                return NotFound(new { mensaje = ex.Message });
            }
            catch (BaseDeDatosException ex)
            {
                return BadRequest(new { mensaje = ex.Message });
            }
        }
    }
}