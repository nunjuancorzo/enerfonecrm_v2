using System;
using System.Linq;
using System.Reflection;
using System.Runtime.CompilerServices;
using System.Threading.Tasks;
using EnerfoneCRM.Data;
using EnerfoneCRM.Models;
using EnerfoneCRM.Services;
using Microsoft.AspNetCore.Http;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Configuration;
using Xunit;

namespace EnerfoneCRM.Tests;

public class RenovacionesTests
{
    [Theory]
    [InlineData("2025-06-03", "2026-04-02", 62, false)]
    [InlineData("2025-06-03", "2026-04-03", 61, true)]
    [InlineData("2025-06-03", "2026-06-03", 0, true)]
    [InlineData("2025-06-03", "2026-06-04", -1, true)]
    [InlineData("2025-06-03", "2027-06-04", -366, true)]
    [InlineData("2028-02-29", "2029-02-28", 0, true)]
    [InlineData("2027-04-15", "2028-04-15", 0, true)]
    public void AniversarioNaturalYVentanaIncluyenTodosLosVencidos(string activo, string hoy, int dias, bool visible)
    {
        var contrato = Origen();
        contrato.FechaActivo = DateTime.Parse(activo);
        Assert.Equal(dias, RenovacionesReglas.DiasRestantes(contrato, DateTime.Parse(hoy).AddHours(19)));
        Assert.Equal(visible, RenovacionesReglas.EsVisible(contrato, new(), 61, DateTime.Parse(hoy)));
    }

    [Theory]
    [InlineData("Activo", true, false)]
    [InlineData("Act/Facturable", true, false)]
    [InlineData("En liquidación", true, false)]
    [InlineData("Liquidado", true, true)]
    [InlineData("Baja", false, false)]
    [InlineData("Cancelado", false, false)]
    [InlineData("Scoring", false, false)]
    [InlineData("Retrocomisión", false, false)]
    [InlineData("Pte Carga", false, false)]
    public void EstadosVisiblesYRenovablesSonDistintos(string estado, bool visible, bool renovable)
    {
        var contrato = Origen();
        contrato.Estado = estado;
        var config = new RenovacionesConfiguracion();
        Assert.Equal(visible, RenovacionesReglas.EsVisible(contrato, config, 61, DateTime.Today));
        Assert.Equal(renovable, RenovacionesReglas.ContieneEstado(config.EstadosRenovables, estado));
    }

    [Fact]
    public void SinActivacionRenovadoYDescartadoNoAparecen()
    {
        var contrato = Origen();
        contrato.FechaActivo = null;
        Assert.False(RenovacionesReglas.EsVisible(contrato, new(), 61, DateTime.Today));
        contrato.FechaActivo = DateTime.Today.AddYears(-1);
        contrato.RenovadoPorId = 2;
        Assert.False(RenovacionesReglas.EsVisible(contrato, new(), 61, DateTime.Today));
        contrato.RenovadoPorId = null;
        contrato.RenovacionDescartada = true;
        Assert.False(RenovacionesReglas.EsVisible(contrato, new(), 61, DateTime.Today));
    }

    [Fact]
    public async Task ConsultaFiltraEmpresaPropietarioCodigoYMargenSinModificarConfiguracion()
    {
        var entorno = CrearEntorno();
        await using var context = entorno.Provider.CreateDbContext();
        var primero = Origen();
        primero.Id = 12851; primero.EsRenovacion = true;
        var segundo = Origen(); segundo.Id = 2; segundo.UsuarioComercialId = 8;
        var tercero = Origen(); tercero.Id = 3; tercero.FechaActivo = DateTime.Today.AddDays(75).AddYears(-1);
        context.Usuarios.Add(new Usuario { Id = 8, NombreUsuario = "otro", Rol = "Colaborador" });
        context.Contratos.AddRange(primero, segundo, tercero);
        await context.SaveChangesAsync();
        var config = new RenovacionesConfiguracion();
        Assert.Equal(2, await RenovacionesService.Consulta(context, config, new(), DateTime.Today, entorno.Usuario).CountAsync());
        Assert.Single(await RenovacionesService.Consulta(context, config, new() { Buscar = "R12851" }, DateTime.Today, entorno.Usuario).ToListAsync());
        Assert.Single(await RenovacionesService.Consulta(context, config, new() { Buscar = "12851" }, DateTime.Today, entorno.Usuario).ToListAsync());
        Assert.Equal(3, await RenovacionesService.Consulta(context, config, new() { MargenDias = 90 }, DateTime.Today, entorno.Usuario).CountAsync());
        Assert.Equal(61, config.MargenDiasDefecto);
        entorno.Usuario.Rol = "Colaborador";
        Assert.Single(await RenovacionesService.Consulta(context, config, new() { ColaboradorId = 8 }, DateTime.Today, entorno.Usuario).ToListAsync());
        await using var otra = new ApplicationDbContext(entorno.Options, 2);
        Assert.Empty(await RenovacionesService.Consulta(otra, config, new(), DateTime.Today, new Usuario { Rol = "Administrador" }).ToListAsync());
    }

