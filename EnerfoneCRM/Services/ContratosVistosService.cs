using System.Data;
using System.Text.Json;
using EnerfoneCRM.Data;
using EnerfoneCRM.Models;
using Microsoft.EntityFrameworkCore;

namespace EnerfoneCRM.Services;

public sealed class ContratosVistosService(DbContextProvider provider, AuthService auth)
{
    private (int Empresa, int Usuario) Identidad()
    {
        if (!auth.EstaAutenticado || !auth.PuedeVerContratos || auth.EmpresaId <= 0)
            throw new UnauthorizedAccessException("Se necesita una empresa y un usuario con acceso a contratos.");
        return (auth.EmpresaId, auth.UsuarioActual!.Id);
    }

    public async Task<Dictionary<int, DateTime>> ObtenerAsync()
    {
        var identidad = Identidad();
        await using var context = provider.CreateDbContext();
        var vistos = await ObtenerAsync(context, identidad.Usuario);
        if (Identidad() != identidad)
            throw new UnauthorizedAccessException("La sesión o empresa cambió durante la operación.");
        return vistos;
    }

    public async Task GuardarAsync(IReadOnlyDictionary<int, DateTime> vistos)
    {
        var identidad = Identidad();
        await using var context = provider.CreateDbContext();
        await GuardarAsync(context, identidad.Usuario, vistos);
        if (Identidad() != identidad)
            throw new UnauthorizedAccessException("La sesión o empresa cambió durante la operación.");
    }

    internal static async Task<Dictionary<int, DateTime>> ObtenerAsync(ApplicationDbContext context, int usuarioId)
    {
        var registro = await context.Set<LecturaAvisosContratos>()
            .AsNoTracking().SingleOrDefaultAsync(v => v.UsuarioId == usuarioId);
        return registro == null ? new() : Leer(registro.ContratosVistos);
    }

    internal static async Task GuardarAsync(ApplicationDbContext context, int usuarioId, IReadOnlyDictionary<int, DateTime> vistos)
    {
        if (vistos.Count == 0) return;
        await using var transaccion = context.Database.IsRelational()
            ? await context.Database.BeginTransactionAsync(IsolationLevel.Serializable)
            : null;

        var ids = vistos.Keys.ToArray();
        var contratos = await context.Contratos.Where(c => ids.Contains(c.Id) && c.FechaModificacion.HasValue)
            .Select(c => new { c.Id, Fecha = c.FechaModificacion!.Value }).ToListAsync();
        var registro = await context.Set<LecturaAvisosContratos>()
            .SingleOrDefaultAsync(v => v.UsuarioId == usuarioId);
        var guardados = registro == null ? new Dictionary<int, DateTime>() : Leer(registro.ContratosVistos);

        foreach (var contrato in contratos)
        {
            var fecha = vistos[contrato.Id] < contrato.Fecha ? vistos[contrato.Id] : contrato.Fecha;
            if (!guardados.TryGetValue(contrato.Id, out var anterior) || fecha > anterior)
                guardados[contrato.Id] = fecha;
        }

        if (registro == null)
        {
            registro = new LecturaAvisosContratos { UsuarioId = usuarioId };
            context.Set<LecturaAvisosContratos>().Add(registro);
        }
        registro.ContratosVistos = JsonSerializer.Serialize(guardados);
        await context.SaveChangesAsync();
        if (transaccion != null) await transaccion.CommitAsync();
    }

    private static Dictionary<int, DateTime> Leer(string json) =>
        JsonSerializer.Deserialize<Dictionary<int, DateTime>>(json)
        ?? throw new InvalidOperationException("El estado de lectura de los avisos no es válido.");
}
