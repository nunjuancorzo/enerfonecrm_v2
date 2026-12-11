using System.ComponentModel.DataAnnotations;
using System.Text.Json;
using EnerfoneCRM.Data;
using EnerfoneCRM.Models;
using Microsoft.EntityFrameworkCore;

namespace EnerfoneCRM.Services;

public class RenovacionesService(DbContextProvider provider, AuthService auth,
    ContratoService contratos, FicheroClienteService ficheros)
{
    private Usuario Usuario => RenovacionesReglas.PuedeAcceder(auth.UsuarioActual) && auth.EmpresaId > 0
        ? auth.UsuarioActual! : throw new UnauthorizedAccessException("No tienes acceso a Renovaciones.");

    public async Task<RenovacionesConfiguracion> ObtenerConfiguracionAsync()
    {
        _ = Usuario;
        await using var context = provider.CreateDbContext();
        return await ConfiguracionAsync(context);
    }

    internal static async Task<RenovacionesConfiguracion> ConfiguracionAsync(ApplicationDbContext context) =>
        await context.RenovacionesConfiguracion.AsNoTracking().SingleOrDefaultAsync() ??
        new RenovacionesConfiguracion { EmpresaId = context.EmpresaId };

    public async Task GuardarConfiguracionAsync(RenovacionesConfiguracion config)
    {
        if (Usuario.Rol != "Administrador")
            throw new UnauthorizedAccessException("Solo administración puede modificar la configuración.");
        ValidarConfiguracion(config);
        await using var context = provider.CreateDbContext();
        config.EmpresaId = context.EmpresaId;
        var existente = await context.RenovacionesConfiguracion.SingleOrDefaultAsync();
        if (existente == null) context.RenovacionesConfiguracion.Add(config);
        else context.Entry(existente).CurrentValues.SetValues(config);
        await context.SaveChangesAsync();
        contratos.NotificarContratosActualizados();
    }

    internal static void ValidarConfiguracion(RenovacionesConfiguracion config)
    {
        Validator.ValidateObject(config, new ValidationContext(config), true);
        ValidarMargen(config.MargenDiasDefecto, DateTime.Today);
        var estadosVisibles = RenovacionesReglas.Estados(config.EstadosVisibles);
        var permitidos = new[] { "Activo", "Act/Facturable", "En liquidación", "Liquidado" };
        if (estadosVisibles.Length == 0 || estadosVisibles.Any(e => !permitidos.Contains(e, StringComparer.OrdinalIgnoreCase)) ||
            RenovacionesReglas.Estados(config.EstadosRenovables).Length == 0 ||
            RenovacionesReglas.Estados(config.EstadosRenovables).Any(e => !estadosVisibles.Contains(e, StringComparer.OrdinalIgnoreCase)))
            throw new ValidationException("Los estados renovables deben pertenecer a los estados visibles de renovación.");
    }

    private static void ValidarMargen(int margen, DateTime hoy)
    {
        if (margen < 0 || margen > (DateTime.MaxValue.Date - hoy.Date).Days)
            throw new ValidationException("Introduce un margen de días no negativo dentro del calendario.");
    }

    internal static IQueryable<Contrato> Consulta(ApplicationDbContext context, RenovacionesConfiguracion config,
        FiltroRenovaciones filtro, DateTime hoy, Usuario usuario)
    {
        var margen = filtro.MargenDias ?? config.MargenDiasDefecto;
        ValidarMargen(margen, hoy);
        var limite = hoy.Date.AddDays(margen);
        var estados = RenovacionesReglas.Estados(config.EstadosVisibles).Select(e => e.ToLowerInvariant()).ToArray();
        var query = context.Contratos.AsNoTracking().Where(c => c.Tipo == "energia" && c.FechaActivo != null && c.Estado != null &&
            estados.Contains(c.Estado!.ToLower()) && c.RenovadoPorId == null && !c.RenovacionDescartada &&
            c.FechaActivo.Value.Date.AddYears(1) <= limite);
        if (usuario.Rol == "Colaborador") query = query.Where(c => c.UsuarioComercialId == usuario.Id);
        else if (filtro.ColaboradorId.HasValue) query = query.Where(c => c.UsuarioComercialId == filtro.ColaboradorId);
        if (filtro.SoloVencidos) query = query.Where(c => c.FechaActivo!.Value.Date.AddYears(1) < hoy.Date);
        if (filtro.SoloRenovables)
        {
            var renovables = RenovacionesReglas.Estados(config.EstadosRenovables).Select(e => e.ToLowerInvariant()).ToArray();
            query = query.Where(c => renovables.Contains(c.Estado!.ToLower()));
        }
        if (!string.IsNullOrWhiteSpace(filtro.Estado)) query = query.Where(c => c.Estado == filtro.Estado);
        if (!string.IsNullOrWhiteSpace(filtro.Comercializadora))
            query = query.Where(c => c.EnComercializadora == filtro.Comercializadora);
        if (filtro.TipoSuministro == "Luz") query = query.Where(c => c.EnCups != null && c.EnCups != "");
        if (filtro.TipoSuministro == "Gas") query = query.Where(c => c.EnCupsGas != null && c.EnCupsGas != "");
        if (!string.IsNullOrWhiteSpace(filtro.Buscar))
        {
            var texto = filtro.Buscar.Trim();
            var codigo = RenovacionesReglas.CodigoBusqueda(texto);
            int.TryParse(codigo, out var id);
            query = query.Where(c => c.Id == id || c.NombreCliente!.Contains(texto) || c.Dni!.Contains(texto) ||
                c.EnCups!.Contains(texto) || c.EnCupsGas!.Contains(texto) ||
                context.Clientes.Any(cl => cl.Id == c.IdCliente &&
                    (cl.Nombre.Contains(texto) || cl.Apellidos!.Contains(texto) || cl.DniCif!.Contains(texto))));
        }
        return query.OrderBy(c => c.FechaActivo!.Value.Date.AddYears(1)).ThenBy(c => c.Id);
    }

    public async Task<List<FilaRenovacion>> ObtenerAsync(FiltroRenovaciones filtro)
    {
        var usuario = Usuario;
        await using var context = provider.CreateDbContext();
        var config = await ConfiguracionAsync(context);
        var hoy = DateTime.Today;
        var datos = await Consulta(context, config, filtro, hoy, usuario)
            .Select(c => new
            {
                Contrato = c,
                Cliente = context.Clientes.Where(cl => cl.Id == c.IdCliente)
                    .Select(cl => cl.Nombre + " " + (cl.Apellidos ?? "")).FirstOrDefault(),
                Nif = context.Clientes.Where(cl => cl.Id == c.IdCliente).Select(cl => cl.DniCif).FirstOrDefault(),
                Colaborador = context.Usuarios.Where(u => u.Id == c.UsuarioComercialId)
                    .Select(u => u.NombreUsuario).FirstOrDefault()
            }).ToListAsync();
        return datos.Select(d => new FilaRenovacion(d.Contrato, d.Contrato.FechaActivo!.Value.Date.AddYears(1),
            RenovacionesReglas.DiasRestantes(d.Contrato, hoy), d.Cliente ?? d.Contrato.NombreCliente ?? "",
            d.Contrato.Dni ?? d.Nif ?? "", d.Colaborador ?? d.Contrato.Comercial ?? "",
            !string.IsNullOrWhiteSpace(d.Contrato.EnCups) && !string.IsNullOrWhiteSpace(d.Contrato.EnCupsGas)
                ? "Luz y Gas" : !string.IsNullOrWhiteSpace(d.Contrato.EnCupsGas) ? "Gas" : "Luz",
            RenovacionesReglas.ContieneEstado(config.EstadosRenovables, d.Contrato.Estado))).ToList();
    }

    private async Task<Contrato> ObtenerConPermisoAsync(ApplicationDbContext context, int id)
    {
        var usuario = Usuario;
        var contrato = await context.Contratos.SingleOrDefaultAsync(c => c.Id == id);
        if (contrato == null || !RenovacionesReglas.PuedeVer(usuario, contrato))
            throw new UnauthorizedAccessException("No tienes acceso a este contrato.");
        return contrato;
    }

    public async Task<List<string>> ResumenDocumentacionAsync(int contratoId)
    {
        await using var context = provider.CreateDbContext();
        var origen = await ObtenerConPermisoAsync(context, contratoId);
        var nif = await NifFirmanteAsync(context, origen);
        var dni = string.IsNullOrWhiteSpace(nif) ? null : await ficheros.ObtenerDniVigenteAsync(nif, DateTime.Today);
        return Documentacion(dni != null);
    }

    internal static List<string> Documentacion(bool dniCubierto)
    {
        var documentos = new List<string> { "Factura reciente", "Contrato firmado", "Consentimiento de venta presencial" };
        if (!dniCubierto) documentos.Insert(0, "DNI vigente del titular o representante");
        return documentos;
    }

    internal static async Task<DocumentacionRenovacionEstado> DocumentacionAsync(ApplicationDbContext context, Contrato contrato)
    {
        var nif = await NifFirmanteAsync(context, contrato);
        var dni = string.IsNullOrWhiteSpace(nif) ? null :
            await FicheroClienteService.ObtenerDniVigenteAsync(context, nif, DateTime.Today);
        var tipos = await context.FicherosContratos.Where(f => f.IdContrato == contrato.Id)
            .Select(f => f.TipoFichero).ToListAsync();
        var pendientes = Documentacion(dni != null);
        if (tipos.Contains("Factura")) pendientes.Remove("Factura reciente");
        if (tipos.Any(t => t is "Contrato firmado" or "DocumentoFirmaFirmado" or "DocumentoFirmaManual"))
            pendientes.Remove("Contrato firmado");
        if (tipos.Contains("Consentimiento de venta presencial")) pendientes.Remove("Consentimiento de venta presencial");
        return new(pendientes, dni, contrato.IdCliente, contrato.Dni);
    }

    public async Task<DocumentacionRenovacionEstado> ObtenerDocumentacionAsync(int id)
    {
        await using var context = provider.CreateDbContext();
        var contrato = await ObtenerConPermisoAsync(context, id);
        return await DocumentacionAsync(context, contrato);
    }

    public async Task GuardarDocumentoAsync(int id, string tipo, string nombre, byte[] contenido)
    {
        if (tipo is not ("Contrato firmado" or "Consentimiento de venta presencial"))
            throw new ValidationException("Selecciona un tipo de documento válido.");
        ValidarArchivo(nombre, contenido);
        await using var context = provider.CreateDbContext();
        var contrato = await ObtenerConPermisoAsync(context, id);
        if (!contrato.EsRenovacion) throw new ValidationException("El contrato no es una renovación.");
        context.FicherosContratos.Add(new FicheroContrato
            { IdContrato = id, TipoFichero = tipo, NombreFichero = nombre, Fichero = contenido });
        context.DocumentosRenovacionPendientes.RemoveRange(
            await context.DocumentosRenovacionPendientes.Where(d => d.ContratoId == id && d.Tipo == tipo).ToListAsync());
        await context.SaveChangesAsync();
    }

    public async Task GuardarDniAsync(int id, string nombre, byte[] contenido, DateTime? fecha, bool permanente)
    {
        ValidarArchivo(nombre, contenido);
        await using var context = provider.CreateDbContext();
        var contrato = await ObtenerConPermisoAsync(context, id);
        var cliente = await context.Clientes.SingleOrDefaultAsync(c => c.Id == contrato.IdCliente)
            ?? throw new ValidationException("Selecciona un cliente antes de subir el DNI.");
        var nif = await NifFirmanteAsync(context, contrato);
        var resultado = await ficheros.GuardarArchivoAsync(cliente.Id,
            cliente.TipoCliente == "Pyme" ? "DNIPyme" : "DNIParticular", nombre, contenido, fecha, permanente, nif);
        if (!resultado.exito) throw new ValidationException(resultado.mensaje);
    }

    private static void ValidarArchivo(string nombre, byte[] contenido)
    {
        if (contenido.Length == 0 || contenido.Length > 10 * 1024 * 1024 ||
            !new[] { ".pdf", ".jpg", ".jpeg", ".png" }.Contains(Path.GetExtension(nombre), StringComparer.OrdinalIgnoreCase))
            throw new ValidationException("Sube un PDF, JPG o PNG de hasta 10 MB.");
    }

    internal static async Task<string?> NifFirmanteAsync(ApplicationDbContext context, Contrato contrato)
    {
        var cliente = await context.Clientes.AsNoTracking().SingleOrDefaultAsync(c => c.Id == contrato.IdCliente);
        if (cliente == null) return contrato.Dni;
        if (cliente.TipoCliente == "Pyme") return cliente.Dni;
        // Si se ha cambiado el titular en la ficha del contrato, no reutilizar el DNI del anterior.
        return !string.IsNullOrWhiteSpace(contrato.Dni) ? contrato.Dni : cliente.DniCif;
    }

    public async Task<int> RenovarAsync(SolicitudRenovacion solicitud)
    {
        var usuario = Usuario;
        Validator.ValidateObject(solicitud, new ValidationContext(solicitud), true);
        await using var context = provider.CreateDbContext();
        await using var transaccion = context.Database.IsRelational()
            ? await context.Database.BeginTransactionAsync() : null;
        Contrato? origen;
        if (context.Database.IsRelational())
        {
            // El bloqueo y el filtro de empresa se aplican antes de crear la copia.
            var bloqueados = await context.Contratos.FromSqlInterpolated(
                $"SELECT * FROM contratos WHERE id = {solicitud.ContratoOrigenId} AND id_empresa = {context.EmpresaId} FOR UPDATE")
                .IgnoreQueryFilters().ToListAsync();
            origen = bloqueados.SingleOrDefault();
        }
        else origen = await context.Contratos.SingleOrDefaultAsync(c => c.Id == solicitud.ContratoOrigenId);
        if (origen == null) throw new UnauthorizedAccessException("No tienes acceso a este contrato.");
        var config = await ConfiguracionAsync(context);
        RenovacionesReglas.ValidarOrigen(usuario, origen, config);
        var nuevo = RenovacionesReglas.CrearCopia(origen, solicitud.Comercializadora.Trim(),
            config.EstadoInicialRenovacion, DateTime.Now);
        await AsignarTarifasAsync(context, origen, nuevo, solicitud);
        await contratos.CalcularYAsignarComisionAsync(nuevo, context);
        if (nuevo.RenovacionComisionable == false) nuevo.Comision = 0;
        context.Contratos.Add(nuevo);
        await context.SaveChangesAsync();
        origen.RenovadoPorId = nuevo.Id;
        var nif = await NifFirmanteAsync(context, nuevo);
        var dni = string.IsNullOrWhiteSpace(nif) ? null :
            await FicheroClienteService.ObtenerDniVigenteAsync(context, nif, DateTime.Today);
        if (dni != null)
            context.FicherosContratos.Add(new FicheroContrato
            {
                IdContrato = nuevo.Id, TipoFichero = "DNI", NombreFichero = dni.NombreArchivo,
                FicheroClienteId = dni.Id, Fichero = Array.Empty<byte>(),
                FechaValidez = dni.FechaValidez, ValidezPermanente = dni.ValidezPermanente,
                NifDocumento = dni.NifDocumento
            });
        foreach (var tipo in Documentacion(dni != null))
            context.DocumentosRenovacionPendientes.Add(new DocumentoRenovacionPendiente
                { ContratoId = nuevo.Id, Tipo = tipo });
        context.HistoricoCambiosContratos.AddRange(
            Historial(origen.Id, $"Renovado en {nuevo.CodigoContrato}", usuario.NombreUsuario),
            Historial(nuevo.Id, $"Renovación de {origen.CodigoContrato}", usuario.NombreUsuario));
        await context.SaveChangesAsync();
        if (transaccion != null) await transaccion.CommitAsync();
        await ActualizarEmpresaAsync(provider);
        contratos.NotificarContratosActualizados();
        return nuevo.Id;
    }

    private static async Task AsignarTarifasAsync(ApplicationDbContext context, Contrato origen, Contrato nuevo,
        SolicitudRenovacion solicitud)
    {
        if (!await context.Comercializadoras.AnyAsync(c => c.Nombre == nuevo.EnComercializadora))
            throw new ValidationException("Selecciona una comercializadora válida de la empresa.");
        nuevo.Comision = 0;
        if (!string.IsNullOrWhiteSpace(origen.EnCups))
        {
            var tarifa = await context.TarifasLuz.SingleOrDefaultAsync(t => t.Id == solicitud.TarifaLuzId);
            if (tarifa == null || !tarifa.Activa || !string.Equals(tarifa.Empresa, nuevo.EnComercializadora, StringComparison.OrdinalIgnoreCase))
                throw new ValidationException("Selecciona una tarifa de luz vigente de la comercializadora.");
            nuevo.EnTarifaId = tarifa.Id; nuevo.EnTarifa = tarifa.Nombre;
            nuevo.Comision += tarifa.Comision;
        }
        if (!string.IsNullOrWhiteSpace(origen.EnCupsGas))
        {
            var tarifa = await context.TarifasGas.SingleOrDefaultAsync(t => t.Id == solicitud.TarifaGasId);
            if (tarifa == null || !tarifa.Activa || !string.Equals(tarifa.Empresa, nuevo.EnComercializadora, StringComparison.OrdinalIgnoreCase))
                throw new ValidationException("Selecciona una tarifa de gas vigente de la comercializadora.");
            nuevo.EnTarifaGasId = tarifa.Id; nuevo.EnTarifaGas = tarifa.Nombre;
            nuevo.Comision += tarifa.Comision;
        }
        if (string.IsNullOrWhiteSpace(origen.EnCups) && string.IsNullOrWhiteSpace(origen.EnCupsGas))
            throw new ValidationException("El contrato no tiene un CUPS de luz ni de gas.");
    }

    internal static HistoricoCambioContrato Historial(int id, string dato, string usuario) => new()
        { IdContrato = id, Campo = "Renovación", Dato = dato, Usuario = usuario, FechaCambio = DateTime.Now };

    public async Task DescartarAsync(int contratoId, string motivo)
    {
        if (Usuario.Rol == "Colaborador") throw new UnauthorizedAccessException("Solo BackOffice y administración pueden descartar.");
        if (string.IsNullOrWhiteSpace(motivo) || motivo.Trim().Length > 255)
            throw new ValidationException("Introduce un motivo de entre 1 y 255 caracteres.");
        await using var context = provider.CreateDbContext();
        var contrato = await ObtenerConPermisoAsync(context, contratoId);
        if (contrato.RenovadoPorId.HasValue) throw new ValidationException("El contrato ya está renovado.");
        contrato.RenovacionDescartada = true;
        contrato.RenovacionDescartadaMotivo = motivo.Trim();
        contrato.RenovacionDescartadaPor = Usuario.Id;
        contrato.RenovacionDescartadaFecha = DateTime.Now;
        context.HistoricoCambiosContratos.Add(Historial(contratoId, $"No renovar: {motivo.Trim()}", Usuario.NombreUsuario));
        await context.SaveChangesAsync();
        await ActualizarEmpresaAsync(provider);
        contratos.NotificarContratosActualizados();
    }

    public async Task ReabrirAsync(int contratoId)
    {
        if (Usuario.Rol == "Colaborador") throw new UnauthorizedAccessException("Solo BackOffice y administración pueden reabrir.");
        await using var context = provider.CreateDbContext();
        var contrato = await ObtenerConPermisoAsync(context, contratoId);
        contrato.RenovacionDescartada = false;
        contrato.RenovacionDescartadaMotivo = null;
        contrato.RenovacionDescartadaPor = null;
        contrato.RenovacionDescartadaFecha = null;
        context.HistoricoCambiosContratos.Add(Historial(contratoId, "Renovación reabierta", Usuario.NombreUsuario));
        await context.SaveChangesAsync();
        await ActualizarEmpresaAsync(provider);
        contratos.NotificarContratosActualizados();
    }

    public async Task<NotificacionRenovaciones?> ObtenerNotificacionAsync()
    {
        var usuario = Usuario;
        await using var context = provider.CreateDbContext();
        var config = await ConfiguracionAsync(context);
        var datos = await Consulta(context, config, new(), DateTime.Today, usuario)
            .Select(c => new { c.Id, Vencido = c.FechaActivo!.Value.Date.AddYears(1) < DateTime.Today }).ToListAsync();
        return await ActualizarNotificacionAsync(context, usuario.Id, datos.Select(d => d.Id).ToArray(),
            datos.Count(d => d.Vencido), DateTime.Today);
    }

    internal static async Task<NotificacionRenovaciones?> ActualizarNotificacionAsync(ApplicationDbContext context,
        int usuarioId, int[] ids, int vencidos, DateTime hoy)
    {
        var notificacion = await context.NotificacionesRenovaciones.SingleOrDefaultAsync(n => n.UsuarioId == usuarioId);
        if (ids.Length == 0)
        {
            if (notificacion != null)
            {
                context.NotificacionesRenovaciones.Remove(notificacion);
                await context.SaveChangesAsync();
            }
            return null;
        }
        var anteriores = notificacion == null ? [] : JsonSerializer.Deserialize<int[]>(notificacion.Contratos)
            ?? throw new InvalidOperationException("La notificación de renovaciones contiene un historial inválido.");
        var nuevos = ids.Except(anteriores).Count();
        if (notificacion == null)
        {
            notificacion = new NotificacionRenovaciones { UsuarioId = usuarioId };
            context.NotificacionesRenovaciones.Add(notificacion);
        }
        notificacion.NoLeida |= nuevos > 0;
        notificacion.Nuevos = (notificacion.Fecha.Date == hoy.Date ? notificacion.Nuevos : 0) + nuevos;
        notificacion.Pendientes = ids.Length;
        notificacion.Vencidos = vencidos;
        notificacion.Contratos = JsonSerializer.Serialize(ids);
        notificacion.Fecha = hoy.Date;
        await context.SaveChangesAsync();
        return notificacion;
    }

    internal static async Task ActualizarEmpresaAsync(DbContextProvider provider)
    {
        await using var context = provider.CreateDbContext();
        var config = await ConfiguracionAsync(context);
        var hoy = DateTime.Today;
        var pendientes = await Consulta(context, config, new(), hoy, new Usuario { Rol = "Administrador" })
            .Select(c => new { c.Id, c.UsuarioComercialId, Vencido = c.FechaActivo!.Value.Date.AddYears(1) < hoy })
            .ToListAsync();
        var usuarios = await context.Usuarios.Where(u => u.Activo &&
            (u.Rol == "Administrador" || u.Rol == "Colaborador" || u.Rol == "Backoffice" && u.PuedeVerContratos))
            .ToListAsync();
        foreach (var usuario in usuarios)
        {
            var visibles = pendientes.Where(c => usuario.Rol != "Colaborador" || c.UsuarioComercialId == usuario.Id).ToList();
            await ActualizarNotificacionAsync(context, usuario.Id, visibles.Select(c => c.Id).ToArray(),
                visibles.Count(c => c.Vencido), hoy);
        }
    }

    public async Task MarcarNotificacionLeidaAsync()
    {
        var usuario = Usuario;
        await using var context = provider.CreateDbContext();
        var notificacion = await context.NotificacionesRenovaciones.SingleOrDefaultAsync(n => n.UsuarioId == usuario.Id);
        if (notificacion != null)
        {
            notificacion.NoLeida = false;
            await context.SaveChangesAsync();
        }
    }
}
