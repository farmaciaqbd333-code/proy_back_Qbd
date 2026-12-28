using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;
using Proy_back_QBD.Data;
using Proy_back_QBD.Services;

namespace Proy_back_QBD.Controllers;

/// <summary>Datos públicos de una sede. No incluye al encargado ni los mensajes internos.</summary>
public class SedeWebRes
{
    public int Id { get; set; }
    public required string Nombre { get; set; }
    public string? Direccion { get; set; }
    public string? Telefono { get; set; }
    /// <summary>Una línea por grupo de días iguales, p. ej. "Lunes a sábado: 09:00 a 19:00". Vacío = sin horario cargado.</summary>
    public List<string> Horario { get; set; } = new();
}

/// <summary>Sedes para la página web pública: lo que se registra en Gestión de Sedes.</summary>
[ApiController]
[Route("api/web/sedes")]
[AllowAnonymous]
public class SedesWebController : ControllerBase
{
    /// <summary>Registros de prueba que no deben verse en la web.</summary>
    private static readonly HashSet<string> Ocultas = new(StringComparer.OrdinalIgnoreCase) { "string", "prueba" };

    private readonly ApiContext _context;
    public SedesWebController(ApiContext context) => _context = context;

    [HttpGet]
    [ResponseCache(Duration = 60)]
    public async Task<ActionResult<List<SedeWebRes>>> Listar(CancellationToken ct) => Ok(await Publicas(_context, ct));

    /// <summary>Sedes visibles al público (también las usa el asistente de la web).</summary>
    public static async Task<List<SedeWebRes>> Publicas(ApiContext context, CancellationToken ct = default)
    {
        var sedes = await context.Sedes.AsNoTracking().OrderBy(s => s.Id)
            .Select(s => new { s.Id, s.Nombre, s.Direccion, s.Telefono, s.HorarioJson }).ToListAsync(ct);
        return sedes
            .Where(s => !string.IsNullOrWhiteSpace(s.Nombre) && !Ocultas.Contains(s.Nombre.Trim()))
            .Select(s => new SedeWebRes
            {
                Id = s.Id,
                Nombre = s.Nombre!.Trim(),
                Direccion = string.IsNullOrWhiteSpace(s.Direccion) ? null : s.Direccion.Trim(),
                Telefono = TelefonoValido(s.Telefono),
                Horario = SedeHorario.Resumen(SedeHorario.DesdeJson(s.HorarioJson)),
            })
            .ToList();
    }

    /// <summary>null si no es un teléfono real ("Sin teléfono", "000-000-000").</summary>
    private static string? TelefonoValido(string? telefono)
    {
        var digitos = (telefono ?? "").Where(char.IsDigit).ToList();
        return digitos.Count >= 6 && digitos.Any(d => d != '0') ? telefono!.Trim() : null;
    }
}
