using System;
using System.Net.Http;
using System.Net.Http.Json;
using System.Threading;
using System.Threading.Tasks;
using FrontendCarpinteria.DTOs;
using FrontendCarpinteria.Models;
using Microsoft.Maui.Storage;

namespace FrontendCarpinteria.Services
{
    public class AuthService
    {
        private readonly HttpClient _httpClient;

        private static string? _tokenActual;
        private static string? _refreshTokenActual;
        private static readonly SemaphoreSlim _refreshLock = new(1, 1);

        private const string TokenKey = "auth_token";
        private const string TokenFallbackKey = "auth_token_fallback";
        private const string RefreshTokenKey = "auth_refresh_token";
        private const string RefreshTokenFallbackKey = "auth_refresh_token_fallback";

        public AuthService(HttpClient httpClient)
        {
            _httpClient = httpClient;
        }

        public async Task<bool> LoginAsync(string email, string password)
        {
            var loginData = new LoginRequest { Email = email, Password = password };

            var response = await _httpClient.PostAsJsonAsync("api/Auth/login", loginData);

            if (response.IsSuccessStatusCode)
            {
                var resultado = await response.Content.ReadFromJsonAsync<LoginResponse>();
                if (resultado != null && !string.IsNullOrEmpty(resultado.Token))
                {
                    await GuardarSesionAsync(resultado.Token, resultado.RefreshToken);
                    return true;
                }
            }

            return false;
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
                    if (response.StatusCode == System.Net.HttpStatusCode.Unauthorized ||
                        response.StatusCode == System.Net.HttpStatusCode.BadRequest)
                    {
                        await LimpiarSesionLocalAsync();
                    }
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

                await GuardarSesionAsync(renovado.Token, nuevoRefresh);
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

        public async Task<bool> RegisterAsync(RegisterRequest model)
        {
            var response = await _httpClient.PostAsJsonAsync("api/Auth/register", model);
            return response.IsSuccessStatusCode;
        }

        public async Task<bool> ForgotPasswordAsync(string email)
        {
            var model = new ForgotPasswordRequest { Email = email };
            var response = await _httpClient.PostAsJsonAsync("api/Auth/forgot-password", model);
            return response.IsSuccessStatusCode;
        }

        public async Task<bool> ResetPasswordAsync(string email, string codigoOtp, string nuevaPassword)
        {
            var model = new ResetPasswordRequest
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

            _tokenActual = await LeerValorAsync(TokenKey, TokenFallbackKey);
            return _tokenActual;
        }

        public async Task<string?> ObtenerRefreshTokenAsync()
        {
            if (!string.IsNullOrEmpty(_refreshTokenActual))
            {
                return _refreshTokenActual;
            }

            _refreshTokenActual = await LeerValorAsync(RefreshTokenKey, RefreshTokenFallbackKey);
            return _refreshTokenActual;
        }

        private static async Task GuardarSesionAsync(string accessToken, string? refreshToken)
        {
            _tokenActual = accessToken;
            await GuardarValorAsync(TokenKey, TokenFallbackKey, accessToken);

            if (!string.IsNullOrWhiteSpace(refreshToken))
            {
                _refreshTokenActual = refreshToken;
                await GuardarValorAsync(RefreshTokenKey, RefreshTokenFallbackKey, refreshToken);
            }
        }

        private static async Task LimpiarSesionLocalAsync()
        {
            _tokenActual = null;
            _refreshTokenActual = null;

            try
            {
                SecureStorage.Default.Remove(TokenKey);
            }
            catch { }

            try
            {
                SecureStorage.Default.Remove(RefreshTokenKey);
            }
            catch { }

            Preferences.Default.Remove(TokenFallbackKey);
            Preferences.Default.Remove(RefreshTokenFallbackKey);
            await Task.CompletedTask;
        }

        private static async Task GuardarValorAsync(string secureKey, string fallbackKey, string valor)
        {
            try
            {
                await SecureStorage.Default.SetAsync(secureKey, valor);
                Preferences.Default.Remove(fallbackKey);
            }
            catch
            {
                Preferences.Default.Set(fallbackKey, valor);
            }
        }

        private static async Task<string?> LeerValorAsync(string secureKey, string fallbackKey)
        {
            string? valor = null;

            try
            {
                valor = await SecureStorage.Default.GetAsync(secureKey);
            }
            catch
            {
                valor = null;
            }

            if (string.IsNullOrEmpty(valor))
            {
                var fallback = Preferences.Default.Get(fallbackKey, string.Empty);
                valor = string.IsNullOrEmpty(fallback) ? null : fallback;
            }

            return valor;
        }
    }
}