    [Fact]
    public void ConsultaMySqlTraduceAniversarioYAplicaFiltroDeEmpresa()
    {
        var options = new DbContextOptionsBuilder<ApplicationDbContext>()
            .UseMySql("Server=localhost;Database=sin_conexion;User ID=sin_usuario",
                new MySqlServerVersion(new Version(8, 0, 36))).Options;
        using var context = new ApplicationDbContext(options, 1);
        var sql = RenovacionesService.Consulta(context, new(), new() { SoloVencidos = true },
            new DateTime(2026, 12, 11), new Usuario { Id = 7, Rol = "Colaborador" }).ToQueryString();
        Assert.Contains("DATE_ADD", sql);
        Assert.Contains("id_empresa", sql);
        Assert.Contains("usuario_comercial_id", sql);
    }

    [Theory]
    [InlineData("Naturgy", false)]
    [InlineData("Otra", true)]
    public async Task RenovarCopiaSoloDatosPermitidosYVinculaDniSinDuplicarBlob(string compania, bool comision)
    {
        var entorno = CrearEntorno();
        await using (var context = entorno.Provider.CreateDbContext())
        {
            var origen = Origen();
            origen.FechaBaja = DateTime.Today; origen.Observaciones = "No copiar"; origen.Comision = 900;
            origen.IdContratoExterno = "EXTERNO"; origen.NumeroRenovacion = 2;
            context.Contratos.Add(origen);
            context.FicherosClientes.Add(new FicheroCliente
            {
                IdCliente = 1, TipoFichero = "DNIParticular", NombreArchivo = "dni.pdf",
                NifDocumento = "12345678Z", ValidezPermanente = true, ContenidoArchivo = new byte[] { 1, 2 }
            });
            await context.SaveChangesAsync();
        }
        var id = await entorno.Service.RenovarAsync(new SolicitudRenovacion
            { ContratoOrigenId = 1, Comercializadora = compania, TarifaLuzId = compania == "Naturgy" ? 1 : 2 });
        await using var verificacion = entorno.Provider.CreateDbContext();
        var nuevo = await verificacion.Contratos.FindAsync(id);
        Assert.Equal($"R{id}", nuevo!.CodigoContrato);
        Assert.Equal(1, nuevo.ContratoOrigenId); Assert.Equal(3, nuevo.NumeroRenovacion);
        Assert.Equal("Pte Carga", nuevo.Estado);
        Assert.Null(nuevo.FechaActivo); Assert.Null(nuevo.FechaBaja);
        Assert.Null(nuevo.IdContratoExterno); Assert.Null(nuevo.Observaciones);
        Assert.Null(nuevo.HistoricoLiquidacionId); Assert.Null(nuevo.PdfContratoUrl);
        Assert.Equal(comision, nuevo.RenovacionComisionable);
        Assert.Equal(comision ? 50m : 0m, nuevo.Comision);
        Assert.Equal(Origen().EnCups, nuevo.EnCups);
        Assert.Equal(id, (await verificacion.Contratos.FindAsync(1))!.RenovadoPorId);
        var dni = await verificacion.FicherosContratos.SingleAsync(f => f.IdContrato == id);
        Assert.NotNull(dni.FicheroClienteId); Assert.Empty(dni.Fichero);
        Assert.Contains(await verificacion.DocumentosRenovacionPendientes.ToListAsync(), d => d.Tipo == "Factura reciente");
        Assert.DoesNotContain(await verificacion.DocumentosRenovacionPendientes.ToListAsync(), d => d.Tipo.StartsWith("DNI"));
        Assert.Equal(2, await verificacion.HistoricoCambiosContratos.CountAsync());
        await Assert.ThrowsAsync<System.ComponentModel.DataAnnotations.ValidationException>(() => entorno.Service.RenovarAsync(
            new() { ContratoOrigenId = 1, Comercializadora = compania, TarifaLuzId = 1 }));
    }

