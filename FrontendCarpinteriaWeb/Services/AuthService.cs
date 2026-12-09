using System;
using System.Linq;
using System.Net.Http;
using System.Net.Http.Json;
using System.Text.Json;
using System.Threading;
using System.Threading.Tasks;
using Microsoft.JSInterop;
using FrontendCarpinteriaWeb.DTOs.Login;

namespace FrontendCarpinteriaWeb.Services
{
    public class AuthService
    {
        private readonly HttpClient _httpClient;
        private readonly IJSRuntime _jsRuntime;
        private static string? _tokenActual;
        private static string? _refreshTokenActual;
        private static int? _rolIdActual;
        private static readonly SemaphoreSlim _refreshLock = new(1, 1);

        private const string AccessTokenKey = "auth_token";
        private const string RefreshTokenKey = "auth_refresh_token";
        private const string RolIdKey = "auth_roles_id";

        public AuthService(HttpClient httpClient, IJSRuntime jsRuntime)
        {
            _httpClient = httpClient;
            _jsRuntime = jsRuntime;
        }

        public async Task<LoginResponse?> LoginAsync(string email, string password)
        {
            var loginData = new LoginRequest { Email = email, Password = password };
            var response = await _httpClient.PostAsJsonAsync("api/Auth/login", loginData);

            if (response.IsSuccessStatusCode)
            {
                var resultado = await response.Content.ReadFromJsonAsync<LoginResponse>();
                if (resultado != null && !string.IsNullOrEmpty(resultado.Token))
                {
                    await GuardarSesionAsync(resultado.Token, resultado.RefreshToken, resultado.RolesId);
                    return resultado;
                }
            }

            return null;
        }

        public async Task<bool> RefrescarTokenAsync()
        {
            await _refreshLock.WaitAsync();
            try
            {
                var refreshToken = await ObtenerRefreshTokenAsync();
                if (string.IsNullOrWhiteSpace(refreshToken))
                {
                    return false;
                }

                var request = new HttpRequestMessage(HttpMethod.Post, "api/Auth/refresh")
                {
                    Content = JsonContent.Create(new { RefreshToken = refreshToken })
                };
                request.Headers.Add("X-Skip-Refresh", "true");

                var response = await _httpClient.SendAsync(request);
                if (!response.IsSuccessStatusCode)
                {
                    await LimpiarSesionLocalAsync();
                    return false;
                }

                var renovado = await response.Content.ReadFromJsonAsync<LoginResponse>();
                if (renovado == null || string.IsNullOrWhiteSpace(renovado.Token))
                {
                    await LimpiarSesionLocalAsync();
                    return false;
                }

                var nuevoRefresh = !string.IsNullOrWhiteSpace(renovado.RefreshToken)
                    ? renovado.RefreshToken
                    : refreshToken;

                int? rolId = renovado.RolesId > 0 ? renovado.RolesId : await ObtenerRolIdAsync();
                await GuardarSesionAsync(renovado.Token, nuevoRefresh, rolId);
                return true;
            }
            catch
            {
                return false;
            }
            finally
            {
                _refreshLock.Release();
            }
        }

        public async Task<int?> ObtenerRolIdAsync()
        {
            if (_rolIdActual.HasValue && _rolIdActual.Value > 0)
            {
                return _rolIdActual.Value;
            }

            try
            {
                var raw = await _jsRuntime.InvokeAsync<string?>("localStorage.getItem", RolIdKey);
                if (int.TryParse(raw, out int parsed) && parsed > 0)
                {
                    _rolIdActual = parsed;
                    return parsed;
                }
            }
            catch { }

            return null;
        }

        public async Task<bool> EsAdministradorAsync()
        {
            var rolId = await ObtenerRolIdAsync();
            if (rolId.HasValue)
            {
                // Ajustá el ID si tu rol Administrador en la BD no es 1 (por ejemplo, si 1 = Admin y 2 = Carpintero)
                return rolId.Value == 1;
            }

            var token = await ObtenerTokenAsync();
            if (string.IsNullOrWhiteSpace(token))
                return false;

            var rolJwt = ExtraerRolDesdeJwt(token);
            if (string.IsNullOrWhiteSpace(rolJwt))
                return false;

            var limpio = rolJwt.Trim().ToLowerInvariant();
            return limpio == "1" || limpio == "admin" || limpio == "administrador" || limpio.Contains("admin");
        }

        public async Task<string> ObtenerNombreUsuarioAsync()
        {
            var token = await ObtenerTokenAsync();
            if (!string.IsNullOrWhiteSpace(token))
            {
                var nombreJwt = ExtraerNombreDesdeJwt(token);
                if (!string.IsNullOrWhiteSpace(nombreJwt))
                {
                    return nombreJwt.Trim();
                }
            }

            return "Admin";
        }

        public async Task<bool> RegisterAsync(RegisterRequest model)
        {
            var response = await _httpClient.PostAsJsonAsync("api/Auth/register", model);
            return response.IsSuccessStatusCode;
        }

        public async Task<bool> ForgotPasswordAsync(string email)
        {
            var model = new { Email = email };
            var response = await _httpClient.PostAsJsonAsync("api/Auth/forgot-password", model);
            return response.IsSuccessStatusCode;
        }

        public async Task<bool> ResetPasswordAsync(string email, string codigoOtp, string nuevaPassword)
        {
            var model = new
            {
                Email = email,
                CodigoOtp = codigoOtp,
                NuevaPassword = nuevaPassword
            };
            var response = await _httpClient.PostAsJsonAsync("api/Auth/reset-password", model);
            return response.IsSuccessStatusCode;
        }

