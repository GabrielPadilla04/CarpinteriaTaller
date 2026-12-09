using System.Security.Cryptography;
using System.Text;
using Microsoft.EntityFrameworkCore;
using TP5_Servicios_API_REST.Data;
using TP5_Servicios_API_REST.Models;

namespace TP5_Servicios_API_REST.Services
{
    public class AuthService
    {
        private readonly AppDbContext _context;
        private readonly IConfiguration _configuration;

        public AuthService(AppDbContext context, IConfiguration configuration)
        {
            _context = context;
            _configuration = configuration;
        }

        public async Task<string> EmitirRefreshTokenAsync(int usuarioId)
        {
            string tokenPlano = GenerarTokenAleatorio();
            string tokenHash = CalcularSha256(tokenPlano);
            int diasExpiracion = ObtenerDiasRefreshToken();

            var entidad = new RefreshToken
            {
                UsuarioId = usuarioId,
                TokenHash = tokenHash,
                FechaCreacion = DateTime.UtcNow,
                FechaExpiracion = DateTime.UtcNow.AddDays(diasExpiracion),
                Revocado = false
            };

            _context.RefreshTokens.Add(entidad);
            await _context.SaveChangesAsync();

            return tokenPlano;
        }

        public async Task<(string AccessToken, string RefreshToken, int RolesId)?> RotarRefreshTokenAsync(
            string refreshTokenPlano,
            Func<Usuario, string> generarAccessToken)
        {
            string hashActual = CalcularSha256(refreshTokenPlano);

            var tokenDb = await _context.RefreshTokens
                .Include(rt => rt.Usuario)
                    .ThenInclude(u => u!.Roles)
                .FirstOrDefaultAsync(rt => rt.TokenHash == hashActual);

            if (tokenDb == null || tokenDb.Usuario == null)
                return null;

            if (tokenDb.Revocado || tokenDb.FechaExpiracion <= DateTime.UtcNow)
                return null;

            string nuevoTokenPlano = GenerarTokenAleatorio();
            string nuevoTokenHash = CalcularSha256(nuevoTokenPlano);
            int diasExpiracion = ObtenerDiasRefreshToken();

            tokenDb.Revocado = true;
            tokenDb.ReemplazadoPorHash = nuevoTokenHash;

            var nuevoRegistro = new RefreshToken
            {
                UsuarioId = tokenDb.UsuarioId,
                TokenHash = nuevoTokenHash,
                FechaCreacion = DateTime.UtcNow,
                FechaExpiracion = DateTime.UtcNow.AddDays(diasExpiracion),
                Revocado = false
            };

            _context.RefreshTokens.Add(nuevoRegistro);
            await _context.SaveChangesAsync();

            string nuevoAccessToken = generarAccessToken(tokenDb.Usuario);
            return (nuevoAccessToken, nuevoTokenPlano, tokenDb.Usuario.RolesId);
        }

        public async Task RevocarRefreshTokenAsync(string refreshTokenPlano)
        {
            string hash = CalcularSha256(refreshTokenPlano);
            var tokenDb = await _context.RefreshTokens.FirstOrDefaultAsync(rt => rt.TokenHash == hash);

            if (tokenDb != null && !tokenDb.Revocado)
            {
                tokenDb.Revocado = true;
                await _context.SaveChangesAsync();
            }
        }

        public async Task RevocarTodosLosTokensUsuarioAsync(int usuarioId)
        {
            var tokensActivos = await _context.RefreshTokens
                .Where(rt => rt.UsuarioId == usuarioId && !rt.Revocado)
                .ToListAsync();

            foreach (var t in tokensActivos)
            {
                t.Revocado = true;
            }
        }

        private int ObtenerDiasRefreshToken()
        {
            var raw = _configuration["Jwt:RefreshTokenDays"];
            return int.TryParse(raw, out int dias) && dias > 0 ? dias : 7;
        }

        private static string GenerarTokenAleatorio()
        {
            byte[] bytes = RandomNumberGenerator.GetBytes(64);
            return Convert.ToBase64String(bytes);
        }

        private static string CalcularSha256(string input)
        {
            byte[] bytes = SHA256.HashData(Encoding.UTF8.GetBytes(input));
            return Convert.ToHexString(bytes);
        }
    }
}