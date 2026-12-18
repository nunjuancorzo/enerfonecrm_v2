using System;
using System.Linq;
using System.Threading.Tasks;
using EnerfoneCRM.Data;
using EnerfoneCRM.Models;
using EnerfoneCRM.Services;
using Microsoft.AspNetCore.Http;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Diagnostics;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.Logging.Abstractions;
using Xunit;

namespace EnerfoneCRM.Tests;

public class EmpresaIsolationTests
{
    private static Cliente CrearCliente(int id) => new() { Id = id, Nombre = "Cliente prueba", TipoCliente = "Particular" };
    private static ApplicationDbContext CrearContexto(int empresaId, bool superadmin = false)
    {
        var options = new DbContextOptionsBuilder<ApplicationDbContext>()
            .UseMySql("Server=localhost;Database=prueba;User=test", new MySqlServerVersion(new Version(8, 0, 36))).Options;
        return new ApplicationDbContext(options, empresaId, superadmin);
    }

    [Fact]
    public void TodasLasEntidadesTienenEmpresaYFiltro()
    {
        using var context = CrearContexto(1);
        foreach (var entity in context.Model.GetEntityTypes().Where(entity => entity.ClrType != typeof(Empresa) && entity.ClrType != typeof(PerfilSuperAdmin)))
        {
            Assert.Equal("id_empresa", entity.FindProperty("EmpresaId")!.GetColumnName());
            Assert.True(entity.GetQueryFilter() != null, $"Falta el filtro de empresa en {entity.ClrType.Name}.");
            Assert.True(entity.FindProperty("EmpresaId")!.IsConcurrencyToken);
        }
    }

    [Fact]
    public void LosFiltrosUsanLaEmpresaDeCadaContexto()
    {
        using var primera = CrearContexto(1);
        using var segunda = CrearContexto(2);
        Assert.Contains("id_empresa", primera.Clientes.ToQueryString());
        Assert.Contains("= 1", primera.Clientes.ToQueryString());
        Assert.Contains("= 2", segunda.Clientes.ToQueryString());
    }

    [Fact]
    public void NoPermiteGuardarEnOtraEmpresa()
    {
        using var context = CrearContexto(1, true);
        context.Usuarios.Add(new Usuario { EmpresaId = 2 });
        Assert.Throws<UnauthorizedAccessException>(() => context.SaveChanges());
    }

    [Fact]
    public void PerfilPropioSoloPermiteDatosPersonalesConFlag()
    {
        var options = new DbContextOptionsBuilder<ApplicationDbContext>().UseInMemoryDatabase(Guid.NewGuid().ToString()).Options;
        using (var admin = new ApplicationDbContext(options, 1, esSuperAdmin: true))
        {
            admin.Usuarios.Add(new Usuario { Id = 5, NombreUsuario = "comercial", Nombre = "Ana", Activo = true });
            admin.SaveChanges();
        }

        using (var sinFlag = new ApplicationDbContext(options, 1))
        {
            sinFlag.Usuarios.Find(5)!.Nombre = "Otra";
            Assert.Throws<UnauthorizedAccessException>(() => sinFlag.SaveChanges());
        }

        using var propio = new ApplicationDbContext(options, 1) { PermitirEdicionPerfilPropio = true };
        var usuario = propio.Usuarios.Find(5)!;
        usuario.Nombre = "Ana María";
        propio.SaveChanges();

        usuario.Activo = false;
        Assert.Throws<UnauthorizedAccessException>(() => propio.SaveChanges());
    }

    [Fact]
    public void AdministradorNoPuedeCrearUsuariosNiEmpresas()
    {
        using var usuarios = CrearContexto(1);
        usuarios.Usuarios.Add(new Usuario());
        Assert.Throws<UnauthorizedAccessException>(() => usuarios.SaveChanges());
        using var empresas = CrearContexto(1);
        empresas.Empresas.Add(new Empresa { Nombre = "Otra" });
        Assert.Throws<UnauthorizedAccessException>(() => empresas.SaveChanges());
        using var configuracion = CrearContexto(1);
        configuracion.ConfiguracionesEmpresa.Add(new ConfiguracionEmpresa { NombreEmpresa = "Empresa" });
        Assert.Throws<UnauthorizedAccessException>(() => configuracion.SaveChanges());
    }

    [Fact]
    public void LecturasYActualizacionesNoCruzanEmpresas()
    {
        var options = new DbContextOptionsBuilder<ApplicationDbContext>().UseInMemoryDatabase(Guid.NewGuid().ToString()).Options;
        using (var primera = new ApplicationDbContext(options, 1))
        {
            primera.Clientes.Add(CrearCliente(1));
            primera.SaveChanges();
        }
        using (var segunda = new ApplicationDbContext(options, 2))
        {
            segunda.Clientes.Add(CrearCliente(2));
            segunda.SaveChanges();
        }
        using var context = new ApplicationDbContext(options, 1);
        Assert.Equal(1, Assert.Single(context.Clientes).Id);
        Assert.Null(context.Clientes.Find(2));
        context.Clientes.Update(CrearCliente(2));
        Assert.Throws<UnauthorizedAccessException>(() => context.SaveChanges());
    }

    [Fact]
    public void NoSePuedeRelacionarContratoConClienteDeOtraEmpresa()
    {
        var options = new DbContextOptionsBuilder<ApplicationDbContext>().UseInMemoryDatabase(Guid.NewGuid().ToString()).Options;
        using (var segunda = new ApplicationDbContext(options, 2))
        {
            segunda.Clientes.Add(CrearCliente(1));
            segunda.SaveChanges();
        }
        using var primera = new ApplicationDbContext(options, 1);
        primera.Contratos.Add(new Contrato { IdCliente = 1 });
        Assert.Throws<UnauthorizedAccessException>(() => primera.SaveChanges());
    }

    [Fact]
    public void NuevosRegistrosRecibenLaEmpresaYSePuedenActualizarDesconectados()
    {
        var options = new DbContextOptionsBuilder<ApplicationDbContext>().UseInMemoryDatabase(Guid.NewGuid().ToString()).Options;
        using (var primera = new ApplicationDbContext(options, 2))
        {
            var cliente = CrearCliente(1);
            primera.Clientes.Add(cliente);
            primera.SaveChanges();
            Assert.Equal(2, primera.Entry(cliente).Property<int>("EmpresaId").CurrentValue);
        }
        using var context = new ApplicationDbContext(options, 2);
        context.Clientes.Update(CrearCliente(1));
        Assert.Equal(1, context.SaveChanges());
    }

    [Fact]
    public void SinEmpresaNoHayDatosNiEscriturasInclusoParaSuperadmin()
    {
        var options = new DbContextOptionsBuilder<ApplicationDbContext>().UseInMemoryDatabase(Guid.NewGuid().ToString()).Options;
        using (var primera = new ApplicationDbContext(options, 1))
        {
            primera.Clientes.Add(CrearCliente(1));
            primera.SaveChanges();
        }
        using var sinEmpresa = new ApplicationDbContext(options, 0, true);
        Assert.Empty(sinEmpresa.Clientes);
        sinEmpresa.Clientes.Add(new Cliente());
        Assert.Throws<UnauthorizedAccessException>(() => sinEmpresa.SaveChanges());
    }

