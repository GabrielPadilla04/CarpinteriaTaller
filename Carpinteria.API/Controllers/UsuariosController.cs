using Carpinteria.API.DTOs;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Caching.Memory;
using System.IdentityModel.Tokens.Jwt;
using System.Net.Mail;
using System.Security.Claims;
using TP5_Servicios_API_REST.Data;
using TP5_Servicios_API_REST.DTOs.Auth;
using TP5_Servicios_API_REST.DTOs.Usuario.Input;
using TP5_Servicios_API_REST.DTOs.Usuario.Output;
using TP5_Servicios_API_REST.Excepciones;
using TP5_Servicios_API_REST.Models;
using TP5_Servicios_API_REST.Services;

namespace TP5_Servicios_API_REST.Controllers
{
    public class ConfirmarBajaUsuarioRequest
    {
        public string Password { get; set; } = string.Empty;
    }

    [Route("api/usuarios")]
    [ApiController]
    [Authorize]
    public class UsuariosController : ControllerBase
    {
        private readonly UsuarioService _usuarioService;
        private readonly AppDbContext _context;
        private readonly IMemoryCache _cache;
        private readonly EmailService _emailService;

        public UsuariosController(
            UsuarioService usuarioService,
            AppDbContext context,
            IMemoryCache cache,
            EmailService emailService)
        {
            _usuarioService = usuarioService;
            _context = context;
            _cache = cache;
            _emailService = emailService;
        }

        // ----------------------------------------------------
        // ENDPOINT: Verificación de Correo por Código OTP
        // ----------------------------------------------------
        [HttpPost("enviar-codigo-email")]
        [AllowAnonymous]
        public async Task<IActionResult> EnviarCodigoEmail([FromBody] EnviarCodigoEmailDto request)
        {
            try
            {
                string email = request.Email?.Trim().ToLowerInvariant() ?? string.Empty;
                if (!EsEmailValido(email))
                {
                    return BadRequest("Ingresá un correo electrónico válido.");
                }

                bool existeEnOtroUsuario = await _context.Usuarios.AnyAsync(u =>
                    u.Email.ToLower() == email &&
                    (!request.UsuarioId.HasValue || u.UsuarioId != request.UsuarioId.Value));

                if (existeEnOtroUsuario)
                {
                    return Conflict("Ese correo electrónico ya está registrado por otro usuario.");
                }

                string codigoOtp = Random.Shared.Next(100000, 999999).ToString();
                _cache.Set($"otp_email:{email}", codigoOtp, TimeSpan.FromMinutes(10));
                _cache.Remove($"email_verificado:{email}");

                await _emailService.EnviarCorreoVerificacionEmailAsync(email, codigoOtp);

                return Ok(new { mensaje = "Código de verificación enviado correctamente." });
            }
            catch (Exception ex)
            {
                return StatusCode(StatusCodes.Status500InternalServerError, $"Error al enviar el código: {ex.Message}");
            }
        }

        [HttpPost("confirmar-codigo-email")]
        [AllowAnonymous]
        public IActionResult ConfirmarCodigoEmail([FromBody] ConfirmarCodigoEmailDto request)
        {
            string email = request.Email?.Trim().ToLowerInvariant() ?? string.Empty;
            string codigo = request.CodigoOtp?.Trim() ?? string.Empty;

            if (string.IsNullOrWhiteSpace(email) || string.IsNullOrWhiteSpace(codigo))
            {
                return BadRequest("Ingresá el correo y el código de 6 dígitos.");
            }

            if (!_cache.TryGetValue($"otp_email:{email}", out string? codigoGuardado) || string.IsNullOrWhiteSpace(codigoGuardado))
            {
                return BadRequest("El código expiró o no fue solicitado.");
            }

            if (!string.Equals(codigoGuardado, codigo, StringComparison.Ordinal))
            {
                return BadRequest("El código ingresado no es correcto.");
            }

            _cache.Remove($"otp_email:{email}");
            _cache.Set($"email_verificado:{email}", true, TimeSpan.FromMinutes(15));

            return Ok(new { verificado = true });
        }

