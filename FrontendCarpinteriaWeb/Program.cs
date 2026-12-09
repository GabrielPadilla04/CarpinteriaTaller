using FrontendCarpinteriaWeb;
using FrontendCarpinteriaWeb.Services;
using Microsoft.AspNetCore.Components;
using Microsoft.AspNetCore.Components.Web;
using Microsoft.AspNetCore.Components.WebAssembly.Hosting;
using Microsoft.Extensions.DependencyInjection;
using MudBlazor;
using MudBlazor.Services;

var builder = WebAssemblyHostBuilder.CreateDefault(args);
builder.RootComponents.Add<App>("#app");
builder.RootComponents.Add<HeadOutlet>("head::after");

builder.Services.AddMudServices();

// Ocultar mensajes informativos/debug en pantalla (se mantienen logs en consola)
var mudSnackbarDescriptor = builder.Services.LastOrDefault(d => d.ServiceType == typeof(ISnackbar));
if (mudSnackbarDescriptor is not null)
{
    builder.Services.Remove(mudSnackbarDescriptor);
    builder.Services.Add(new ServiceDescriptor(
        typeof(ISnackbar),
        sp =>
        {
            var original = mudSnackbarDescriptor.ImplementationFactory != null
                ? (ISnackbar)mudSnackbarDescriptor.ImplementationFactory(sp)
                : (ISnackbar)ActivatorUtilities.CreateInstance(sp, mudSnackbarDescriptor.ImplementationType!);
            return new SnackbarFiltroProduccion(original);
        },
        mudSnackbarDescriptor.Lifetime));
}

// Registrar el manejador de tokens
builder.Services.AddTransient<JwtTokenHandler>();

// Registrar AuthService
builder.Services.AddScoped<AuthService>();

// Configurar el HttpClient para que pase obligatoriamente por el JwtTokenHandler
builder.Services.AddHttpClient("ApiExterna", client =>
{
    client.BaseAddress = new Uri("https://carpinteria-api.runasp.net/");
})
.AddHttpMessageHandler<JwtTokenHandler>();

// Hacer que el HttpClient por defecto inyectado con @inject use la configuración con el handler
builder.Services.AddScoped(sp => sp.GetRequiredService<IHttpClientFactory>().CreateClient("ApiExterna"));

await builder.Build().RunAsync();

public class SnackbarFiltroProduccion : ISnackbar
{
    private readonly ISnackbar _inner;

    public SnackbarFiltroProduccion(ISnackbar inner) => _inner = inner;

    public IEnumerable<Snackbar> ShownSnackbars => _inner.ShownSnackbars;
    public SnackbarConfiguration Configuration => _inner.Configuration;

    public event Action? OnSnackbarsUpdated
    {
        add => _inner.OnSnackbarsUpdated += value;
        remove => _inner.OnSnackbarsUpdated -= value;
    }

    private static bool DebeOcultar(string? message, Severity severity)
    {
        if (severity is Severity.Info or Severity.Normal)
            return true;

        var texto = message ?? string.Empty;
        return texto.Contains("Rol recibido", StringComparison.OrdinalIgnoreCase)
            || texto.Contains("Login OK", StringComparison.OrdinalIgnoreCase)
            || texto.Contains("Token", StringComparison.OrdinalIgnoreCase);
    }

    public Snackbar? Add(string message, Severity severity = Severity.Normal, Action<SnackbarOptions>? configure = null, string? key = null)
    {
        if (DebeOcultar(message, severity))
            return null;

        return _inner.Add(message, severity, configure, key);
    }

    public Snackbar? Add(MarkupString message, Severity severity = Severity.Normal, Action<SnackbarOptions>? configure = null, string? key = null)
    {
        if (DebeOcultar(message.Value, severity))
            return null;

        return _inner.Add(message, severity, configure, key);
    }

    public Snackbar? Add(RenderFragment message, Severity severity = Severity.Normal, Action<SnackbarOptions>? configure = null, string? key = null)
    {
        if (severity is Severity.Info or Severity.Normal)
            return null;

        return _inner.Add(message, severity, configure, key);
    }

    public Snackbar? Add<T>(Dictionary<string, object>? componentParameters = null, Severity severity = Severity.Normal, Action<SnackbarOptions>? configure = null, string? key = null)
        where T : IComponent
        => _inner.Add<T>(componentParameters, severity, configure, key);

    public void Clear() => _inner.Clear();
    public void Remove(Snackbar snackbar) => _inner.Remove(snackbar);
    public void RemoveByKey(string key) => _inner.RemoveByKey(key);
    public void Dispose() => _inner.Dispose();
}