    [Theory]
    [InlineData(0)]
    [InlineData(1)]
    public async Task FirmaPublicaUsaLaEmpresaDelTokenSinCambiarLaSesion(int empresaSesion)
    {
        var options = new DbContextOptionsBuilder<ApplicationDbContext>()
            .UseInMemoryDatabase(Guid.NewGuid().ToString())
            .ConfigureWarnings(warnings => warnings.Ignore(InMemoryEventId.TransactionIgnoredWarning)).Options;
        using (var admin = new ApplicationDbContext(options, 1, esSuperAdmin: true))
        {
            admin.Empresas.AddRange(new Empresa { Id = 1, Nombre = "Empresa A" }, new Empresa { Id = 2, Nombre = "Empresa B" });
            admin.SaveChanges();
        }

        var token = new FirmaTokenService().Generar();
        using (var segunda = new ApplicationDbContext(options, 2))
        {
            segunda.Contratos.Add(new Contrato { Id = 20, NombreCliente = "Cliente B", Estado = "Pte Firma" });
            segunda.FicherosContratos.AddRange(
                new FicheroContrato { Id = 21, IdContrato = 20, Fichero = new byte[] { 1 } },
                new FicheroContrato { Id = 22, IdContrato = 20, Fichero = new byte[] { 2 } });
            segunda.SolicitudesFirma.Add(new SolicitudFirma
            {
                Id = 23,
                ContratoId = 20,
                DocumentoOriginalId = 21,
                TokenHash = new FirmaTokenService().Hash(token),
                FechaCaducidadUtc = DateTime.UtcNow.AddDays(1),
                Estado = EstadoSolicitudFirma.Enviado
            });
            segunda.SaveChanges();
        }

        var sesion = new EmpresaContext();
        sesion.Establecer(empresaSesion);
        var configuration = new ConfigurationBuilder().Build();
        var http = new HttpContextAccessor();
        var provider = new DbContextProviderEnMemoria(options, configuration, http, sesion);
        var pdf = new ContractSigningPdfService(provider);
        var servicio = new FirmaService(provider, new EmailService(provider), pdf, configuration, http, NullLogger<FirmaService>.Instance);

        Assert.Null(await servicio.ObtenerSolicitudPublicaAsync("token-no-valido"));
        var solicitud = await servicio.ObtenerSolicitudPublicaAsync(token);
        Assert.NotNull(solicitud);
        Assert.Equal(EstadoSolicitudFirma.EnProceso, solicitud.Estado);
        Assert.Equal(new byte[] { 1 }, (await servicio.ObtenerDocumentoPublicoAsync(token, 21)).Contenido);
        Assert.Null((await servicio.ObtenerDocumentoPublicoAsync(token, 22)).Contenido);

        var firma = Convert.FromBase64String("iVBORw0KGgoAAAANSUhEUgAAAAEAAAABCAQAAAC1HAwCAAAAC0lEQVR42mP8/x8AAwMCAO+jR5sAAAAASUVORK5CYII=");
        var resultado = await servicio.CompletarFirmaAsync(token, true, firma);
        Assert.True(resultado.Exito, resultado.Mensaje);
        Assert.Equal(empresaSesion, sesion.EmpresaId);

        using var otraEmpresa = new ApplicationDbContext(options, 1);
        using var empresaToken = new ApplicationDbContext(options, 2);
        Assert.Empty(otraEmpresa.SolicitudesFirmaEventos);
        Assert.Equal(new[] { "EnlaceAbierto", "DocumentoConsultado", "FirmaCompletada" },
            empresaToken.SolicitudesFirmaEventos.OrderBy(e => e.Id).Select(e => e.TipoEvento).ToArray());
        var firmada = Assert.Single(empresaToken.SolicitudesFirma);
        Assert.Equal(EstadoSolicitudFirma.Firmado, firmada.Estado);
        Assert.Equal("Pte Validación", Assert.Single(empresaToken.Contratos).Estado);
        var documentoFirmado = await servicio.ObtenerDocumentoPublicoAsync(token, firmada.DocumentoFirmadoId!.Value);
        Assert.NotNull(documentoFirmado.Contenido);
        Assert.Equal("%PDF-", System.Text.Encoding.ASCII.GetString(documentoFirmado.Contenido, 0, 5));
    }

    [Fact]
    public async Task FirmaManualConservaElPdfAparteDeLaFirmaPorCorreoYRespetaLaEmpresa()
    {
        var options = new DbContextOptionsBuilder<ApplicationDbContext>().UseInMemoryDatabase(Guid.NewGuid().ToString()).Options;
        using (var context = new ApplicationDbContext(options, 2))
        {
            context.Contratos.AddRange(new Contrato { Id = 20, Estado = "Pte Firma" }, new Contrato { Id = 21 });
            context.FicherosContratos.Add(new FicheroContrato { Id = 22, IdContrato = 20, TipoFichero = "DocumentoFirmaOriginal", Fichero = new byte[] { 1 } });
            context.SolicitudesFirma.Add(new SolicitudFirma { ContratoId = 20, DocumentoOriginalId = 22, Estado = EstadoSolicitudFirma.Enviado });
            context.SaveChanges();
        }

        var sesion = new EmpresaContext();
        sesion.Establecer(2);
        var configuration = new ConfigurationBuilder().Build();
        var http = new HttpContextAccessor();
        var provider = new DbContextProviderEnMemoria(options, configuration, http, sesion);
        var pdf = new ContractSigningPdfService(provider);
        var servicio = new FirmaService(provider, new EmailService(provider), pdf, configuration, http, NullLogger<FirmaService>.Instance);

        var original = await servicio.GenerarDocumentoFirmaManualAsync(20);
        Assert.NotNull(original);
        Assert.True(original.AsSpan().StartsWith("%PDF-"u8));
        Assert.Empty(await servicio.ObtenerDocumentosFirmaManualAsync(20));
        Assert.False((await servicio.GuardarDocumentoFirmaManualAsync(20, "falso.pdf", new byte[] { 1 })).Exito);
        Assert.False((await servicio.GuardarDocumentoFirmaManualAsync(20, "grande.pdf", new byte[10 * 1024 * 1024 + 1])).Exito);
        Assert.True((await servicio.GuardarDocumentoFirmaManualAsync(20, "firmado.pdf", original)).Exito);

        var firmado = Assert.Single(await servicio.ObtenerDocumentosFirmaManualAsync(20));
        Assert.NotNull(firmado.Nombre);
        Assert.EndsWith(".pdf", firmado.Nombre);
        Assert.Equal(original, (await servicio.ObtenerDocumentoFirmaManualAsync(20, firmado.Id))?.Fichero);
        Assert.Null(await servicio.ObtenerDocumentoFirmaManualAsync(20, 22));
        Assert.Null(await servicio.ObtenerDocumentoFirmaManualAsync(21, firmado.Id));
        Assert.Null((await servicio.ObtenerDocumentoPrivadoAsync(20, firmado.Id)).Contenido);
        Assert.Equal(EstadoSolicitudFirma.Enviado, (await servicio.ObtenerUltimaSolicitudAsync(20))?.Estado);

        using var empresa = new ApplicationDbContext(options, 2);
        Assert.Equal("Pte Firma", empresa.Contratos.Single(c => c.Id == 20).Estado);
        sesion.Establecer(1);
        Assert.Empty(await servicio.ObtenerDocumentosFirmaManualAsync(20));
        Assert.Null(await servicio.GenerarDocumentoFirmaManualAsync(20));
        Assert.False((await servicio.GuardarDocumentoFirmaManualAsync(20, "firmado.pdf", original)).Exito);
    }

    [Theory]
    [InlineData(null, null, null, "Debe seleccionar")]
    [InlineData("N/A", null, null, "Debe seleccionar")]
    [InlineData("PYME", null, "B12345678", "razón social")]
    [InlineData("PYME", "Empresa SL", null, "CIF")]
    [InlineData("Autonomo", null, null, null)]
    [InlineData("Autónomo", null, null, null)]
    [InlineData("pyme", "Empresa SL", "B12345678", null)]
    public void TipoUsuarioExigeDatosDePymeYAceptaAutonomo(string? tipo, string? razonSocial, string? cif, string? errorEsperado)
    {
        var error = Usuario.ValidarTipoEntidad(tipo, razonSocial, cif);

        if (errorEsperado == null) Assert.Null(error);
        else Assert.Contains(errorEsperado, error);
    }