        // ----------------------------------------------------
        // ENDPOINT: Perfil del Usuario Autenticado (Solo Nombre)
        // ----------------------------------------------------
        [HttpGet("perfil")]
        public async Task<IActionResult> ObtenerPerfilPropio()
        {
            try
            {
                string? idClaimUsuario = User.FindFirst(ClaimTypes.NameIdentifier)?.Value
                                     ?? User.FindFirst(JwtRegisteredClaimNames.Sub)?.Value;

                if (!int.TryParse(idClaimUsuario, out int id))
                {
                    return Unauthorized("No se pudo identificar al usuario.");
                }

                var perfil = await _context.Usuarios
                    .Include(u => u.Roles)
                    .Where(u => u.UsuarioId == id)
                    .Select(u => new
                    {
                        Nombre = u.Nombre,
                        Rol = u.Roles != null ? u.Roles.NombreRoles : "Carpintero / Diseñador"
                    })
                    .FirstOrDefaultAsync();

                if (perfil == null)
                {
                    return NotFound("Usuario no encontrado.");
                }

                return Ok(perfil);
            }
            catch (BaseDeDatosException e)
            {
                return StatusCode(StatusCodes.Status500InternalServerError, e.Message);
            }
        }

        // ----------------------------------------------------
        // ENDPOINTS DE USUARIO (Acceso propio o General)
        // ----------------------------------------------------

        [HttpGet]
        public async Task<ActionResult<List<UsuarioDtoOutput>>> ObtenerTodos([FromQuery] int page = 1, [FromQuery] int pageSize = 10)
        {
            try
            {
                List<UsuarioDtoOutput> usuarios = await _usuarioService.ObtenerlosATodos(page, pageSize);
                return Ok(usuarios);
            }
            catch (BaseDeDatosException e)
            {
                return StatusCode(StatusCodes.Status500InternalServerError, e.Message);
            }
        }

        [HttpGet("roles")]
        public async Task<IActionResult> ObtenerRoles()
        {
            try
            {
                var roles = await _context.Roles
                    .OrderBy(r => r.RolesId)
                    .Select(r => new
                    {
                        r.RolesId,
                        r.NombreRoles
                    })
                    .ToListAsync();

                return Ok(roles);
            }
            catch (Exception ex)
            {
                return StatusCode(StatusCodes.Status500InternalServerError, $"Error al obtener los roles: {ex.Message}");
            }
        }

        [HttpDelete("dardebaja")]
        public async Task<ActionResult> DarDeBajaPropia()
        {
            try
            {
                string? idClaimUsuario = User.FindFirst(ClaimTypes.NameIdentifier)?.Value
                                     ?? User.FindFirst(JwtRegisteredClaimNames.Sub)?.Value;

                if (!int.TryParse(idClaimUsuario, out int id))
                {
                    return Unauthorized("No se pudo identificar al usuario.");
                }

                await _usuarioService.DarDeBaja(id);
                return NoContent();
            }
            catch (DatosLlegaronErradosException e)
            {
                return BadRequest(e.Message);
            }
            catch (RecursoNoExisteException e)
            {
                return NotFound(e.Message);
            }
            catch (BaseDeDatosException e)
            {
                return StatusCode(StatusCodes.Status500InternalServerError, e.Message);
            }
        }

        [HttpPut("actualizar")]
        public async Task<IActionResult> ActualizarPropio([FromBody] UsuarioDtoInput usuarioDtoInput)
        {
            try
            {
                string? idClaimUsuario = User.FindFirst(ClaimTypes.NameIdentifier)?.Value
                                     ?? User.FindFirst(JwtRegisteredClaimNames.Sub)?.Value;

                if (!int.TryParse(idClaimUsuario, out int id))
                {
                    return Unauthorized("No se pudo identificar al usuario.");
                }

                await _usuarioService.Actualizar(id, usuarioDtoInput);
                return NoContent();
            }
            catch (DatosLlegaronErradosException e)
            {
                return BadRequest(e.Message);
            }
            catch (RecursoNoExisteException e)
            {
                return NotFound(e.Message);
            }
            catch (RecursoExistenteException e)
            {
                return Conflict(e.Message);
            }
            catch (BaseDeDatosException e)
            {
                return StatusCode(StatusCodes.Status500InternalServerError, e.Message);
            }
        }

