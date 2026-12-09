using System.IdentityModel.Tokens.Jwt;
using System.Security.Claims;
using System.Text;
using BCrypt.Net;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Caching.Memory;
using Microsoft.IdentityModel.Tokens;
using TP5_Servicios_API_REST.Data;
using TP5_Servicios_API_REST.DTOs.Auth;
using TP5_Servicios_API_REST.Models;
using TP5_Servicios_API_REST.Services;

namespace TP5_Servicios_API_REST.Controllers
{
    [ApiController]
    [Route("api/[controller]")]
    public class AuthController : ControllerBase
    {
        private readonly AppDbContext _context;
        private readonly IConfiguration _configuration;
        private readonly EmailService _emailService;
        private readonly IMemoryCache _cache;
        private readonly AuthService _authService;

        public AuthController(
            AppDbContext context,
            IConfiguration configuration,
            EmailService emailService,
            IMemoryCache cache,
            AuthService authService)
        {
            _context = context;
            _configuration = configuration;
            _emailService = emailService;
            _cache = cache;
            _authService = authService;
        }

        [HttpPost("register")]
        public async Task<IActionResult> Register([FromBody] RegisterDto dto)
        {
            if (!ModelState.IsValid)
            {
                return BadRequest(ModelState);
            }

            string emailNormalizado = dto.Email.Trim().ToLowerInvariant();

            if (!_cache.TryGetValue($"email_verificado:{emailNormalizado}", out bool verificado) || !verificado)
            {
                return BadRequest(new { mensaje = "Debés verificar tu correo electrónico con el código OTP antes de registrarte." });
            }

            if (await _context.Usuarios.AnyAsync(u => u.Email.ToLower() == emailNormalizado))
            {
                return BadRequest(new { mensaje = "El correo electrónico ya está registrado." });
            }

            int rolIdAsignado = 2;

            var usuario = new Usuario
            {
                Nombre = dto.Nombre.Trim(),
                Apellido = dto.Apellido.Trim(),
                Email = emailNormalizado,
                PasswordHash = BCrypt.Net.BCrypt.HashPassword(dto.Password),
                RolesId = rolIdAsignado
            };

            _context.Usuarios.Add(usuario);
            await _context.SaveChangesAsync();

            _cache.Remove($"email_verificado:{emailNormalizado}");

            return Ok(new { mensaje = "Usuario registrado correctamente como Carpintero/Diseñador." });
        }

        [HttpPost("login")]
        public async Task<IActionResult> Login([FromBody] LoginDto dto)
        {
            if (!ModelState.IsValid)
            {
                return BadRequest(ModelState);
            }

            string emailNormalizado = dto.Email.Trim().ToLowerInvariant();

            var usuario = await _context.Usuarios
                .Include(u => u.Roles)
                .FirstOrDefaultAsync(u => u.Email.ToLower() == emailNormalizado);

            if (usuario == null || !BCrypt.Net.BCrypt.Verify(dto.Password, usuario.PasswordHash))
            {
                return Unauthorized(new { mensaje = "Credenciales inválidas." });
            }

            var token = GenerarJwtToken(usuario);
            var refreshToken = await _authService.EmitirRefreshTokenAsync(usuario.UsuarioId);

            return Ok(new
            {
                token,
                refreshToken,
                rolesId = usuario.RolesId,
                mensaje = "¡Login exitoso!"
            });
        }

        [HttpPost("refresh")]
        public async Task<IActionResult> Refresh([FromBody] RefreshTokenRequest dto)
        {
            if (!ModelState.IsValid || string.IsNullOrWhiteSpace(dto.RefreshToken))
            {
                return BadRequest(new { mensaje = "El refresh token es obligatorio." });
            }

            var resultado = await _authService.RotarRefreshTokenAsync(dto.RefreshToken, GenerarJwtToken);
            if (resultado == null)
            {
                return Unauthorized(new { mensaje = "Refresh token inválido, expirado o revocado." });
            }

            return Ok(new
            {
                token = resultado.Value.AccessToken,
                refreshToken = resultado.Value.RefreshToken,
                rolesId = resultado.Value.RolesId
            });
        }

        [HttpPost("logout")]
        public async Task<IActionResult> Logout([FromBody] LogoutRequest dto)
        {
            if (string.IsNullOrWhiteSpace(dto.RefreshToken))
            {
                return BadRequest(new { mensaje = "El refresh token es obligatorio." });
            }

            await _authService.RevocarRefreshTokenAsync(dto.RefreshToken);
            return Ok(new { mensaje = "Sesión cerrada correctamente." });
        }