    [Fact]
    public async Task AltaYEdicionDeUsuariosDeEmpresaConservanReservadaLaCuentaGlobal()
    {
        var options = new DbContextOptionsBuilder<ApplicationDbContext>()
            .UseInMemoryDatabase(Guid.NewGuid().ToString()).Options;
        var sesion = new EmpresaContext();
        sesion.Establecer(2, esSuperAdmin: true);
        var provider = new DbContextProviderEnMemoria(options, new ConfigurationBuilder().Build(), new HttpContextAccessor(), sesion);
        var servicio = new UsuarioService(provider, NullLogger<UsuarioService>.Instance);
        var administrador = new Usuario { NombreUsuario = " administrador ", Rol = "Administrador" };

        Assert.False((await servicio.CrearAsync(new Usuario { NombreUsuario = " SUPERADMIN " }, "prueba")).exito);
        Assert.True((await servicio.CrearAsync(administrador, "prueba")).exito);
        Assert.Equal("administrador", administrador.NombreUsuario);

        administrador.Nombre = "Nombre actualizado";
        Assert.True((await servicio.ActualizarAsync(administrador)).exito);
        administrador.NombreUsuario = " SuperAdmin ";
        Assert.False((await servicio.ActualizarAsync(administrador)).exito);

        var guardado = await servicio.ObtenerPorIdAsync(administrador.Id);
        Assert.NotNull(guardado);
        Assert.Equal("administrador", guardado.NombreUsuario);
        Assert.Equal("Nombre actualizado", guardado.Nombre);
        Assert.Equal("prueba", guardado.PasswordHash);
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public async Task AltaDeColaboradorRequiereFirmaAntesDeHabilitar(bool firmaManual)
    {
        var options = new DbContextOptionsBuilder<ApplicationDbContext>()
            .UseInMemoryDatabase(Guid.NewGuid().ToString())
            .ConfigureWarnings(warnings => warnings.Ignore(InMemoryEventId.TransactionIgnoredWarning)).Options;
        using (var admin = new ApplicationDbContext(options, 2, esSuperAdmin: true))
        {
            admin.Empresas.Add(new Empresa { Id = 2, Nombre = "Empresa de prueba" });
            admin.Usuarios.Add(new Usuario { Id = 40, Rol = "Administrador", NombreUsuario = "admin-empresa", Activo = true });
            admin.SaveChanges();
        }

        var sesion = new EmpresaContext();
        sesion.Establecer(2);
        var configuration = new ConfigurationBuilder().AddInMemoryCollection(
            new System.Collections.Generic.Dictionary<string, string?> { ["PublicSigning:BaseUrl"] = "http://localhost:5169" }).Build();
        var http = new HttpContextAccessor();
        var provider = new DbContextProviderEnMemoria(options, configuration, http, sesion);
        var usuarios = new UsuarioService(provider, NullLogger<UsuarioService>.Instance);
        var servicio = new FirmaService(provider, new EmailService(provider), new ContractSigningPdfService(provider), configuration, http, NullLogger<FirmaService>.Instance);
        var usuario = new Usuario { NombreUsuario = "colaborador", Nombre = "Nombre", Email = "prueba@example.invalid", Rol = "Colaborador", Activo = true };
        Assert.True((await usuarios.SolicitarAltaAsync(usuario, "prueba123", 40, new(), new(), new())).exito);
        Assert.False(usuario.Activo);
        Assert.Null(await servicio.ObtenerUltimaSolicitudColaboradorAsync(usuario.Id));
        Assert.False((await servicio.CrearSolicitudColaboradorAsync(usuario.Id)).Exito);

        sesion.Establecer(2, esSuperAdmin: true);
        usuario.Activo = true;
        Assert.False((await usuarios.ActualizarAsync(usuario)).exito);
        var pdf = await servicio.GenerarContratoColaboradorManualAsync(usuario.Id);
        Assert.NotNull(pdf);
        Assert.True(pdf.AsSpan().StartsWith("%PDF-"u8));

        var envio = await servicio.CrearSolicitudColaboradorAsync(usuario.Id);
        Assert.False(envio.Exito);
        Assert.Contains("configuración de la empresa", envio.Mensaje);
        Assert.Equal(EstadoSolicitudFirma.ErrorEnvio, (await servicio.ObtenerUltimaSolicitudColaboradorAsync(usuario.Id))?.Estado);

        if (firmaManual)
        {
            Assert.True((await servicio.GuardarContratoColaboradorManualAsync(usuario.Id, "firmado.pdf", pdf)).Exito);
            Assert.Null((await servicio.ObtenerDocumentoColaboradorFirmadoAsync(usuario.Id, manual: false)).Contenido);
            Assert.Equal(pdf, (await servicio.ObtenerDocumentoColaboradorFirmadoAsync(usuario.Id, manual: true)).Contenido);
        }
        else
        {
            var token = new FirmaTokenService().Generar();
            using (var empresa = new ApplicationDbContext(options, 2))
            {
                empresa.SolicitudesFirmaColaboradores.Add(new SolicitudFirmaColaborador
                {
                    UsuarioId = usuario.Id, TokenHash = new FirmaTokenService().Hash(token), DocumentoOriginal = pdf,
                    Estado = EstadoSolicitudFirma.Enviado, FechaCaducidadUtc = DateTime.UtcNow.AddDays(1)
                });
                empresa.SaveChanges();
            }

            sesion.Establecer(0);
            Assert.NotNull(await servicio.ObtenerSolicitudColaboradorAsync(token));
            var firma = Convert.FromBase64String("iVBORw0KGgoAAAANSUhEUgAAAAEAAAABCAQAAAC1HAwCAAAAC0lEQVR42mP8/x8AAwMCAO+jR5sAAAAASUVORK5CYII=");
            var resultado = await servicio.CompletarFirmaColaboradorAsync(token, firma);
            Assert.True(resultado.Exito, resultado.Mensaje);
            Assert.Contains("no se pudo enviar", resultado.Mensaje);
            Assert.Equal(0, sesion.EmpresaId);
            sesion.Establecer(2, esSuperAdmin: true);
            Assert.NotNull((await servicio.ObtenerDocumentoColaboradorFirmadoAsync(usuario.Id, manual: false)).Contenido);
        }

        Assert.False((await usuarios.ObtenerPorIdAsync(usuario.Id))!.Activo);
        Assert.True((await usuarios.ActualizarAsync(usuario)).exito);
        Assert.True((await usuarios.ObtenerPorIdAsync(usuario.Id))!.Activo);
    }

    [Fact]
    public async Task PerfilSuperadminEsGlobalYPersisteSinModificarUsuariosDeEmpresa()
    {
        var options = new DbContextOptionsBuilder<ApplicationDbContext>()
            .UseInMemoryDatabase(Guid.NewGuid().ToString()).Options;
        using (var empresa = new ApplicationDbContext(options, 2, esSuperAdmin: true))
        {
            empresa.Usuarios.Add(new Usuario { Id = 20, NombreUsuario = "admin-empresa", Email = "empresa@example.invalid", Rol = "Administrador" });
            empresa.SaveChanges();
        }

        var sesion = new EmpresaContext();
        sesion.Establecer(0, esSuperAdmin: true);
        var provider = new DbContextProviderEnMemoria(options, new ConfigurationBuilder().Build(), new HttpContextAccessor(), sesion);
        var servicio = new PerfilSuperAdminService(provider, NullLogger<PerfilSuperAdminService>.Instance);
        Assert.Null(await servicio.ObtenerAsync());
        var perfil = new PerfilSuperAdmin { Email = " global@example.invalid " };
        Assert.True((await servicio.GuardarAsync(perfil)).exito);

        sesion.Establecer(2, esSuperAdmin: true);
        var guardado = (await servicio.ObtenerAsync())!;
        Assert.Equal("global@example.invalid", guardado.Email);
        guardado.Email = "nuevo@example.invalid";
        Assert.True((await servicio.GuardarAsync(guardado)).exito);

        sesion.Establecer(0, esSuperAdmin: true);
        var nuevaSesion = new PerfilSuperAdminService(provider, NullLogger<PerfilSuperAdminService>.Instance);
        Assert.Equal("nuevo@example.invalid", (await nuevaSesion.ObtenerAsync())!.Email);
        using var verificacion = new ApplicationDbContext(options, 2, esSuperAdmin: true);
        Assert.Single(verificacion.PerfilesSuperAdmin);
        Assert.Null(verificacion.Model.FindEntityType(typeof(PerfilSuperAdmin))!.FindProperty("EmpresaId"));
        Assert.Equal("empresa@example.invalid", Assert.Single(verificacion.Usuarios).Email);
    }

    [Theory]
    [InlineData(0)]
    [InlineData(2)]
    public async Task UsuarioDeEmpresaNoPuedeLeerNiEditarPerfilGlobal(int empresaId)
    {
        var options = new DbContextOptionsBuilder<ApplicationDbContext>()
            .UseInMemoryDatabase(Guid.NewGuid().ToString()).Options;
        using (var global = new ApplicationDbContext(options, 0, esSuperAdmin: true))
        {
            global.PerfilesSuperAdmin.Add(new PerfilSuperAdmin { Email = "global@example.invalid" });
            global.SaveChanges();
        }

        var sesion = new EmpresaContext();
        sesion.Establecer(empresaId, esSuperAdmin: false);
        var provider = new DbContextProviderEnMemoria(options, new ConfigurationBuilder().Build(), new HttpContextAccessor(), sesion);
        var servicio = new PerfilSuperAdminService(provider, NullLogger<PerfilSuperAdminService>.Instance);
        await Assert.ThrowsAsync<UnauthorizedAccessException>(() => servicio.ObtenerAsync());
        Assert.False((await servicio.GuardarAsync(new PerfilSuperAdmin { Email = "intruso@example.invalid" })).exito);

        using var empresa = new ApplicationDbContext(options, empresaId);
        Assert.Empty(empresa.PerfilesSuperAdmin);
        empresa.PerfilesSuperAdmin.Update(new PerfilSuperAdmin { Email = "intruso@example.invalid" });
        Assert.Throws<UnauthorizedAccessException>(() => empresa.SaveChanges());
    }

    [Fact]
    public void PerfilGlobalNoPermiteVariasFilasNiEscriturasDesdeContextoPublico()
    {
        var options = new DbContextOptionsBuilder<ApplicationDbContext>()
            .UseInMemoryDatabase(Guid.NewGuid().ToString()).Options;
        using var global = new ApplicationDbContext(options, 0, esSuperAdmin: true);
        global.PerfilesSuperAdmin.Add(new PerfilSuperAdmin { Email = "global@example.invalid" });
        global.SaveChanges();
        global.PerfilesSuperAdmin.Add(new PerfilSuperAdmin { Id = 2, Email = "global@example.invalid" });
        Assert.Throws<InvalidOperationException>(() => global.SaveChanges());

        using var publico = new ApplicationDbContext(options, autenticacion: true, publico: true);
        Assert.Empty(publico.PerfilesSuperAdmin);
        publico.PerfilesSuperAdmin.Add(new PerfilSuperAdmin { Email = "publico@example.invalid" });
        Assert.Throws<UnauthorizedAccessException>(() => publico.SaveChanges());
    }

    [Theory]
    [InlineData("")]
    [InlineData("correo-invalido")]
    public async Task PerfilGlobalRechazaCorreoInvalido(string email)
    {
        var options = new DbContextOptionsBuilder<ApplicationDbContext>()
            .UseInMemoryDatabase(Guid.NewGuid().ToString()).Options;
        var sesion = new EmpresaContext();
        sesion.Establecer(0, esSuperAdmin: true);
        var provider = new DbContextProviderEnMemoria(options, new ConfigurationBuilder().Build(), new HttpContextAccessor(), sesion);
        var servicio = new PerfilSuperAdminService(provider, NullLogger<PerfilSuperAdminService>.Instance);
        var resultado = await servicio.GuardarAsync(new PerfilSuperAdmin { Email = email });
        Assert.False(resultado.exito);
        Assert.NotEmpty(resultado.mensaje);
        Assert.Null(await servicio.ObtenerAsync());
    }

    [Fact]
    public async Task AvisoDeSolicitudLeeCorreoGlobalActualSinUsarCorreosDeEmpresa()
    {
        var options = new DbContextOptionsBuilder<ApplicationDbContext>()
            .UseInMemoryDatabase(Guid.NewGuid().ToString()).Options;
        using (var global = new ApplicationDbContext(options, 0, esSuperAdmin: true))
        {
            global.Empresas.AddRange(new Empresa { Id = 1, Nombre = "Empresa A" }, new Empresa { Id = 2, Nombre = "Empresa B" });
            global.SaveChanges();
        }
        using (var empresa = new ApplicationDbContext(options, 1, esSuperAdmin: true))
        {
            empresa.Usuarios.Add(new Usuario { NombreUsuario = "admin-a", Email = "empresa@example.invalid", Rol = "Administrador" });
            empresa.SaveChanges();
        }

        var sesion = new EmpresaContext();
        sesion.Establecer(1, esSuperAdmin: false);
        var provider = new DbContextProviderEnMemoria(options, new ConfigurationBuilder().Build(), new HttpContextAccessor(), sesion);
        var usuarios = new UsuarioService(provider, NullLogger<UsuarioService>.Instance);
        var sinPerfil = await usuarios.ObtenerDatosAvisoSuperAdminAsync(1);
        Assert.Null(sinPerfil.Email);
        Assert.Equal("Empresa A", sinPerfil.EmpresaNombre);

        sesion.Establecer(0, esSuperAdmin: true);
        var perfil = new PerfilSuperAdminService(provider, NullLogger<PerfilSuperAdminService>.Instance);
        Assert.True((await perfil.GuardarAsync(new PerfilSuperAdmin { Email = "global@example.invalid" })).exito);
        sesion.Establecer(1, esSuperAdmin: false);
        Assert.Equal("global@example.invalid", (await usuarios.ObtenerDatosAvisoSuperAdminAsync(1)).Email);

        sesion.Establecer(0, esSuperAdmin: true);
        Assert.True((await perfil.GuardarAsync(new PerfilSuperAdmin { Email = "nuevo@example.invalid" })).exito);
        sesion.Establecer(2, esSuperAdmin: false);
        var avisoOtraEmpresa = await usuarios.ObtenerDatosAvisoSuperAdminAsync(2);
        Assert.Equal("nuevo@example.invalid", avisoOtraEmpresa.Email);
        Assert.Equal("Empresa B", avisoOtraEmpresa.EmpresaNombre);
    }

    [Fact]
    public async Task BajaGuardaSuFechaYObservacionesSinModificarLaActivacion()
    {
        var options = new DbContextOptionsBuilder<ApplicationDbContext>()
            .UseInMemoryDatabase(Guid.NewGuid().ToString()).Options;
        var activacion = new DateTime(2026, 1, 10);
        var baja = new DateTime(2026, 2, 20);
        using (var context = new ApplicationDbContext(options, 2))
        {
            context.Contratos.Add(new Contrato { Id = 20, Estado = "Activo", FechaActivo = activacion });
            context.SaveChanges();
        }
        var sesion = new EmpresaContext();
        sesion.Establecer(2);
        var provider = new DbContextProviderEnMemoria(options, new ConfigurationBuilder().Build(), new HttpContextAccessor(), sesion);
        var servicio = new ContratoService(provider);

        var resultado = await servicio.DarDeBajaContratoAsync(20, new ComisionService(provider), fechaBaja: baja, observaciones: "Baja solicitada");
        Assert.True(resultado.exito);
        using var empresa = new ApplicationDbContext(options, 2);
        var contrato = Assert.Single(empresa.Contratos);
        Assert.Equal("Baja", contrato.Estado);
        Assert.Equal(baja, contrato.FechaBaja);
        Assert.Equal(activacion, contrato.FechaActivo);
        Assert.Equal("Baja solicitada", contrato.ObservacionesEstado);
    }

    [Theory]
    [InlineData("Activo")]
    [InlineData("Baja")]
    [InlineData("Act/Facturable")]
    public async Task CambioMasivoGuardaValoresDiferentesPorContrato(string estado)
    {
        var options = new DbContextOptionsBuilder<ApplicationDbContext>()
            .UseInMemoryDatabase(Guid.NewGuid().ToString()).Options;
        using (var context = new ApplicationDbContext(options, 2))
        {
            context.Contratos.AddRange(
                new Contrato { Id = 20, Estado = "Pte Firma", Comision = 10 },
                new Contrato { Id = 21, Estado = "Pte Firma", Comision = 20 });
            context.SaveChanges();
        }
        var sesion = new EmpresaContext();
        sesion.Establecer(2);
        var provider = new DbContextProviderEnMemoria(options, new ConfigurationBuilder().Build(), new HttpContextAccessor(), sesion);
        var servicio = new ContratoService(provider);
        var primero = new CambioEstadoContrato(new Contrato { Id = 20 }) { FechaActivacion = new DateTime(2026, 1, 1), FechaBaja = new DateTime(2026, 3, 1), Comision = 12.34m };
        var segundo = new CambioEstadoContrato(new Contrato { Id = 21 }) { FechaActivacion = new DateTime(2026, 2, 2), FechaBaja = new DateTime(2026, 4, 2), Comision = 56.78m };

        Assert.True(await servicio.CambiarEstadoAsync(primero, estado));
        Assert.True(await servicio.CambiarEstadoAsync(segundo, estado));

        using var empresa = new ApplicationDbContext(options, 2);
        var a = empresa.Contratos.Single(c => c.Id == 20);
        var b = empresa.Contratos.Single(c => c.Id == 21);
        Assert.Equal(estado, a.Estado);
        Assert.Equal(estado, b.Estado);
        if (estado == "Activo")
        {
            Assert.Equal(primero.FechaActivacion, a.FechaActivo);
            Assert.Equal(segundo.FechaActivacion, b.FechaActivo);
        }
        else if (estado == "Baja")
        {
            Assert.Equal(primero.FechaBaja, a.FechaBaja);
            Assert.Equal(segundo.FechaBaja, b.FechaBaja);
        }
        else
        {
            Assert.Equal(primero.Comision, a.Comision);
            Assert.Equal(segundo.Comision, b.Comision);
        }
    }

    [Theory]
    [InlineData("Activo")]
    [InlineData("Baja")]
    [InlineData("Act/Facturable")]
    public async Task CambioMasivoRechazaValorIndividualVacio(string estado)
    {
        var options = new DbContextOptionsBuilder<ApplicationDbContext>()
            .UseInMemoryDatabase(Guid.NewGuid().ToString()).Options;
        using (var context = new ApplicationDbContext(options, 2))
        {
            context.Contratos.Add(new Contrato { Id = 20, Estado = "Pte Firma" });
            context.SaveChanges();
        }
        var sesion = new EmpresaContext();
        sesion.Establecer(2);
        var provider = new DbContextProviderEnMemoria(options, new ConfigurationBuilder().Build(), new HttpContextAccessor(), sesion);
        var servicio = new ContratoService(provider);
        var cambio = new CambioEstadoContrato(new Contrato { Id = 20 })
        {
            FechaActivacion = null,
            FechaBaja = null,
            Comision = null
        };
        await Assert.ThrowsAsync<ArgumentException>(() => servicio.CambiarEstadoAsync(cambio, estado));
        using var empresa = new ApplicationDbContext(options, 2);
        Assert.Equal("Pte Firma", Assert.Single(empresa.Contratos).Estado);
    }

    [Theory]
    [InlineData("Total", 100, 30)]
    [InlineData("Proporcional", 50, 15)]
    public async Task BajaDescuentaSoloComisionesPagadasYAnulaPendientes(string tipo, decimal descuentoColaborador, decimal descuentoGestor)
    {
        var options = new DbContextOptionsBuilder<ApplicationDbContext>().UseInMemoryDatabase(Guid.NewGuid().ToString()).Options;
        using (var context = new ApplicationDbContext(options, 2, esSuperAdmin: true))
        {
            context.Usuarios.AddRange(new Usuario { Id = 1, NombreUsuario = "comercial" },
                new Usuario { Id = 2, NombreUsuario = "gestor" }, new Usuario { Id = 3, NombreUsuario = "jefe" });
            context.TarifasLuz.Add(new TarifaLuz { Id = 1, Nombre = "Tarifa", Comision = 100, DiasPenalizacion = 100, TipoPenalizacion = tipo });
            context.HistoricoLiquidaciones.AddRange(
                new HistoricoLiquidacion { Id = 10, UsuarioId = 1, UsuarioNombre = "comercial", Estado = "Liquidada", CantidadContratos = 1, TotalComisiones = 100 },
                new HistoricoLiquidacion { Id = 11, UsuarioId = 2, UsuarioNombre = "gestor", Estado = "Liquidada", CantidadContratos = 1, TotalComisiones = 30 },
                new HistoricoLiquidacion { Id = 12, UsuarioId = 3, UsuarioNombre = "jefe", Estado = "Pendiente", CantidadContratos = 2, ContratosEnergia = 2, TotalComisiones = 50 });
            context.Contratos.Add(new Contrato
            {
                Id = 20, Tipo = "energia", Estado = "Liquidado", Comercial = "comercial", EnTarifaId = 1,
                Comision = 100, FechaActivo = new DateTime(2026, 1, 1), HistoricoLiquidacionId = 10
            });
            context.DetallesComisionLiquidacion.AddRange(
                new DetalleComisionLiquidacion { HistoricoLiquidacionId = 10, ContratoId = 20, ColaboradorId = 1, ComisionColaborador = 100 },
                new DetalleComisionLiquidacion { HistoricoLiquidacionId = 11, ContratoId = 20, GestorId = 2, ComisionGestor = 30 },
                new DetalleComisionLiquidacion { HistoricoLiquidacionId = 12, ContratoId = 20, JefeVentasId = 3, ComisionJefeVentas = 20 });
            context.SaveChanges();
        }
        var sesion = new EmpresaContext();
        sesion.Establecer(2);
        var provider = new DbContextProviderEnMemoria(options, new ConfigurationBuilder().Build(), new HttpContextAccessor(), sesion);
        var servicio = new ContratoService(provider);
        var cambio = new CambioEstadoContrato(new Contrato { Id = 20 }) { FechaBaja = new DateTime(2026, 2, 20) };
        Assert.True(await servicio.CambiarEstadoAsync(cambio, "Baja"));
        Assert.True(await servicio.CambiarEstadoAsync(cambio, "Baja"));

        using var verificacion = new ApplicationDbContext(options, 2);
        Assert.Equal("Baja", Assert.Single(verificacion.Contratos).Estado);
        Assert.Equal(100, verificacion.HistoricoLiquidaciones.Single(l => l.Id == 10).TotalComisiones);
        var pendiente = verificacion.HistoricoLiquidaciones.Single(l => l.Id == 12);
        Assert.Equal(30, pendiente.TotalComisiones);
        Assert.Equal(1, pendiente.CantidadContratos);
        Assert.Equal(2, verificacion.DetallesComisionLiquidacion.Count());
        var descuentos = verificacion.Decomisiones.OrderBy(d => d.UsuarioId).ToList();
        Assert.Equal(2, descuentos.Count);
        Assert.Equal(descuentoColaborador, descuentos[0].ImporteDecomision);
        Assert.Equal(descuentoGestor, descuentos[1].ImporteDecomision);
        Assert.All(descuentos, d => Assert.Equal("Pendiente", d.Estado));
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task BajaAntesDeCobrarNoGeneraDescuento(bool tieneLiquidacionPendiente)
    {
        var options = new DbContextOptionsBuilder<ApplicationDbContext>().UseInMemoryDatabase(Guid.NewGuid().ToString()).Options;
        using (var context = new ApplicationDbContext(options, 2, esSuperAdmin: true))
        {
            context.Usuarios.Add(new Usuario { Id = 1, NombreUsuario = "comercial" });
            context.TarifasLuz.Add(new TarifaLuz { Id = 1, Nombre = "Tarifa", Comision = 80, DiasPenalizacion = 100, TipoPenalizacion = "Total" });
            context.Contratos.Add(new Contrato { Id = 20, Tipo = "energia", Estado = "Act/Facturable", EnTarifaId = 1,
                Comision = 80, FechaActivo = new DateTime(2026, 1, 1), HistoricoLiquidacionId = tieneLiquidacionPendiente ? 10 : null });
            if (tieneLiquidacionPendiente)
            {
                context.HistoricoLiquidaciones.Add(new HistoricoLiquidacion { Id = 10, UsuarioId = 1, Estado = "Aceptada",
                    CantidadContratos = 1, ContratosEnergia = 1, TotalComisiones = 80 });
                context.DetallesComisionLiquidacion.Add(new DetalleComisionLiquidacion { HistoricoLiquidacionId = 10,
                    ContratoId = 20, ColaboradorId = 1, ComisionColaborador = 80 });
            }
            context.SaveChanges();
        }
        var sesion = new EmpresaContext();
        sesion.Establecer(2);
        var servicio = new ContratoService(new DbContextProviderEnMemoria(options, new ConfigurationBuilder().Build(), new HttpContextAccessor(), sesion));
        Assert.True(await servicio.CambiarEstadoAsync(new CambioEstadoContrato(new Contrato { Id = 20 }) { FechaBaja = new DateTime(2026, 2, 1) }, "Baja"));
        using var verificacion = new ApplicationDbContext(options, 2);
        Assert.Empty(verificacion.Decomisiones);
        Assert.Empty(verificacion.DetallesComisionLiquidacion);
        Assert.Null(Assert.Single(verificacion.Contratos).HistoricoLiquidacionId);
        if (tieneLiquidacionPendiente) Assert.Equal(0, Assert.Single(verificacion.HistoricoLiquidaciones).TotalComisiones);
    }

    [Fact]
    public async Task BajaSinDesglosePagadoSeBloqueaSinCambios()
    {
        var options = new DbContextOptionsBuilder<ApplicationDbContext>().UseInMemoryDatabase(Guid.NewGuid().ToString()).Options;
        using (var context = new ApplicationDbContext(options, 2, esSuperAdmin: true))
        {
            context.Usuarios.Add(new Usuario { Id = 1, NombreUsuario = "comercial" });
            context.HistoricoLiquidaciones.Add(new HistoricoLiquidacion { Id = 10, UsuarioId = 1, Estado = "Liquidada", TotalComisiones = 80 });
            context.Contratos.Add(new Contrato { Id = 20, Estado = "Liquidado", HistoricoLiquidacionId = 10, FechaActivo = new DateTime(2026, 1, 1) });
            context.SaveChanges();
        }
        var sesion = new EmpresaContext();
        sesion.Establecer(2);
        var servicio = new ContratoService(new DbContextProviderEnMemoria(options, new ConfigurationBuilder().Build(), new HttpContextAccessor(), sesion));
        var ex = await Assert.ThrowsAsync<BajaLiquidacionException>(() =>
            servicio.CambiarEstadoAsync(new CambioEstadoContrato(new Contrato { Id = 20 }) { FechaBaja = new DateTime(2026, 2, 1) }, "Baja"));
        Assert.Contains("desglose", ex.Message);
        using var verificacion = new ApplicationDbContext(options, 2);
        Assert.Equal("Liquidado", Assert.Single(verificacion.Contratos).Estado);
        Assert.Empty(verificacion.Decomisiones);
        Assert.Equal(80, Assert.Single(verificacion.HistoricoLiquidaciones).TotalComisiones);
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public async Task BajaLiquidadaRespetaFinDePenalizacionYExigeFechaActivacion(bool conFechaActivacion)
    {
        var options = new DbContextOptionsBuilder<ApplicationDbContext>().UseInMemoryDatabase(Guid.NewGuid().ToString()).Options;
        using (var context = new ApplicationDbContext(options, 2, esSuperAdmin: true))
        {
            context.Usuarios.Add(new Usuario { Id = 1, NombreUsuario = "comercial" });
            context.TarifasLuz.Add(new TarifaLuz { Id = 1, Nombre = "Tarifa", Comision = 80, DiasPenalizacion = 30, TipoPenalizacion = "Total" });
            context.HistoricoLiquidaciones.Add(new HistoricoLiquidacion { Id = 10, UsuarioId = 1, Estado = "Liquidada", CantidadContratos = 1, TotalComisiones = 80 });
            context.Contratos.Add(new Contrato { Id = 20, Tipo = "energia", Estado = "Liquidado", HistoricoLiquidacionId = 10,
                EnTarifaId = 1, FechaActivo = conFechaActivacion ? new DateTime(2026, 1, 1) : null, Comision = 80 });
            context.DetallesComisionLiquidacion.Add(new DetalleComisionLiquidacion { ContratoId = 20, HistoricoLiquidacionId = 10,
                ColaboradorId = 1, ComisionColaborador = 80 });
            context.SaveChanges();
        }
        var sesion = new EmpresaContext();
        sesion.Establecer(2);
        var servicio = new ContratoService(new DbContextProviderEnMemoria(options, new ConfigurationBuilder().Build(), new HttpContextAccessor(), sesion));
        var cambio = new CambioEstadoContrato(new Contrato { Id = 20 }) { FechaBaja = new DateTime(2026, 2, 1) };
        if (conFechaActivacion)
            Assert.True(await servicio.CambiarEstadoAsync(cambio, "Baja"));
        else
            Assert.Contains("activación", (await Assert.ThrowsAsync<BajaLiquidacionException>(() => servicio.CambiarEstadoAsync(cambio, "Baja"))).Message);
        using var verificacion = new ApplicationDbContext(options, 2);
        Assert.Empty(verificacion.Decomisiones);
        Assert.Equal(conFechaActivacion ? "Baja" : "Liquidado", Assert.Single(verificacion.Contratos).Estado);
    }

    [Theory]
    [InlineData(false, 80, 80)]
    [InlineData(true, 80, 60)]
    [InlineData(true, 0, -1)]
    public async Task BajaEnergiaProrrateaSegunTarifasDeCadaSuministro(bool mixta, decimal baseLuz, decimal esperado)
    {
        var options = new DbContextOptionsBuilder<ApplicationDbContext>().UseInMemoryDatabase(Guid.NewGuid().ToString()).Options;
        using (var context = new ApplicationDbContext(options, 2, esSuperAdmin: true))
        {
            context.Usuarios.Add(new Usuario { Id = 1, NombreUsuario = "comercial" });
            context.TarifasLuz.Add(new TarifaLuz { Id = 1, Nombre = "Luz", Comision = baseLuz, DiasPenalizacion = 100, TipoPenalizacion = "Total" });
            if (mixta)
                context.TarifasGas.Add(new TarifaGas { Id = 1, Nombre = "Gas", Comision = baseLuz == 0 ? 0 : 80, DiasPenalizacion = 100, TipoPenalizacion = "Proporcional" });
            context.TarifasEnergia.Add(new TarifaEnergia { Id = 1, Nombre = "Antigua", DiasPenalizacion = 0 });
            context.HistoricoLiquidaciones.Add(new HistoricoLiquidacion { Id = 10, UsuarioId = 1, Estado = "Liquidada", CantidadContratos = 1, TotalComisiones = 80 });
            context.Contratos.Add(new Contrato { Id = 20, Tipo = "energia", Estado = "Liquidado", HistoricoLiquidacionId = 10,
                EnTarifaId = 1, EnTarifaGasId = mixta ? 1 : null, FechaActivo = new DateTime(2026, 1, 1), Comision = 80 });
            context.DetallesComisionLiquidacion.Add(new DetalleComisionLiquidacion { ContratoId = 20, HistoricoLiquidacionId = 10, ColaboradorId = 1, ComisionColaborador = 80 });
            context.SaveChanges();
        }
        var sesion = new EmpresaContext();
        sesion.Establecer(2);
        var servicio = new ContratoService(new DbContextProviderEnMemoria(options, new ConfigurationBuilder().Build(), new HttpContextAccessor(), sesion));
        var cambio = new CambioEstadoContrato(new Contrato { Id = 20 }) { FechaBaja = new DateTime(2026, 2, 20) };
        if (esperado < 0)
            Assert.Contains("prorratear", (await Assert.ThrowsAsync<BajaLiquidacionException>(() => servicio.CambiarEstadoAsync(cambio, "Baja"))).Message);
        else
            Assert.True(await servicio.CambiarEstadoAsync(cambio, "Baja"));
        using var verificacion = new ApplicationDbContext(options, 2);
        Assert.Equal(esperado < 0 ? 0 : esperado, verificacion.Decomisiones.Sum(d => d.ImporteDecomision));
        Assert.Equal(esperado < 0 ? "Liquidado" : "Baja", Assert.Single(verificacion.Contratos).Estado);
    }

    [Fact]
    public async Task BajaGasUsaSuPropiaTarifa()
    {
        var options = new DbContextOptionsBuilder<ApplicationDbContext>().UseInMemoryDatabase(Guid.NewGuid().ToString()).Options;
        using (var context = new ApplicationDbContext(options, 2, esSuperAdmin: true))
        {
            context.Usuarios.Add(new Usuario { Id = 1, NombreUsuario = "comercial" });
            context.TarifasGas.Add(new TarifaGas { Id = 5, Nombre = "Gas", Comision = 80, DiasPenalizacion = 100, TipoPenalizacion = "Proporcional" });
            context.HistoricoLiquidaciones.Add(new HistoricoLiquidacion { Id = 10, UsuarioId = 1, Estado = "Liquidada", CantidadContratos = 1, TotalComisiones = 80 });
            context.Contratos.Add(new Contrato { Id = 20, Tipo = "energia", Estado = "Liquidado", HistoricoLiquidacionId = 10,
                EnTarifaGasId = 5, FechaActivo = new DateTime(2026, 1, 1), Comision = 80 });
            context.DetallesComisionLiquidacion.Add(new DetalleComisionLiquidacion { ContratoId = 20, HistoricoLiquidacionId = 10, ColaboradorId = 1, ComisionColaborador = 80 });
            context.SaveChanges();
        }
        var sesion = new EmpresaContext();
        sesion.Establecer(2);
        var servicio = new ContratoService(new DbContextProviderEnMemoria(options, new ConfigurationBuilder().Build(), new HttpContextAccessor(), sesion));
        Assert.True(await servicio.CambiarEstadoAsync(new CambioEstadoContrato(new Contrato { Id = 20 }) { FechaBaja = new DateTime(2026, 2, 20) }, "Baja"));
        using var verificacion = new ApplicationDbContext(options, 2);
        Assert.Equal(40, Assert.Single(verificacion.Decomisiones).ImporteDecomision);
    }

    [Fact]
    public async Task BajaPagadaConTarifaInexistenteSeBloquea()
    {
        var options = new DbContextOptionsBuilder<ApplicationDbContext>().UseInMemoryDatabase(Guid.NewGuid().ToString()).Options;
        using (var context = new ApplicationDbContext(options, 2, esSuperAdmin: true))
        {
            context.Usuarios.Add(new Usuario { Id = 1, NombreUsuario = "comercial" });
            context.HistoricoLiquidaciones.Add(new HistoricoLiquidacion { Id = 10, UsuarioId = 1, Estado = "Liquidada", CantidadContratos = 1, TotalComisiones = 80 });
            context.Contratos.Add(new Contrato { Id = 20, Tipo = "energia", Estado = "Liquidado", HistoricoLiquidacionId = 10, EnTarifaId = 99, FechaActivo = new DateTime(2026, 1, 1) });
            context.DetallesComisionLiquidacion.Add(new DetalleComisionLiquidacion { ContratoId = 20, HistoricoLiquidacionId = 10, ColaboradorId = 1, ComisionColaborador = 80 });
            context.SaveChanges();
        }
        var sesion = new EmpresaContext();
        sesion.Establecer(2);
        var servicio = new ContratoService(new DbContextProviderEnMemoria(options, new ConfigurationBuilder().Build(), new HttpContextAccessor(), sesion));
        var error = await Assert.ThrowsAsync<BajaLiquidacionException>(() =>
            servicio.CambiarEstadoAsync(new CambioEstadoContrato(new Contrato { Id = 20 }) { FechaBaja = new DateTime(2026, 2, 1) }, "Baja"));
        Assert.Contains("tarifa de luz", error.Message);
        using var verificacion = new ApplicationDbContext(options, 2);
        Assert.Equal("Liquidado", Assert.Single(verificacion.Contratos).Estado);
        Assert.Empty(verificacion.Decomisiones);
    }

    [Theory]
    [InlineData(1, 2, true)]
    [InlineData(99, 2, true)]
    [InlineData(1, 99, false)]
    public async Task BajaLiquidadaUsaTarifaSeleccionadaYConservaComisionPagada(int tarifaOriginalId, int tarifaSeleccionadaId, bool valida)
    {
        var options = new DbContextOptionsBuilder<ApplicationDbContext>().UseInMemoryDatabase(Guid.NewGuid().ToString()).Options;
        using (var context = new ApplicationDbContext(options, 2, esSuperAdmin: true))
        {
            context.Usuarios.Add(new Usuario { Id = 1, NombreUsuario = "comercial" });
            context.TarifasLuz.AddRange(
                new TarifaLuz { Id = 1, Nombre = "Anterior", Comision = 80, DiasPenalizacion = 10, TipoPenalizacion = "Total" },
                new TarifaLuz { Id = 2, Nombre = "Seleccionada", Comision = 45, DiasPenalizacion = 100, TipoPenalizacion = "Total" });
            context.HistoricoLiquidaciones.Add(new HistoricoLiquidacion { Id = 10, UsuarioId = 1, Estado = "Liquidada", CantidadContratos = 1, TotalComisiones = 80 });
            context.Contratos.Add(new Contrato { Id = 20, Tipo = "energia", Estado = "Liquidado", HistoricoLiquidacionId = 10,
                EnTarifaId = tarifaOriginalId, FechaActivo = new DateTime(2026, 1, 1), Comision = 80 });
            context.DetallesComisionLiquidacion.Add(new DetalleComisionLiquidacion { ContratoId = 20, HistoricoLiquidacionId = 10,
                ColaboradorId = 1, ComisionColaborador = 80 });
            context.SaveChanges();
        }
        var sesion = new EmpresaContext();
        sesion.Establecer(2);
        var servicio = new ContratoService(new DbContextProviderEnMemoria(options, new ConfigurationBuilder().Build(), new HttpContextAccessor(), sesion));
        var contrato = (await servicio.ObtenerPorIdAsync(20))!;
        contrato.Estado = "Baja";
        contrato.FechaBaja = new DateTime(2026, 2, 20);
        contrato.EnTarifaId = tarifaSeleccionadaId;
        contrato.EnTarifa = "Seleccionada";
        contrato.Comision = 45;

        if (valida)
            Assert.True(await servicio.ActualizarAsync(contrato));
        else
            Assert.Contains("tarifa de luz", (await Assert.ThrowsAsync<BajaLiquidacionException>(() => servicio.ActualizarAsync(contrato))).Message);

        using var verificacion = new ApplicationDbContext(options, 2);
        var guardado = Assert.Single(verificacion.Contratos);
        Assert.Equal(valida ? "Baja" : "Liquidado", guardado.Estado);
        Assert.Equal(valida ? tarifaSeleccionadaId : tarifaOriginalId, guardado.EnTarifaId);
        Assert.Equal(80, guardado.Comision);
        Assert.Equal(80, Assert.Single(verificacion.HistoricoLiquidaciones).TotalComisiones);
        Assert.Equal(valida ? 80 : 0, verificacion.Decomisiones.Sum(d => d.ImporteDecomision));
    }

    [Fact]
    public async Task GeneracionJerarquiaNoDuplicaImportesNiContratos()
    {
        var options = new DbContextOptionsBuilder<ApplicationDbContext>().UseInMemoryDatabase(Guid.NewGuid().ToString()).Options;
        using (var context = new ApplicationDbContext(options, 2, esSuperAdmin: true))
        {
            context.Usuarios.AddRange(
                new Usuario { Id = 1, NombreUsuario = "comercial", Rol = "Colaborador", GestorId = 2, Activo = true },
                new Usuario { Id = 2, NombreUsuario = "gestor", Rol = "Gestor", Comision = 10, Activo = true });
            context.HistoricoLiquidaciones.Add(new HistoricoLiquidacion { Id = 10, UsuarioId = 1, Estado = "Aceptada" });
            context.Contratos.Add(new Contrato { Id = 20, Tipo = "energia", Estado = "Act/Facturable", HistoricoLiquidacionId = 10, Comision = 100 });
            context.SaveChanges();
        }
        var sesion = new EmpresaContext();
        sesion.Establecer(2);
        var provider = new DbContextProviderEnMemoria(options, new ConfigurationBuilder().Build(), new HttpContextAccessor(), sesion);
        var servicio = new LiquidacionService(provider, new ComisionService(provider), NullLogger<LiquidacionService>.Instance);
        await using var contexto = new ApplicationDbContext(options, 2);
        Assert.True(await servicio.GenerarLiquidacionesRolesAdicionalesAsync(10, contexto));
        Assert.True(await servicio.GenerarLiquidacionesRolesAdicionalesAsync(10, contexto));
        var liquidacion = await contexto.HistoricoLiquidaciones.SingleAsync(l => l.UsuarioId == 2);
        Assert.Equal(1, liquidacion.CantidadContratos);
        Assert.Equal(1, liquidacion.ContratosEnergia);
        Assert.Equal(10, liquidacion.TotalComisiones);
        Assert.Single(await contexto.DetallesComisionLiquidacion.Where(d => d.HistoricoLiquidacionId == liquidacion.Id).ToListAsync());
    }

    [Fact]
    public async Task EdicionDeContratoConservaVinculoDeLiquidacion()
    {
        var options = new DbContextOptionsBuilder<ApplicationDbContext>().UseInMemoryDatabase(Guid.NewGuid().ToString()).Options;
        using (var context = new ApplicationDbContext(options, 2, esSuperAdmin: true))
        {
            context.Usuarios.Add(new Usuario { Id = 1, NombreUsuario = "comercial" });
            context.HistoricoLiquidaciones.Add(new HistoricoLiquidacion { Id = 10, UsuarioId = 1, Estado = "Liquidada", TotalComisiones = 80 });
            context.Contratos.Add(new Contrato { Id = 20, Estado = "Liquidado", HistoricoLiquidacionId = 10 });
            context.SaveChanges();
        }
        var sesion = new EmpresaContext();
        sesion.Establecer(2);
        var servicio = new ContratoService(new DbContextProviderEnMemoria(options, new ConfigurationBuilder().Build(), new HttpContextAccessor(), sesion));
        Assert.True(await servicio.ActualizarAsync(new Contrato { Id = 20, Estado = "Liquidado" }, omitirCalculoComision: true));
        using var verificacion = new ApplicationDbContext(options, 2);
        Assert.Equal(10, Assert.Single(verificacion.Contratos).HistoricoLiquidacionId);
    }

    [Fact]
    public async Task ClienteExigeDatosEsencialesAlCrearYActualizar()
    {
        var options = new DbContextOptionsBuilder<ApplicationDbContext>()
            .UseInMemoryDatabase(Guid.NewGuid().ToString()).Options;
        var sesion = new EmpresaContext();
        sesion.Establecer(1);
        var provider = new DbContextProviderEnMemoria(options, new ConfigurationBuilder().Build(), new HttpContextAccessor(), sesion);
        var servicio = new ClienteService(provider);
        var cliente = new Cliente
        {
            TipoCliente = "Particular", Nombre = "Cliente", DniCif = "12345678Z",
            Email = "cliente@example.invalid", Telefono = " 612 345 678 ",
            TipoVia = "CALLE", Direccion = "Mayor", Numero = "1",
            CodigoPostal = "28001", Poblacion = "Madrid", Provincia = "Madrid"
        };
        var sinIban = await servicio.CrearAsync(cliente);
        Assert.False(sinIban.exito);
        Assert.Contains("IBAN", sinIban.mensaje);

        cliente.Iban = "ES0000000000000000000000";
        Assert.True((await servicio.CrearAsync(cliente)).exito);
        Assert.Equal("612345678", cliente.Telefono);
        cliente.Direccion = "";
        var sinDireccion = await servicio.ActualizarAsync(cliente);
        Assert.False(sinDireccion.exito);
        Assert.Contains("dirección", sinDireccion.mensaje);
        using var context = new ApplicationDbContext(options, 1);
        Assert.Equal("Mayor", Assert.Single(context.Clientes).Direccion);
    }

    [Fact]
    public void DatosHistoricosDeClientePuedenSerNulosEnBaseDeDatos()
    {
        using var context = CrearContexto(1);
        var entity = context.Model.FindEntityType(typeof(Cliente))!;
        foreach (var propiedad in new[] { nameof(Cliente.DniCif), nameof(Cliente.Email), nameof(Cliente.Telefono),
                     nameof(Cliente.TipoVia), nameof(Cliente.Direccion), nameof(Cliente.Numero),
                     nameof(Cliente.CodigoPostal), nameof(Cliente.Poblacion), nameof(Cliente.Provincia), nameof(Cliente.Iban) })
            Assert.True(entity.FindProperty(propiedad)!.IsNullable, propiedad);
    }

    [Theory]
    [InlineData("612 345 678", true)]
    [InlineData("+34 612 345 678", true)]
    [InlineData("12345678", false)]
    [InlineData("+abc12345678", false)]
    public async Task ClienteValidaTelefono(string telefono, bool valido)
    {
        var sesion = new EmpresaContext();
        sesion.Establecer(1);
        var options = new DbContextOptionsBuilder<ApplicationDbContext>().UseInMemoryDatabase(Guid.NewGuid().ToString()).Options;
        var servicio = new ClienteService(new DbContextProviderEnMemoria(options, new ConfigurationBuilder().Build(), new HttpContextAccessor(), sesion));
        var cliente = new Cliente
        {
            TipoCliente = "Particular", Nombre = "Cliente", DniCif = "12345678Z",
            Email = "cliente@example.invalid", Telefono = telefono, TipoVia = "CALLE",
            Direccion = "Mayor", Numero = "1", CodigoPostal = "28001", Poblacion = "Madrid",
            Provincia = "Madrid", Iban = "ES0000000000000000000000"
        };
        Assert.Equal(valido, (await servicio.CrearAsync(cliente)).exito);
        Assert.DoesNotContain(" ", cliente.Telefono);
    }

    [Fact]
    public void ClienteValidaDatosSegunTipo()
    {
        var cliente = new Cliente
        {
            TipoCliente = "Particular", Nombre = "Cliente", DniCif = "12345678Z",
            Email = "cliente@example.invalid", Telefono = "612345678", TipoVia = "CALLE",
            Direccion = "Mayor", Numero = "1", CodigoPostal = "28001", Poblacion = "Madrid",
            Provincia = "Madrid", Iban = "ES0000000000000000000000"
        };
        var resultados = new System.Collections.Generic.List<System.ComponentModel.DataAnnotations.ValidationResult>();
        bool Validar() => System.ComponentModel.DataAnnotations.Validator.TryValidateObject(
            cliente, new System.ComponentModel.DataAnnotations.ValidationContext(cliente), resultados, true);
        Assert.True(Validar());
        Assert.False(cliente.AdmiteTipoFichero("EscriturasPyme"));
        Assert.True(cliente.AdmiteTipoFichero("DNIParticular"));
        cliente.TipoCliente = "Pyme";
        Assert.False(Validar());
        Assert.Contains(resultados, r => r.MemberNames.Contains(nameof(Cliente.Representante)));
        Assert.Contains(resultados, r => r.MemberNames.Contains(nameof(Cliente.Dni)));
        Assert.Contains(resultados, r => r.MemberNames.Contains(nameof(Cliente.Cnae)));
        Assert.True(cliente.AdmiteTipoFichero("EscriturasPyme"));
    }

    [Theory]
    [InlineData("es 1234567890123456 ab", true)]
    [InlineData("ES1234567890123456AB1C", true)]
    [InlineData("ES1234567890123456AB1", false)]
    [InlineData("ES1234567890123456AB1CX", false)]
    [InlineData("ES1234567890123456A1", false)]
    public void CupsNormalizaYValidaFormato(string entrada, bool valido)
    {
        var normalizado = Cups.Normalizar(entrada);
        Assert.Equal(valido, Cups.EsValido(normalizado));
        Assert.DoesNotContain(" ", normalizado);
        Assert.Equal(normalizado!.ToUpperInvariant(), normalizado);
    }

    private sealed class DbContextProviderEnMemoria(
        DbContextOptions<ApplicationDbContext> options, IConfiguration configuration, IHttpContextAccessor http, EmpresaContext sesion)
        : DbContextProvider(configuration, http, sesion)
    {
        internal override DbContextOptions<ApplicationDbContext> CrearOpciones() => options;
    }
}