        // ----------------------------------------------------
        // ENDPOINTS EXCLUSIVOS DE ADMINISTRADOR
        // ----------------------------------------------------

        [HttpPost("admin/crear")]
        [Authorize(Roles = "Administrador")]
        public async Task<ActionResult<UsuarioDtoOutput>> CrearAdmin([FromBody] UsuarioDtoInput usuarioDtoInput)
        {
            try
            {
                if (string.IsNullOrWhiteSpace(usuarioDtoInput.Password))
                {
                    return BadRequest("La contraseña es obligatoria al crear un usuario.");
                }

                var creado = await _usuarioService.Crear(usuarioDtoInput);
                return CreatedAtAction(nameof(ObtenerTodos), new { id = creado.UsuarioId }, creado);
            }
            catch (RecursoExistenteException e)
            {
                return Conflict(e.Message);
            }
            catch (BaseDeDatosException e)
            {
                return StatusCode(StatusCodes.Status500InternalServerError, e.Message);
            }
        }

        [HttpPost("asignar-rol/{id:int}")]
        [Authorize(Roles = "Administrador")]
        public async Task<ActionResult> AsignarRol(int id, [FromBody] int nuevoRoleId)
        {
            try
            {
                await _usuarioService.AsignarRol(id, nuevoRoleId);
                return NoContent();
            }
            catch (DatosLlegaronErradosException e)
            {
                return BadRequest(e.Message);
            }
            catch (RecursoNoExisteException e)
            {
                return NotFound(e.Message);
            }
            catch (BaseDeDatosException e)
            {
                return StatusCode(StatusCodes.Status500InternalServerError, e.Message);
            }
        }

        [HttpPost("admin/dardebaja/{id:int}")]
        [Authorize(Roles = "Administrador")]
        public async Task<ActionResult> DarDeBajaAdminConPassword(int id, [FromBody] ConfirmarBajaUsuarioRequest request)
        {
            try
            {
                await _usuarioService.DarDeBajaConValidacionAsync(id, request.Password);
                return NoContent();
            }
            catch (DatosLlegaronErradosException e)
            {
                return BadRequest(e.Message);
            }
            catch (RecursoNoExisteException e)
            {
                return NotFound(e.Message);
            }
            catch (UnauthorizedAccessException e)
            {
                return Unauthorized(e.Message);
            }
            catch (BaseDeDatosException e)
            {
                return StatusCode(StatusCodes.Status500InternalServerError, e.Message);
            }
        }

        [HttpDelete("admin/dardebaja/{id:int}")]
        [Authorize(Roles = "Administrador")]
        public async Task<ActionResult> DarDeBajaAdmin(int id)
        {
            try
            {
                await _usuarioService.DarDeBaja(id);
                return NoContent();
            }
            catch (DatosLlegaronErradosException e)
            {
                return BadRequest(e.Message);
            }
            catch (RecursoNoExisteException e)
            {
                return NotFound(e.Message);
            }
            catch (BaseDeDatosException e)
            {
                return StatusCode(StatusCodes.Status500InternalServerError, e.Message);
            }
        }

        [HttpPut("admin/actualizar/{id:int}")]
        [Authorize(Roles = "Administrador")]
        public async Task<ActionResult> ActualizarAdmin(int id, [FromBody] UsuarioDtoInput usuarioDtoInput)
        {
            try
            {
                await _usuarioService.Actualizar(id, usuarioDtoInput);
                return NoContent();
            }
            catch (DatosLlegaronErradosException e)
            {
                return BadRequest(e.Message);
            }
            catch (RecursoNoExisteException e)
            {
                return NotFound(e.Message);
            }
            catch (RecursoExistenteException e)
            {
                return Conflict(e.Message);
            }
            catch (BaseDeDatosException e)
            {
                return StatusCode(StatusCodes.Status500InternalServerError, e.Message);
            }
        }

        private static bool EsEmailValido(string email)
        {
            try
            {
                var addr = new MailAddress(email);
                return addr.Address == email && addr.Host.Contains('.');
            }
            catch
            {
                return false;
            }
        }
    }
}