    [Fact]
    public async Task CancelacionReabreOrigenYGuardadoRecalculaComision()
    {
        var entorno = CrearEntorno();
        await using (var context = entorno.Provider.CreateDbContext())
        {
            context.Contratos.Add(Origen());
            await context.SaveChangesAsync();
        }
        var id = await entorno.Service.RenovarAsync(new() { ContratoOrigenId = 1, Comercializadora = "Otra", TarifaLuzId = 2 });
        var nuevo = await entorno.Contratos.ObtenerPorIdAsync(id);
        nuevo!.EnComercializadora = "Naturgy"; nuevo.EnTarifaId = 1;
        Assert.True(await entorno.Contratos.ActualizarAsync(nuevo, omitirCalculoComision: true));
        await using (var context = entorno.Provider.CreateDbContext())
        {
            var guardado = await context.Contratos.FindAsync(id);
            Assert.False(guardado!.RenovacionComisionable); Assert.Equal(0m, guardado.Comision);
        }
        nuevo.Estado = "Cancelado";
        Assert.True(await entorno.Contratos.ActualizarAsync(nuevo));
        await using var verificacion = entorno.Provider.CreateDbContext();
        Assert.Null((await verificacion.Contratos.FindAsync(1))!.RenovadoPorId);
        Assert.Contains(await entorno.Service.ObtenerAsync(new()), f => f.Contrato.Id == 1);
    }

    [Fact]
    public async Task DocumentacionRecienteEsObligatoriaAlActivarYNoSeReutilizaDniDeOtroTitular()
    {
        var entorno = CrearEntorno();
        await using (var context = entorno.Provider.CreateDbContext())
        {
            context.Contratos.Add(Origen());
            await context.SaveChangesAsync();
        }
        var id = await entorno.Service.RenovarAsync(new() { ContratoOrigenId = 1, Comercializadora = "Naturgy", TarifaLuzId = 1 });
        var nuevo = await entorno.Contratos.ObtenerPorIdAsync(id);
        nuevo!.Estado = "Activo"; nuevo.FechaActivo = DateTime.Today;
        await Assert.ThrowsAsync<DocumentacionRenovacionException>(() => entorno.Contratos.ActualizarAsync(nuevo));
        await entorno.Service.GuardarDniAsync(id, "dni.pdf", new byte[] { 1 }, DateTime.Today, false);
        await entorno.Service.GuardarDocumentoAsync(id, "Contrato firmado", "contrato.pdf", new byte[] { 1 });
        await entorno.Service.GuardarDocumentoAsync(id, "Consentimiento de venta presencial", "consentimiento.pdf", new byte[] { 1 });
        var factura = new FicheroContratoService(entorno.Provider);
        Assert.True((await factura.GuardarFacturaAsync(id, "factura.pdf", new byte[] { 1 })).exito);
        Assert.Empty((await entorno.Service.ObtenerDocumentacionAsync(id)).Pendientes);
        Assert.True(await entorno.Contratos.ActualizarAsync(nuevo));
        nuevo.Dni = "87654321X"; nuevo.Estado = "Pte Carga";
        Assert.True(await entorno.Contratos.ActualizarAsync(nuevo));
        Assert.Contains((await entorno.Service.ObtenerDocumentacionAsync(id)).Pendientes, d => d.StartsWith("DNI"));
        await using var contextFinal = entorno.Provider.CreateDbContext();
        Assert.Empty(await contextFinal.FicherosContratos.Where(f => f.IdContrato == id && f.TipoFichero == "DNI").ToListAsync());
    }

    [Fact]
    public async Task DescarteEsReversibleYColaboradorNoPuedeDescartarNiAccederAOtros()
    {
        var entorno = CrearEntorno();
        await using (var context = entorno.Provider.CreateDbContext())
        {
            context.Contratos.Add(Origen()); await context.SaveChangesAsync();
        }
        await Assert.ThrowsAsync<System.ComponentModel.DataAnnotations.ValidationException>(() => entorno.Service.DescartarAsync(1, " "));
        await entorno.Service.DescartarAsync(1, "No interesado");
        Assert.Empty(await entorno.Service.ObtenerAsync(new()));
        await entorno.Service.ReabrirAsync(1);
        Assert.Single(await entorno.Service.ObtenerAsync(new()));
        entorno.Usuario.Rol = "Colaborador";
        await Assert.ThrowsAsync<UnauthorizedAccessException>(() => entorno.Service.DescartarAsync(1, "No"));
        entorno.Usuario.Id = 8;
        Assert.Empty(await entorno.Service.ObtenerAsync(new()));
        await Assert.ThrowsAsync<UnauthorizedAccessException>(() => entorno.Service.RenovarAsync(
            new() { ContratoOrigenId = 1, Comercializadora = "Naturgy", TarifaLuzId = 1 }));
        await Assert.ThrowsAsync<UnauthorizedAccessException>(() => entorno.Service.GuardarConfiguracionAsync(new()));
    }

