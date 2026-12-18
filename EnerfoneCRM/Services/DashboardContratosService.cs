using EnerfoneCRM.Models;

namespace EnerfoneCRM.Services;

public sealed class DashboardContratosService(ContratoService contratos, DbContextProvider provider, AuthService auth)
{
    public async Task<(List<Contrato> Contratos, RenovacionesConfiguracion Configuracion)> ObtenerAsync()
    {
        if (!auth.EstaAutenticado || !auth.PuedeVerContratos || auth.EmpresaId <= 0)
            throw new UnauthorizedAccessException("No tienes acceso a los contratos.");
        var empresa = auth.EmpresaId;
        var usuario = auth.UsuarioActual!;
        var datos = await contratos.ObtenerTodosPorTipoAsync("", usuario.Rol, usuario.NombreUsuario, usuario.Id);
        await using var context = provider.CreateDbContext();
        var config = await RenovacionesService.ConfiguracionAsync(context);
        if (auth.EmpresaId != empresa || auth.UsuarioActual?.Id != usuario.Id)
            throw new UnauthorizedAccessException("La sesión o empresa cambió durante la operación.");
        return (datos, config);
    }

    public static bool Caducado(Contrato contrato, RenovacionesConfiguracion config, DateTime hoy) =>
        RenovacionesReglas.EsVisible(contrato, config, 0, hoy) &&
        RenovacionesReglas.DiasRestantes(contrato, hoy) < 0;

    public static bool Activo(Contrato contrato) => contrato.Estado is "Activo" or "Act/Facturable";

    public static string Compania(Contrato contrato) => (contrato.Tipo switch
    {
        "telefonia" => contrato.OperadoraTel,
        "alarma" => contrato.EmpresaAlarma,
        _ => contrato.EnComercializadora
    })?.Trim() is { Length: > 0 } nombre ? nombre : "Sin compañía";

    public static IEnumerable<Contrato> Filtrar(IEnumerable<Contrato> contratos, RenovacionesConfiguracion config,
        DateTime hoy, string? modalidad = null, string? estado = null, string? compania = null,
        string? grupo = null, DateTime? desde = null, DateTime? hasta = null)
    {
        if (!string.IsNullOrEmpty(modalidad)) contratos = contratos.Where(c => c.Tipo == modalidad);
        if (estado != null) contratos = contratos.Where(c => (c.Estado ?? "") == estado);
        if (compania != null) contratos = contratos.Where(c => Compania(c) == compania);
        if (grupo == "activos") contratos = contratos.Where(Activo);
        if (grupo == "caducados") contratos = contratos.Where(c => Caducado(c, config, hoy));
        if (desde.HasValue) contratos = contratos.Where(c => c.FechaCreacion?.Date >= desde.Value.Date);
        if (hasta.HasValue) contratos = contratos.Where(c => c.FechaCreacion?.Date <= hasta.Value.Date);
        return contratos;
    }

    public static List<MesDashboard> Meses(IEnumerable<Contrato> contratos, RenovacionesConfiguracion config, DateTime hoy, int cantidad)
    {
        var datos = contratos.ToList();
        var inicio = new DateTime(hoy.Year, hoy.Month, 1).AddMonths(1 - cantidad);
        return Enumerable.Range(0, cantidad).Select(i =>
        {
            var desde = inicio.AddMonths(i);
            var hasta = desde.AddMonths(1).AddDays(-1);
            var filas = Filtrar(datos, config, hoy, desde: desde, hasta: hasta).ToList();
            return new MesDashboard(desde, hasta, filas.Count(Activo), filas.Count(c => Caducado(c, config, hoy)));
        }).ToList();
    }
}

public record MesDashboard(DateTime Desde, DateTime Hasta, int Activos, int Caducados);
