using System;
using System.Net;
using System.Net.Http;
using System.Net.Http.Headers;
using System.Threading;
using System.Threading.Tasks;
using Microsoft.Extensions.DependencyInjection;

namespace FrontendCarpinteria.Services
{
    public class JwtTokenHandler : DelegatingHandler
    {
        private readonly IServiceProvider _serviceProvider;

        public JwtTokenHandler(IServiceProvider serviceProvider)
        {
            _serviceProvider = serviceProvider;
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

            var authService = _serviceProvider.GetRequiredService<AuthService>();

            string? token = await authService.ObtenerTokenAsync();
            if (!string.IsNullOrEmpty(token))
            {
                request.Headers.Authorization = new AuthenticationHeaderValue("Bearer", token);
            }

            var response = await base.SendAsync(request, cancellationToken);

            if (response.StatusCode == HttpStatusCode.Unauthorized && !skipRefresh)
            {
                bool renovado = await authService.RefrescarTokenAsync();
                if (renovado)
                {
                    var nuevoToken = await authService.ObtenerTokenAsync();
                    if (!string.IsNullOrEmpty(nuevoToken))
                    {
                        var reintento = await ClonarRequestAsync(request, nuevoToken);
                        response.Dispose();
                        return await base.SendAsync(reintento, cancellationToken);
                    }
                }
            }

            return response;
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