        public async Task LogoutAsync()
        {
            var refreshToken = await ObtenerRefreshTokenAsync();
            if (!string.IsNullOrWhiteSpace(refreshToken))
            {
                try
                {
                    var request = new HttpRequestMessage(HttpMethod.Post, "api/Auth/logout")
                    {
                        Content = JsonContent.Create(new { RefreshToken = refreshToken })
                    };
                    request.Headers.Add("X-Skip-Refresh", "true");
                    await _httpClient.SendAsync(request);
                }
                catch { }
            }

            await LimpiarSesionLocalAsync();
        }

        public async Task<string?> ObtenerTokenAsync()
        {
            if (!string.IsNullOrEmpty(_tokenActual))
            {
                return _tokenActual;
            }

            try
            {
                _tokenActual = await _jsRuntime.InvokeAsync<string?>(
                    "localStorage.getItem", AccessTokenKey);
            }
            catch
            {
                _tokenActual = null;
            }

            return _tokenActual;
        }

        public async Task<string?> ObtenerRefreshTokenAsync()
        {
            if (!string.IsNullOrEmpty(_refreshTokenActual))
            {
                return _refreshTokenActual;
            }

            try
            {
                _refreshTokenActual = await _jsRuntime.InvokeAsync<string?>(
                    "localStorage.getItem", RefreshTokenKey);
            }
            catch
            {
                _refreshTokenActual = null;
            }

            return _refreshTokenActual;
        }

        private async Task GuardarSesionAsync(string accessToken, string? refreshToken, int? rolesId)
        {
            _tokenActual = accessToken;
            if (!string.IsNullOrWhiteSpace(refreshToken))
            {
                _refreshTokenActual = refreshToken;
            }
            if (rolesId.HasValue && rolesId.Value > 0)
            {
                _rolIdActual = rolesId.Value;
            }

            try
            {
                await _jsRuntime.InvokeVoidAsync("localStorage.setItem", AccessTokenKey, accessToken);
                if (!string.IsNullOrWhiteSpace(refreshToken))
                {
                    await _jsRuntime.InvokeVoidAsync("localStorage.setItem", RefreshTokenKey, refreshToken);
                }
                if (rolesId.HasValue && rolesId.Value > 0)
                {
                    await _jsRuntime.InvokeVoidAsync("localStorage.setItem", RolIdKey, rolesId.Value.ToString());
                }
            }
            catch { }
        }

        private async Task LimpiarSesionLocalAsync()
        {
            _tokenActual = null;
            _refreshTokenActual = null;
            _rolIdActual = null;

            try
            {
                await _jsRuntime.InvokeVoidAsync("localStorage.removeItem", AccessTokenKey);
                await _jsRuntime.InvokeVoidAsync("localStorage.removeItem", RefreshTokenKey);
                await _jsRuntime.InvokeVoidAsync("localStorage.removeItem", RolIdKey);
            }
            catch { }
        }

        private static string? ExtraerNombreDesdeJwt(string jwt)
        {
            try
            {
                var partes = jwt.Split('.');
                if (partes.Length < 2) return null;

                string payload = partes[1].Replace('-', '+').Replace('_', '/');
                switch (payload.Length % 4)
                {
                    case 2: payload += "=="; break;
                    case 3: payload += "="; break;
                }

                var jsonBytes = Convert.FromBase64String(payload);
                using var doc = JsonDocument.Parse(jsonBytes);
                var root = doc.RootElement;

                foreach (var key in new[]
                         {
                             "nombre",
                             "Nombre",
                             "name",
                             "unique_name",
                             "given_name",
                             "http://schemas.xmlsoap.org/ws/2005/05/identity/claims/name",
                             "http://schemas.xmlsoap.org/ws/2005/05/identity/claims/givenname",
                             "email",
                             "http://schemas.xmlsoap.org/ws/2005/05/identity/claims/emailaddress"
                         })
                {
                    if (!root.TryGetProperty(key, out var prop)) continue;
                    if (prop.ValueKind == JsonValueKind.String)
                    {
                        var valor = prop.GetString()?.Trim();
                        if (!string.IsNullOrWhiteSpace(valor))
                        {
                            return valor;
                        }
                    }
                }
            }
            catch { }

            return null;
        }

        private static string? ExtraerRolDesdeJwt(string jwt)
        {
            try
            {
                var partes = jwt.Split('.');
                if (partes.Length < 2) return null;

                string payload = partes[1].Replace('-', '+').Replace('_', '/');
                switch (payload.Length % 4)
                {
                    case 2: payload += "=="; break;
                    case 3: payload += "="; break;
                }

                var jsonBytes = Convert.FromBase64String(payload);
                using var doc = JsonDocument.Parse(jsonBytes);
                var root = doc.RootElement;

                foreach (var key in new[]
                         {
                             "role",
                             "roles",
                             "rol",
                             "roleId",
                             "rolesId",
                             "http://schemas.microsoft.com/ws/2008/06/identity/claims/role"
                         })
                {
                    if (!root.TryGetProperty(key, out var prop)) continue;

                    if (prop.ValueKind == JsonValueKind.String)
                        return prop.GetString();

                    if (prop.ValueKind == JsonValueKind.Number && prop.TryGetInt32(out int num))
                        return num.ToString();

                    if (prop.ValueKind == JsonValueKind.Array)
                    {
                        var primero = prop.EnumerateArray().FirstOrDefault();
                        if (primero.ValueKind == JsonValueKind.String)
                            return primero.GetString();
                        if (primero.ValueKind == JsonValueKind.Number && primero.TryGetInt32(out int numArr))
                            return numArr.ToString();
                    }
                }
            }
            catch { }

            return null;
        }
    }
}