using System;
using System.Net;
using System.Net.Http;
using System.Net.Http.Headers;
using System.Threading;
using System.Threading.Tasks;
using Microsoft.AspNetCore.Components;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.JSInterop;

namespace FrontendCarpinteriaWeb.Services
{
    public class JwtTokenHandler : DelegatingHandler
    {
        private readonly IJSRuntime _jsRuntime;
        private readonly IServiceProvider _serviceProvider;
        private readonly NavigationManager _navigation;

        public JwtTokenHandler(
            IJSRuntime jsRuntime,
            IServiceProvider serviceProvider,
            NavigationManager navigation)
        {
            _jsRuntime = jsRuntime;
            _serviceProvider = serviceProvider;
            _navigation = navigation;
        }

        protected override async Task<HttpResponseMessage> SendAsync(
            HttpRequestMessage request,
            CancellationToken cancellationToken)
        {
            bool skipRefresh = request.Headers.Contains("X-Skip-Refresh");
            if (skipRefresh)
            {
                request.Headers.Remove("X-Skip-Refresh");
            }

            string? token = await LeerTokenAsync();
            if (!string.IsNullOrEmpty(token))
            {
                request.Headers.Authorization = new AuthenticationHeaderValue("Bearer", token);
            }

            var response = await base.SendAsync(request, cancellationToken);

            if (response.StatusCode == HttpStatusCode.Unauthorized && !skipRefresh)
            {
                var authService = _serviceProvider.GetRequiredService<AuthService>();
                bool renovado = await authService.RefrescarTokenAsync();

                if (renovado)
                {
                    var nuevoToken = await LeerTokenAsync();
                    if (!string.IsNullOrEmpty(nuevoToken))
                    {
                        var reintento = await ClonarRequestAsync(request, nuevoToken);
                        response.Dispose();
                        return await base.SendAsync(reintento, cancellationToken);
                    }
                }

                if (!string.Equals(_navigation.Uri, _navigation.BaseUri, StringComparison.OrdinalIgnoreCase))
                {
                    _navigation.NavigateTo("/", forceLoad: false);
                }
            }

            return response;
        }

        private async Task<string?> LeerTokenAsync()
        {
            try
            {
                return await _jsRuntime.InvokeAsync<string?>("localStorage.getItem", "auth_token");
            }
            catch
            {
                return null;
            }
        }

        private static async Task<HttpRequestMessage> ClonarRequestAsync(
            HttpRequestMessage original,
            string nuevoToken)
        {
            var clon = new HttpRequestMessage(original.Method, original.RequestUri)
            {
                Version = original.Version
            };

            if (original.Content != null)
            {
                var bytes = await original.Content.ReadAsByteArrayAsync();
                clon.Content = new ByteArrayContent(bytes);

                foreach (var header in original.Content.Headers)
                {
                    clon.Content.Headers.TryAddWithoutValidation(header.Key, header.Value);
                }
            }

            foreach (var header in original.Headers)
            {
                if (!string.Equals(header.Key, "Authorization", StringComparison.OrdinalIgnoreCase))
                {
                    clon.Headers.TryAddWithoutValidation(header.Key, header.Value);
                }
            }

            clon.Headers.Authorization = new AuthenticationHeaderValue("Bearer", nuevoToken);
            return clon;
        }
    }
}