    [Fact]
    public async Task AvisoUnicoSeReabrePorIdsNuevosAunqueElTotalNoCambieYSeEliminaSinPendientes()
    {
        var entorno = CrearEntorno();
        await using var context = entorno.Provider.CreateDbContext();
        var hoy = DateTime.Today;
        var aviso = await RenovacionesService.ActualizarNotificacionAsync(context, 7, new[] { 1, 2 }, 1, hoy);
        Assert.True(aviso!.NoLeida);
        aviso.NoLeida = false; await context.SaveChangesAsync();
        aviso = await RenovacionesService.ActualizarNotificacionAsync(context, 7, new[] { 2, 3 }, 2, hoy.AddDays(1));
        Assert.True(aviso!.NoLeida); Assert.Equal(1, aviso.Nuevos); Assert.Equal(2, aviso.Pendientes);
        Assert.Single(await context.NotificacionesRenovaciones.ToListAsync());
        Assert.Null(await RenovacionesService.ActualizarNotificacionAsync(context, 7, Array.Empty<int>(), 0, hoy));
        Assert.Empty(await context.NotificacionesRenovaciones.ToListAsync());
    }

    private static Contrato Origen() => new()
    {
        Id = 1, Tipo = "energia", Estado = "Liquidado", FechaActivo = DateTime.Today.AddYears(-1),
        UsuarioComercialId = 7, IdCliente = 1, Dni = "12345678Z", NombreCliente = "Prueba",
        EnComercializadora = "Naturgy", EnTarifaId = 1, EnCups = "ES0026000000023704WF"
    };

    private static Entorno CrearEntorno()
    {
        var options = new DbContextOptionsBuilder<ApplicationDbContext>().UseInMemoryDatabase(Guid.NewGuid().ToString()).Options;
        var empresa = new EmpresaContext(); empresa.Establecer(1, true);
        var provider = new ProviderPrueba(options, empresa);
        var usuario = new Usuario { Id = 7, Rol = "Administrador", NombreUsuario = "prueba", Activo = true };
        using (var context = provider.CreateDbContext())
        {
            context.Usuarios.Add(usuario);
            context.Clientes.Add(new Cliente { Id = 1, Nombre = "Prueba", TipoCliente = "Particular", DniCif = "12345678Z" });
            context.Comercializadoras.AddRange(new Comercializadora { Nombre = "Naturgy" }, new Comercializadora { Nombre = "Otra" });
            context.TarifasLuz.AddRange(new TarifaLuz { Id = 1, Empresa = "Naturgy", Nombre = "Luz", TipoCliente = "Particular", Activa = true, Comision = 50 },
                new TarifaLuz { Id = 2, Empresa = "Otra", Nombre = "Otra luz", TipoCliente = "Particular", Activa = true, Comision = 50 });
            context.SaveChanges();
        }
        var auth = (AuthService)RuntimeHelpers.GetUninitializedObject(typeof(AuthService));
        typeof(AuthService).GetField("_usuarioActual", BindingFlags.NonPublic | BindingFlags.Instance)!.SetValue(auth, usuario);
        typeof(AuthService).GetField("_empresaContext", BindingFlags.NonPublic | BindingFlags.Instance)!.SetValue(auth, empresa);
        var contratos = new ContratoService(provider);
        return new(options, provider, usuario, contratos, new RenovacionesService(provider, auth, contratos, new FicheroClienteService(provider)));
    }

    private record Entorno(DbContextOptions<ApplicationDbContext> Options, DbContextProvider Provider,
        Usuario Usuario, ContratoService Contratos, RenovacionesService Service);

    private sealed class ProviderPrueba(DbContextOptions<ApplicationDbContext> options, EmpresaContext empresa)
        : DbContextProvider(new ConfigurationBuilder().Build(), new HttpContextAccessor(), empresa)
    {
        internal override DbContextOptions<ApplicationDbContext> CrearOpciones() => options;
    }
}
