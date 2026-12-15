using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;
using TP5_Servicios_API_REST.Data;

[ApiController]
[Route("api/uploads")]
[Authorize]
public class UploadsController : ControllerBase
{
    private readonly IWebHostEnvironment _env;
    private readonly AppDbContext _db; // Reemplazá por el nombre real de tu DbContext
    private static readonly string[] ExtensionesPermitidas = [".jpg", ".jpeg", ".png", ".webp"];
    private const long MaxBytes = 5 * 1024 * 1024; // 5 MB

    public UploadsController(IWebHostEnvironment env, AppDbContext db)
    {
        _env = env;
        _db = db;
    }

    [HttpPost("materiales")]
    [RequestSizeLimit(5 * 1024 * 1024)]
    public async Task<IActionResult> SubirImagenMaterial(IFormFile archivo, CancellationToken ct)
    {
        var resultado = await GuardarArchivoAsync(archivo, "materiales", ct);
        if (resultado.Error is not null)
            return BadRequest(resultado.Error);

        return Ok(new { url = resultado.UrlRelativa, archivo = resultado.NombreArchivo });
    }

    [HttpPost("materiales/{materialId:int}")]
    [RequestSizeLimit(5 * 1024 * 1024)]
    public async Task<IActionResult> SubirYAsignarImagenMaterial(int materialId, IFormFile archivo, CancellationToken ct)
    {
        var material = await _db.Materiales.FirstOrDefaultAsync(m => m.MaterialId == materialId, ct);
        if (material is null)
            return NotFound($"No se encontró el material con ID {materialId}.");

        var resultado = await GuardarArchivoAsync(archivo, "materiales", ct);
        if (resultado.Error is not null)
            return BadRequest(resultado.Error);

        material.ImagenUrl = resultado.UrlRelativa;
        await _db.SaveChangesAsync(ct);

        return Ok(new
        {
            materialId = material.MaterialId,
            url = material.ImagenUrl,
            archivo = resultado.NombreArchivo
        });
    }

    private async Task<(string? UrlRelativa, string? NombreArchivo, string? Error)> GuardarArchivoAsync(
        IFormFile? archivo,
        string subcarpeta,
        CancellationToken ct)
    {
        if (archivo is null || archivo.Length == 0)
            return (null, null, "No se recibió ningún archivo.");

        if (archivo.Length > MaxBytes)
            return (null, null, "El archivo supera el límite de 5 MB.");

        var ext = Path.GetExtension(archivo.FileName).ToLowerInvariant();
        if (!ExtensionesPermitidas.Contains(ext))
            return (null, null, "Formato no permitido. Usá JPG, PNG o WEBP.");

        var webRoot = _env.WebRootPath ?? Path.Combine(AppContext.BaseDirectory, "wwwroot");
        var destinoDir = Path.Combine(webRoot, "uploads", subcarpeta);
        Directory.CreateDirectory(destinoDir);

        var nombreArchivo = $"{Guid.NewGuid():N}{ext}";
        var rutaFisica = Path.Combine(destinoDir, nombreArchivo);

        await using var stream = System.IO.File.Create(rutaFisica);
        await archivo.CopyToAsync(stream, ct);

        return ($"/uploads/{subcarpeta}/{nombreArchivo}", nombreArchivo, null);
    }
}