        [HttpPost("forgot-password")]
        public async Task<IActionResult> ForgotPassword([FromBody] ForgotPasswordDto dto)
        {
            if (!ModelState.IsValid)
            {
                return BadRequest(ModelState);
            }

            string emailNormalizado = dto.Email.Trim().ToLowerInvariant();

            var usuario = await _context.Usuarios
                .FirstOrDefaultAsync(u => u.Email.ToLower() == emailNormalizado);

            if (usuario == null)
            {
                return Ok(new { mensaje = "Si el correo existe, se ha generado un código de recuperación." });
            }

            string codigoOtp = Random.Shared.Next(100000, 999999).ToString();

            usuario.CodigoRecuperacion = codigoOtp;
            usuario.ExpiracionCodigo = DateTime.UtcNow.AddMinutes(10);

            _context.Usuarios.Update(usuario);
            await _context.SaveChangesAsync();

            try
            {
                await _emailService.EnviarCorreoOtpAsync(usuario.Email, codigoOtp);
            }
            catch (Exception ex)
            {
                return StatusCode(500, new { mensaje = "Error al enviar el correo de recuperación.", detalle = ex.Message });
            }

            return Ok(new { mensaje = "Código de recuperación generado y enviado correctamente." });
        }

        [HttpPost("reset-password")]
        public async Task<IActionResult> ResetPassword([FromBody] ResetPasswordDto dto)
        {
            if (!ModelState.IsValid)
            {
                return BadRequest(ModelState);
            }

            string emailNormalizado = dto.Email.Trim().ToLowerInvariant();

            var usuario = await _context.Usuarios
                .FirstOrDefaultAsync(u => u.Email.ToLower() == emailNormalizado);

            if (usuario == null)
            {
                return BadRequest(new { mensaje = "Solicitud inválida." });
            }

            if (string.IsNullOrEmpty(usuario.CodigoRecuperacion) ||
                usuario.CodigoRecuperacion != dto.CodigoOtp ||
                usuario.ExpiracionCodigo < DateTime.UtcNow)
            {
                return BadRequest(new { mensaje = "El código es incorrecto o ha expirado." });
            }

            usuario.PasswordHash = BCrypt.Net.BCrypt.HashPassword(dto.NuevaPassword);
            usuario.CodigoRecuperacion = null;
            usuario.ExpiracionCodigo = null;

            _context.Usuarios.Update(usuario);
            await _authService.RevocarTodosLosTokensUsuarioAsync(usuario.UsuarioId);
            await _context.SaveChangesAsync();

            return Ok(new { mensaje = "Contraseña actualizada con éxito." });
        }

        private string GenerarJwtToken(Usuario usuario)
        {
            var jwtSettings = _configuration.GetSection("Jwt");

            string secretKey = jwtSettings["Key"] ?? throw new InvalidOperationException("La clave JWT no está configurada.");
            var key = Encoding.UTF8.GetBytes(secretKey);

            string nombreRoles = usuario.Roles?.NombreRoles ?? "Carpintero";
            int minutosExpiracion = int.TryParse(jwtSettings["AccessTokenMinutes"], out int mins) ? mins : 60;

            var claims = new[]
            {
                new Claim(ClaimTypes.NameIdentifier, usuario.UsuarioId.ToString()),
                new Claim(JwtRegisteredClaimNames.Sub, usuario.UsuarioId.ToString()),
                new Claim(JwtRegisteredClaimNames.Email, usuario.Email),
                new Claim(ClaimTypes.Role, nombreRoles)
            };

            var tokenDescriptor = new SecurityTokenDescriptor
            {
                Subject = new ClaimsIdentity(claims),
                Expires = DateTime.UtcNow.AddMinutes(minutosExpiracion),
                Issuer = jwtSettings["Issuer"],
                Audience = jwtSettings["Audience"],
                SigningCredentials = new SigningCredentials(new SymmetricSecurityKey(key), SecurityAlgorithms.HmacSha256Signature)
            };

            var tokenHandler = new JwtSecurityTokenHandler();
            var token = tokenHandler.CreateToken(tokenDescriptor);
            return tokenHandler.WriteToken(token);
        }
    }
}